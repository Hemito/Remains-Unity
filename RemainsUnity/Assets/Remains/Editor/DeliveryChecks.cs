using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class DeliveryChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Поставка "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();
            try{Run(CampaignTrialOrders.Collect());}
            finally{FactoryContentSources.Clear();}
        }

        internal static void Run(ActorState trialItems)
        {
            ArmorProtectionCatalog.Load();ActorTypes.Load();
            var catalog=CampaignCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            var hub=RoomLayout.Load("hub",world);
            var room=hub;
            var point=hub.stations.First(HubTrade.Available);
            world.worldId="31600000000000000000000000000104";
            foreach(string who in new[]{"first","second"})
                world.actors.Add(new ActorState{id=who,owner=who,player=true,connected=true,health=100,
                    level="hub",weaponInventoryVersion=1,progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)});
            ActorState First()=>world.Find("first");
            ActorState Second()=>world.Find("second");
            HubTrade.Quote Order(string id,ActorState player)=>HubTrade.Offers(player,TradePage.Orders,world,point).Single(q=>q.quest==id);
            bool Give(ActorState player,string key,string op)=>HubTrade.TryCommit(world,player,point,room,key,op);
            void Reload()
            {
                world=StateJson.Copy(world);
                world.campaign.Validate();
            }
            void Talk(string dialogue)
            {
                Reload();
                Check(CampaignProgress.Finish(world.campaign,point.level,dialogue,catalog,out _) &&
                    !CampaignProgress.Finish(world.campaign,point.level,dialogue,catalog,out _),dialogue);
            }
            void Accept(string id)
            {
                string key=Order(id,First()).key;
                Check(Give(First(),key,id+"-take") && !Give(Second(),key,id+"-repeat"),id+" принятие");
                if(catalog.quests[id].begin is {} dialogue)Talk(dialogue);
                Check(!Order(id,First()).allowed,id+" пустой инвентарь");
            }
            void Add(ActorState player,string item,int count)=>InventoryStacks.Add(player,SharedInventory.Create("item:"+item,count));
            void Submit(string id,ActorState player,string op,int amount,int bonus=0)
            {
                var quote=Order(id,player);
                long before=HubTrade.Caps(player);
                Check(quote.caps==amount && Give(player,quote.key,op) && !Give(player,quote.key,op) &&
                    HubTrade.Caps(player)-before==amount+bonus,$"{id} расчёт {amount}+{bonus}, предложение {quote.caps}, получено {HubTrade.Caps(player)-before}");
                Reload();
            }
            var mechanic=hub.stations.Single(s=>s.kind==CampDialogue.Mechanic);
            var mage=hub.stations.Single(s=>s.kind==CampDialogue.Mage);
            Visit(hub,mechanic);
            const string fat="collectMolefat";
            Accept(fat);
            const string books="collectBooks";
            Visit(hub,mage);
            Accept(books);
            world=CampaignSupplyChecks.Gather(world,First(),Second());
            Visit(hub,mechanic);
            string stale=Order(fat,Second()).key;
            Submit(fat,First(),"fat-a",900);
            Check(!Give(Second(),stale,"fat-old") && Order(fat,Second()).delivered==9 &&
                InventoryJournal.Count(Second(),"item:molefat")==19,"чужая сдача");
            Submit(fat,Second(),"fat-b",1600);
            Check(InventoryJournal.Count(First(),"item:molefat")==0 && InventoryJournal.Count(Second(),"item:molefat")==3 &&
                world.campaign.completed.Contains(fat),"излишек");

            Visit(hub,mage);
            Submit(books,First(),"books-a",8500);
            Check(world.campaign.Done(books,1) && !world.campaign.Done(books,2) && !world.campaign.pending.ContainsKey("hub"),books);
            Submit(books,Second(),"books-b",1500);
            Talk(CampaignOrders.BooksReport);
            Check(InventoryJournal.Count(Second(),"item:book_alicorn")==1 && world.campaign.completed.Contains(books) &&
                InventoryJournal.Count(First(),"item:lbook")==0 && InventoryJournal.Count(First(),"item:book_cm")==0 &&
                InventoryJournal.Count(Second(),"item:book_cm")==0,books);

            Debug.Log("CampaignSupplies PASS 25 порций по 100, остаток 3, 50 книг и 5 томов за 10 000, награда за отчёт.");
            // Remaining orders have separate source maps. Keep only the group and its shared quest state.
            world=new WorldState{worldId=world.worldId,branchId=world.branchId,seed=world.seed,
                campaign=world.campaign,actors=new(){First(),Second()}};

            void FromTrial(ActorState recipient,string item,int count)
            {
                string key="item:"+item;
                Check(InventoryJournal.Count(trialItems,key)==count,"Неверное количество "+key+" после загрузки");
                foreach(var stack in trialItems.inventory.Where(i=>i.definition==key))
                    InventoryStacks.Add(recipient,StateJson.Copy(stack));
            }
            const string tools="collectTools";
            Visit(hub,mechanic);
            Accept(tools);
            FromTrial(First(),"tool_calipers",1);
            Submit(tools,First(),"tools-a",750);
            FromTrial(Second(),"tool_boltcutter",1);
            FromTrial(Second(),"tool_oscilloscope",1);
            Submit(tools,Second(),"tools-b",2250);
            Check(InventoryJournal.Count(Second(),"item:reboot")==3 && InventoryJournal.Count(Second(),"item:runa")==3,tools);

            const string drinks="collectAlc";
            void Visit(RoomLayout next,CraftingStation seller)
            {
                room=next;
                point=seller;
                foreach(var actor in new[]{First(),Second()})
                {
                    actor.level=point.level;
                    actor.Position=new Vector2(point.x,point.y);
                }
            }
            var bar=CampRoomChecks.Bar(world);
            Visit(bar,bar.stations.Single(s=>s.kind==CampRooms.Bartender));
            Accept(drinks);
            for(int i=1;i<=7;i++)Add(First(),"alc"+i,1);
            Submit(drinks,First(),"drinks",7250);
            Check(First().inventory.Single(i=>i.definition=="armor.socks").armorDurability==5000 &&
                world.campaign.completed.Count==4 && world.campaign.reputation==8 && world.campaign.deliveries.Count==0,drinks);
            var replica=First().Copy();
            Check(InventoryJournal.Merge(First(),replica,out var inventory,out _) &&
                inventory.Single(i=>i.definition=="armor.socks").armorDurability==5000,
                "Повторная синхронизация неразрушаемой награды");
            replica.inventory.Single(i=>i.definition=="armor.socks").armorDurability--;
            Check(!InventoryJournal.Merge(First(),replica,out _,out _) &&
                First().inventory.Single(i=>i.definition=="armor.socks").armorDurability==5000,
                "Изменение неразрушаемой награды на клиенте");
            Visit(hub,hub.stations.Single(s=>s.kind==CampDialogue.Demolitions));
            const string smoke="collectSmoke";
            Accept(smoke);
            foreach(string item in new[]{"rollup","tabak","bong","tpipe","cigars"})FromTrial(First(),item,1);
            Submit(smoke,First(),"smoke",3000);
            Visit(hub,mage);
            const string gems="collectGems";
            Check(!HubTrade.Offers(First(),TradePage.Orders,world,point).Any(q=>q.quest==gems),"Камни до Стойла");
            world.campaign.objectives.Add("storyStable",new(){1,2});
            Accept(gems);
            FromTrial(First(),"super_ruby",1);
            foreach(string item in new[]{"gem1","gem2","gem3"})FromTrial(First(),item,10);
            Submit(gems,First(),"stones",4000);
            Check(!Order(gems,First()).allowed && InventoryJournal.Count(First(),"item:super_ruby")==1,"Списан редкий камень до сдачи");
            FromTrial(First(),"super_emerald",1);FromTrial(First(),"super_sapphire",1);
            Submit(gems,First(),"rare",0,1000);
            Check(world.campaign.completed.Count==6 && world.campaign.reputation==12 &&
                InventoryJournal.Count(First(),"item:super_ruby")==0 && world.campaign.Done(gems,7),"Сдача камней");
            Check(!HubTrade.Offers(First(),TradePage.Orders,world,point).Any(q=>
                q.quest=="collectMotiv" || q.quest==null && q.id is ("item:fan" or "item:lamp" or "item:kofe" or "item:col2" or "item:motiv")),
                "Повторная выдача заказов или неверный торговец");
            var paints=CampaignPaletteChecks.Collect(out var collector);
            void Deliver(ActorState recipient,string id)
            {
                Check(InventoryJournal.Count(collector,id)>=10,"Недостаточно "+id+" на столах");
                foreach(var stack in collector.inventory.Where(i=>i.definition==id))
                    InventoryStacks.Add(recipient,StateJson.Copy(stack));
            }
            Visit(hub,mechanic);
            Accept("collectFans");
            Deliver(First(),"item:fan");Deliver(First(),"item:lamp");
            Submit("collectFans",First(),"fan-lamp",500);
            Deliver(Second(),"item:kofe");
            Submit("collectFans",Second(),"kofe",500);
            Accept("collectCol2");
            foreach(var stack in CampaignOrderSources.Collect(true))InventoryStacks.Add(First(),stack);
            Submit("collectCol2",First(),"cola",2400,1000);
            Check(InventoryJournal.Count(Second(),"item:strickle")==1 && InventoryJournal.Count(First(),"item:repair")==1 &&
                world.campaign.reputation==15,"Награды механика");

            Visit(hub,hub.stations.Single(s=>s.kind==CampDialogue.Armourer));
            bool Has(string id)=>HubTrade.Offers(First(),TradePage.Orders,world,point).Any(q=>q.quest==id);
            Check(!Has("collectPaintsB") && !Has("collectPaintsC"),"Краски до выполнения первого поручения");
            foreach(string id in new[]{"collectPaintsA","collectPaintsB","collectPaintsC"})
            {
                if(id=="collectPaintsC")
                {
                    Check(!Has(id),"Последние краски до Мэйнхэттена");
                    world.campaign.objectives.Add("storyMane",new(){1});
                }
                Accept(id);
                Reload();
                Check(InventoryJournal.Count(First(),"item:p_black")==1,"Аванс чёрной краской");
                var task=catalog.quests[id];
                foreach(var step in task.steps.Where(s=>s.collect!=null))
                {
                    Check(!Order(id,First()).allowed,"Преждевременная сдача "+id);
                    InventoryStacks.Add(First(),paints[CampaignOrders.Definition(step)]);
                }
                var price=HubTrade.Caps(First());
                string offer=Order(id,First()).key;
                Check(Give(First(),offer,id+"-palette") && !Give(First(),offer,id+"-duplicate"),"Сдача "+id);
                Reload();
                Check(!Has(id) && HubTrade.Caps(First())==price+(id=="collectPaintsC"?1000:500) &&
                    task.steps.Where(s=>s.collect!=null).All(s=>InventoryJournal.Count(First(),"item:"+s.collect)==1),
                    "Краски должны остаться у игрока "+id);
            }
            Check(world.campaign.reputation==18 && InventoryJournal.Count(First(),"armor.amul_fang")==1,"Награды за краски");
            AmuletChecks.Run(First());
            HubTrade.Quote Artist(ActorState player)=>HubTrade.Offers(player,TradePage.Orders,world,point)
                .SingleOrDefault(q=>q.id==CampaignOrders.PaintKey);
            First().progression.experience=(int)CharacterProgression.ExperienceForNextLevel(19);
            Check(Artist(First())==null,"Ключ от подсобки до смены ассортимента");
            CampaignSupply.Refill(world.campaign);
            Reload();
            Second().progression.experience=First().progression.experience-1;
            Check(First().progression.Level==20 && Second().progression.Level==19 &&
                Artist(Second())==null,"Художник до 20-го уровня");
            Second().progression.experience++;
            string secondKey=Artist(Second()).key;
            Check(Give(First(),Artist(First()).key,"paint-key") && !Give(Second(),secondKey,"paint-key-race") &&
                InventoryJournal.Count(First(),CampaignOrders.PaintKey)==0,"Ключ выдаётся после разговора");
            var door=RoomLayout.Load("hub",world).travelPoints.Single(t=>t.id==CampRooms.Store);
            Check(!door.Available(world),"Доступ в подсобку до получения ключа");
            Talk(CampaignOrders.PaintPickup);
            CampaignOrders.GrantPickup(world,First(),CampaignOrders.PaintPickup);
            CampaignSupply.Refill(world.campaign);
            Reload();
            Check(door.Available(world) && InventoryJournal.Count(First(),CampaignOrders.PaintKey)==1 &&
                !Give(Second(),secondKey,"paint-key-again") && Artist(First())==null,"Повторная выдача ключа");
            Debug.Log("Художник-любитель PASS, пополнение, уровни 19 и 20, ключ от подсобки один на группу.");
            Debug.Log("DeliveryChecks PASS 8 поставок и три набора красок, два участника, загрузка, подтверждение цены, выдача и репутация.");
        }
    }
}
