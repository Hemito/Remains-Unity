using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class RangerShopChecks
    {
        public static void Run(WorldState source)
        {
            var world=StateJson.Copy(source);
            var room=RoomLayout.Load("src",world);
            var point=room.stations.Single(p=>p.RangerShop);
            var seller=FactoryContentSources.Security(source,"src").Panels.Single(p=>p.Dialogue==Hydroponics.Report);
            var actor=new ActorState{id="buyer",player=true,connected=true,level="src",progression=new CharacterProgression(),
                Position=new Vector2(point.x,point.y)};
            world.actors.Add(actor);
            var work=RoomLayout.Load("hub").stations.First(HubTrade.Available);
            InventoryStacks.Add(actor,SharedInventory.Create("item:money",10000));
            HubTrade.Quote[] Stock()=>HubTrade.Offers(actor,TradePage.Buy,world,point).ToArray();
            if(!DroppedItemShapeCatalog.TryGet(HubTrade.PulseBomb,out _) || seller.id!=point.id || seller.area!=point.Bounds || !point.Accessible(actor,room) ||
                !HubTrade.Offers(actor,TradePage.Orders,world,point).Select(o=>o.quest).OrderBy(id=>id,StringComparer.Ordinal).SequenceEqual(new[]{"collectDatast","collectMotiv"}) ||
                HubTrade.Offers(actor,TradePage.Buy,world,work).Any(o=>o.id==HubTrade.PulseBomb || o.id==HubTrade.PulseScheme))
                throw new InvalidOperationException("Расположение Амаранты или ассортимент лагеря");
            var bomb=Stock().Single(o=>o.id==HubTrade.PulseBomb);
            if(bomb.caps!=2778 || bomb.stock!=5 || !HubTrade.TryCommit(world,actor,point,room,bomb.key,"bomb") ||
                HubTrade.TryCommit(world,actor,point,room,bomb.key,"replay"))
                throw new InvalidOperationException("Покупка импульсной бомбы у Амаранты");
            var recipe=Stock().Single(o=>o.id==HubTrade.PulseScheme);
            if(recipe.caps!=1000 || !HubTrade.TryCommit(world,actor,point,room,recipe.key,"scheme") ||
                Stock().Single().stock!=4 || HubTrade.Caps(actor)!=6222 || InventoryJournal.Count(actor,HubTrade.PulseBomb)!=1 ||
                !CraftingCatalog.Load().Find(HubTrade.PulseScheme).Known(actor,"work"))
                throw new InvalidOperationException("Покупка схемы импульсной бомбы у Амаранты");
            CheckOrders(world,actor,point,room,seller,work);
            Debug.Log("RangerShopChecks PASS, покупка импульсной бомбы и схемы в лагере рейнджеров.");
        }

        public static void CheckCaches(WorldState source)
        {
            var world=StateJson.Copy(source);
            var shared=new SharedInventory(world);
            var actor=new ActorState{id="ranger",owner="ranger",player=true,connected=true,health=100,
                actorType="pony",level="hub",weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(actor);
            void Claim(string level,string id,string key,int n)
            {
                var box=world.containers.SingleOrDefault(b=>b.level==level && b.id.EndsWith(":"+id,StringComparison.Ordinal));
                CampaignCacheChecks.Claim(world,actor,shared,box,key,n);
            }
            Claim("bunker","A0aeBW1O2VCgpgGR","item:bbatt",10);
            Claim("comm","8GX0d7tWBaN9n5yF","item:tech5",11);
            Debug.Log("RangerCaches PASS, батарея бункера и технология из сейфа командного пункта");
        }

        static void CheckOrders(WorldState world,ActorState actor,CraftingStation point,RoomLayout room,FactoryPanel seller,CraftingStation work)
        {
            void Check(bool success,string detail)
            {
                if(!success)throw new InvalidOperationException("Амаранта. "+detail);
            }
            var catalog=CampaignCatalog.Load();
            int rep=world.campaign.reputation;
            long caps=HubTrade.Caps(actor);
            actor.weaponInventoryVersion=1;
            actor.actorType=actor.anatomy="pony";
            actor.owner=actor.id;
            void Reload()
            {
                world=StateJson.Copy(world);
                world.campaign.Validate();
                actor=world.Find("buyer");
            }
            HubTrade.Quote[] Rows()=>HubTrade.Offers(actor,TradePage.Orders,world,point).ToArray();
            void Submit(string id,bool accept,string op)
            {
                var quote=Rows().Single(q=>q.quest==id);
                Check(quote.allowed && (quote.amount==0)==accept &&
                    HubTrade.TryCommit(world,actor,point,room,quote.key,op) &&
                    !HubTrade.TryCommit(world,actor,point,room,quote.key,op+"2"),id+" / "+op);
            }
            void Finish(string dialogue,int expected=0)
            {
                Reload();
                Check(CampaignProgress.Finish(world.campaign,"src",dialogue,catalog,out int xp) && xp==expected &&
                    !CampaignProgress.Finish(world.campaign,"src",dialogue,catalog,out _),dialogue);
            }
            void Add(string name,int count=1)=>InventoryStacks.Add(actor,SharedInventory.Create("item:"+name,count));
            var disks=world.containers.Where(c=>c.level=="minst" && c.lootCategory is "term" or "info").ToArray();
            Check(disks.Length>0 && disks.All(c=>c.items.Count(i=>i.definition=="item:datast")==1 &&
                !c.items.Any(i=>i.definition is "item:data" or "item:disc")),"Терминалы Министерства "+disks.Length);
            world.campaign.conversations.Add("dialRanger6");
            Check(Rows().Length==5 && !HubTrade.Offers(actor,TradePage.Orders,world,work)
                .Any(o=>o.quest!=null && catalog.quests[o.quest].report==RangerOrders.Vendor),"Поручения в другом лагере");
            Submit("collectDatast",true,"start-disks");
            void Collect(int start,int count)
            {
                var shared=new SharedInventory(world);
                foreach(var disk in disks.Skip(start).Take(count))
                    CampaignCacheChecks.Claim(world,actor,shared,world.containers.Single(c=>c.id==disk.id),"item:datast",start++);
                actor.level=point.level;
                actor.Position=new Vector2(point.x,point.y);
            }
            Collect(0,3);
            Submit("collectDatast",false,"first-disks");
            Reload();
            Check(HubTrade.Caps(actor)==caps+1500,"Три диска");
            Collect(3,6);
            Submit("collectDatast",false,"last-disks");
            Check(HubTrade.Caps(actor)==caps+4000 && InventoryJournal.Count(actor,"item:datast")==1 &&
                actor.inventory.Any(i=>i.definition=="armor.amul_energ" && i.armorDurability>0),"Восемь дисков и амулет");
            Submit("collectBbatt",true,"start-batt");
            Add("bbatt");
            Submit("collectBbatt",false,"batt");
            Check(HubTrade.Caps(actor)==caps+6500 && InventoryJournal.Count(actor,"item:energ_6")==250 &&
                InventoryJournal.Count(actor,"item:p308_2")==40,"Батарея и боеприпасы");
            Submit("collectTech",true,"start-tech");
            Add("tech2");Add("tech5");
            Submit("collectTech",false,"tech-pair");
            Reload();
            Check(HubTrade.Caps(actor)==caps+11000,"Две технологии");
            Add("tech1");Add("tech3");Add("tech4");
            Submit("collectTech",false,"tech-rest");
            var weapon=actor.inventory.Single(i=>i.definition=="weapon:bel:grade:1");
            Check(HubTrade.Caps(actor)==caps+16500 && weapon.weaponState.conditionFraction is >=.60 and <=.85 &&
                ExportedWeaponItems.Working(weapon.definition),"Пять технологий и оружие");
            Submit("collectMotiv",true,"start-motiv");
            foreach(var stack in CampaignOrderSources.Collect(false))InventoryStacks.Add(actor,stack);
            Submit("collectMotiv",false,"motiv");
            Reload();
            Check(HubTrade.Caps(actor)==caps+20500 && InventoryJournal.Count(actor,"item:impgr")==10 &&
                InventoryJournal.Count(actor,"item:motiv")==0,"Десять мотиваторов");
            Submit(RangerOrders.Suit,true,"start-suit");
            Finish(RangerOrders.Offer);
            Add("enclarmor");
            Submit(RangerOrders.Suit,false,"suit");
            Finish(RangerOrders.Report);
            Check(!seller.Available(world,actor,room) && InventoryJournal.Count(actor,"item:enclarmor")==0 &&
                world.campaign.reputation==rep+9 && Rows().Length==0,"Передача брони и репутация");
            CampaignSupply.Refill(world.campaign);
            Reload();
            Check(seller.BeginConversation(world,actor,room),"Получение подогнанной брони");
            Finish(RangerOrders.Pickup,1000);
            CampaignOrders.GrantPickup(world,actor,RangerOrders.Pickup);
            Reload();
            CampaignSupply.Refill(world.campaign);
            Check(actor.inventory.Single(i=>i.definition=="armor.encl").armorDurability==25000 &&
                !seller.Available(world,actor,room),"Повторная выдача брони");
            Debug.Log("RangerOrders PASS, 5 заданий, 20500 крышек, терминалов в Министерстве "+disks.Length);
        }
    }
}
