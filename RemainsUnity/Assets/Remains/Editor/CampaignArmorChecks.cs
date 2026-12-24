using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class CampaignArmorChecks
    {
        public static void CheckAppearance()
        {
            PonyRenderSelection.Prepare();
            var actor=new ActorState{id="player:suit",player=true,connected=true,anatomy="pony",level="hub",
                inventory={new ItemStack{id="own",definition="armor.antirad",count=1}}};
            if(!CosmeticEquipment.TryEquip(actor,"own",false,out string reason))
                throw new InvalidOperationException("Не надет исходный комплект для проверки брони "+reason);
            string wardrobe=StateJson.ToJson(actor.cosmeticEquipment);
            void Expect(ActorState player,string visual)
            {
                var plan=PonyRenderSelection.PrepareEquipment(player);
                if(plan.VisualIds.Count!=1 || plan.VisualIds[0]!=visual || plan.Frames("idle")[0].Length==0 ||
                    StateJson.ToJson(player.cosmeticEquipment)!=wardrobe || player.inventory.Count!=1)
                    throw new InvalidOperationException($"Броня {player.level}, ожидался {visual}, видны {string.Join(",",plan.VisualIds)}");
            }
            Expect(actor,"pony.armor.antirad");
            actor.level="pis";
            if(PonyRenderSelection.TryGetPrepared(actor,out _))throw new InvalidOperationException("Сохранился старый комплект при входе в броню.");
            foreach(string level in new[]{"pis","pis:back:1","thunder",CampaignFinal.Reactor})
            {
                actor.level=level;
                Expect(actor,"pony.armor.ali");
                Expect(actor.Copy(),"pony.armor.ali");
            }
            actor.level="hub";
            Expect(actor,"pony.armor.antirad");
            Debug.Log("Campaign suit view PASS, antirad → ali × 4, копия персонажа, возврат к antirad.");
        }
        static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Проверка брони и поставок. "+reason);
        }

        static void CheckCanterSupply(WorldState source)
        {
            var test=StateJson.Copy(source);
            foreach(var enemy in test.actors)enemy.level="canter";
            var exit=new TravelPoint{level="canter:exit:7,0",kind=TravelPointKind.Exit,destination="canter:stage:1"};
            var state=new CampaignState();
            var supply=new CampaignSupply(test);
            supply.CanterMeeting(state,exit.level);
            Check(state.vendorRefills==1 && state.resupplied.SequenceEqual(new[]{"canter"}),"Поставка до ухода от рейнджеров");
            var resumed=StateJson.Copy(state);
            new CampaignSupply(test).Advance(resumed,exit);
            Check(resumed.vendorRefills==1,"Двойная поставка после встречи и перехода");

            state=new CampaignState();
            test.actors[1].health=30;
            supply=new CampaignSupply(test);
            supply.CanterMeeting(state,exit.level);
            Check(state.vendorRefills==0,"Поставка при ровно 10 процентах опыта Кантерлота");
            test.actors[1].health=0;
            supply.Defeated(test.actors[1]);
            supply.Advance(state,exit);
            Check(state.vendorRefills==1,"После боя потеряна поставка при переходе из Кантерлота");
            Debug.Log("CanterSupply PASS, порог, разговор, повторная попытка и загрузка.");
        }

        public static void Run()
        {
            WeaponCatalog.Load();
            CheckAppearance();
            Anatomy.Load();
            var catalog=CampaignCatalog.Load();
            var story=new CampaignState();
            var world=new WorldState{campaign=story};
            var room=RoomLayout.Load("hub",world);
            var point=room.stations.Single(s=>s.kind==CampDialogue.Armourer);
            ActorState Player(string id,int amount)
            {
                var player=new ActorState{id=id,level="hub",connected=true,player=true,
                    progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
                InventoryStacks.Add(player,SharedInventory.Create(PowerArmorLoot.Part,amount));
                world.actors.Add(player);
                return player;
            }
            var one=Player("first",19);
            var two=Player("second",22);
            HubTrade.Quote Offer(ActorState player,CampaignState state)=>HubTrade.Offers(player,TradePage.Orders,new WorldState{campaign=state},point)
                .SingleOrDefault(o=>o.id==PowerArmorLoot.Part);
            bool Give(ActorState player,string key,string operation)=>HubTrade.TryCommit(world,player,point,room,key,operation);
            Check(Offer(one,story)==null && Offer(two,null)==null,"Доступ до поручения или в свободной игре");
            story.objectives.Add("storyRanger",new(){1});
            story.conversations.Add("storyDial1");
            story.objectives.Add("storyContact",new(){1});
            Check(!CampaignProgress.Finish(story,"hub",PowerArmorOrder.Offer,catalog,out _) &&
                CampDialogue.Ask(story,CampDialogue.Armourer,one) &&
                CampaignProgress.Finish(story,"hub",PowerArmorOrder.Offer,catalog,out _) &&
                story.objectives.ContainsKey(PowerArmorOrder.Id),"Получение поручения");
            story.objectives.Remove(PowerArmorOrder.Id);
            Check(PowerArmorOrder.Journal(story).Contains(PowerArmorOrder.Id),"Старое сохранение");
            var request=Offer(one,story);
            Check(request is {required:20,allowed:false} && !Give(one,request.key,"short"),"Неполный комплект");
            InventoryStacks.Add(one,SharedInventory.Create(PowerArmorLoot.Part,1));
            var first=Offer(one,story);
            var second=Offer(two,story);
            Check(first.allowed && second.allowed,"Полные комплекты");
            two.inventoryReservations.Add(two.inventory.First().id,3);
            Check(!Give(two,second.key,"busy"),"Зарезервированные детали");
            two.inventoryReservations.Clear();
            story.pending.Add("hub","vendor_bar_hi");
            Check(!Give(two,second.key,"occupied"),"Нельзя перезаписать другой разговор");
            story.pending.Clear();
            Check(Give(two,second.key,"winner") && !Give(one,first.key,"late") && !Give(two,second.key,"winner") &&
                one.inventory.Sum(i=>i.count)==20 && two.inventory.Sum(i=>i.count)==2 &&
                !two.progression.trade.delivered.ContainsKey(PowerArmorLoot.Part),"Одновременная сдача и списание");
            var restored=StateJson.Copy(world).campaign;
            restored.Validate();
            bool Finish()=>CampaignProgress.Finish(restored,"hub",PowerArmorOrder.Report,catalog,out var xp) && xp==0;
            Check(Offer(one,restored)==null && restored.reputation==0 && Finish() && !Finish() &&
                restored.reputation==3 && restored.completed.Contains(PowerArmorOrder.Id) &&
                restored.Done(PowerArmorOrder.Id,2) && Offer(two,restored)==null,"Награда и повторный разговор");
            restored.Validate();
            var test=new WorldState();
            for(int i=0;i<10;i++)test.actors.Add(new ActorState{id="mbase:"+i,level="mbase",health=30,actorType="ranger3-lmg"});
            var helper=new ActorState{id="mbase:boss:drone:1",level="mbase",actorType="ranger3-lmg",health=0};
            test.actors.Add(helper);
            var supply=new CampaignSupply(test);
            Check(ProgressionCatalog.Original.DefeatExperience(helper)==0 &&
                ProgressionCatalog.Original.DefeatExperience(test.actors[0])==2000,"Подкрепление и обычный противник");
            test.actors[0].health=0;
            supply.Defeated(test.actors[0]);supply.Defeated(test.actors[0]);
            Check(!supply.Eligible("mbase"),"Повторная гибель и ровно 10 процентов опыта");
            test.actors[1].health=0;
            supply.Defeated(test.actors[1]);
            Check(supply.Eligible("mbase") && new CampaignSupply(StateJson.Copy(test)).Eligible("mbase"),
                "Порог пополнения после загрузки");
            world.campaign=restored;
            HubTrade.Quote Sale()=>HubTrade.Offers(one,TradePage.Buy,world,point).SingleOrDefault(q=>q.id==PowerArmorOrder.Armor);
            one.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(17);
            InventoryStacks.Add(one,SharedInventory.Create("item:money",32000));
            Check(Sale()==null,"Броня до пополнения запаса");
            CheckCanterSupply(test);
            foreach(var enemy in test.actors)enemy.level="encl:stage:1";
            var exit=new TravelPoint{level="encl:stage:1:exit:1,0",kind=TravelPointKind.Exit,destination="comm"};
            var stage=new CampaignSupply(test);
            stage.Advance(restored,exit);
            Check(!restored.powerArmorSale,"Сюжетная дверь не ведёт на следующий участок");
            exit.destination="encl:stage:2";
            stage.Advance(restored,exit);
            world.campaign=StateJson.Copy(restored);
            stage.Advance(world.campaign,exit);
            Check(world.campaign.resupplied?.Count==1 && world.campaign.powerArmorSale,"Повтор пополнения");
            world.campaign.Validate();
            one.progression.experience--;
            Check(Sale()==null,"Продажа раньше 18-го уровня");
            one.progression.experience++;
            var suit=Sale();
            two.progression.experience=one.progression.experience;
            InventoryStacks.Add(two,SharedInventory.Create("item:money",16000));
            HubTrade.Quote OtherSale()=>HubTrade.Offers(two,TradePage.Buy,world,point).SingleOrDefault(q=>q.id==PowerArmorOrder.Armor);
            Check(suit is {allowed:true,caps:16000,stock:1} && HubTrade.TryCommit(world,one,point,room,suit.key,"armor1") &&
                !HubTrade.TryCommit(world,one,point,room,suit.key,"late1"),"Покупка по старой цене");
            Check(Sale()==null && OtherSale() is {stock:1,caps:16000} &&
                HubTrade.TryCommit(world,two,point,room,OtherSale().key,"armor2") &&
                HubTrade.Caps(one)==16000 && HubTrade.Caps(two)==0 && new[]{one,two}.All(actor=>
                    actor.inventory.Single(i=>i.definition==PowerArmorOrder.Armor) is {armorDurability:25000,count:1}),
                "По одному комплекту на участника");
            one.inventory.RemoveAll(i=>i.definition==PowerArmorOrder.Armor);
            CampaignSupply.Refill(world.campaign);
            Check(Sale()==null && OtherSale()==null,"Повторное пополнение двух уникальных комплектов");
            Debug.Log("Продажа силовой брони PASS, уровень 18, два комплекта по 16000.");
            Debug.Log("CampaignArmorChecks PASS, 19/20, резерв, старое сохранение, две заявки, списано 20, репутация +3 один раз.");
        }
    }
}
