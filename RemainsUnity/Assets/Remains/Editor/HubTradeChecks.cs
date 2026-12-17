using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class HubTradeChecks
    {
        public static void Run()
        {
            WeaponCatalog.Load();
            Anatomy.Load();
            var hub=RoomLayout.Load("hub");
            var point=hub.stations.First(HubTrade.Available);
            var world=new WorldState();
            ActorState Player(string id)
            {
                var player=new ActorState{id=id,level="hub",connected=true,player=true,
                    progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
                world.actors.Add(player);
                return player;
            }
            var actor=Player("buyer");
            var other=Player("observer");
            void Give(string id,int amount)=>InventoryStacks.Add(actor,SharedInventory.Create(id,amount));
            HubTrade.Quote Offer(TradePage page,string id)=>HubTrade.Offers(actor,page).Single(q=>q.id==id);
            bool Commit(HubTrade.Quote quote,string operation)=>HubTrade.TryCommit(world,actor,point,hub,quote.key,operation);
            void Deliver(string id,int amount)
            {
                Give(id,amount);
                var offer=Offer(TradePage.Orders,id);
                if(!Commit(offer,id+amount) || Commit(offer,id+amount+"-again"))
                    throw new InvalidOperationException("Сдача заказа "+id);
            }

            Give("item:gem1",2);
            var gem=actor.inventory.Single();
            actor.inventoryReservations[gem.id]=1;
            var sale=Offer(TradePage.Sell,"item:gem1");
            if(sale.caps!=50 || sale.amount!=1 || !Commit(sale,"sale") || Commit(sale,"sale") ||
                actor.inventory.Single(x=>x.id==gem.id).count!=1 || HubTrade.Caps(actor)!=50 || HubTrade.Caps(other)!=0)
                throw new InvalidOperationException("Продажа ценностей с резервом.");
            actor.inventoryReservations.Clear();
            var tool=Offer(TradePage.Buy,"item:screwdriver");
            if(tool.caps!=10 || HubTrade.TryCommit(world,actor,hub.stations.First(s=>s.kind!="work"),hub,tool.key,"wrong") ||
                HubTrade.TryCommit(world,actor,point,hub,tool.key+"0","forged") || !Commit(tool,"tool") ||
                HubTrade.Caps(actor)!=40 || InventoryJournal.Count(actor,tool.id)!=1 ||
                HubTrade.Offers(actor,TradePage.Buy).Any(o=>o.id==tool.id))
                throw new InvalidOperationException("Покупка запасной отвёртки.");
            Give("money",10);
            if(!Commit(Offer(TradePage.Buy,"item:pot1"),"potion") || HubTrade.Caps(actor)!=0 ||
                Commit(Offer(TradePage.Buy,"item:pot1"),"unpaid") || InventoryJournal.Count(actor,"item:pot1")!=1)
                throw new InvalidOperationException("Покупка за крышки старых и новых сохранений.");

            var normal=Offer(TradePage.Buy,"item:pin");
            actor.progression.skills["barter"]=9;
            var skilled=Offer(TradePage.Buy,"item:pin");
            actor.progression.perks["econom"]=1;
            var better=Offer(TradePage.Buy,"item:pin");
            if(skilled.caps>=normal.caps || skilled.stock<=normal.stock || better.stock!=skilled.stock+4)
                throw new InvalidOperationException("Торговля и Экономист.");
            int before=Offer(TradePage.Buy,"item:pot1").caps;
            Give("item:stat_fl",1);
            if(Offer(TradePage.Buy,"item:pot1").caps>=before)
                throw new InvalidOperationException("Не действует скидка от статуэтки.");
            Deliver("item:fan",3);
            actor.progression=StateJson.Copy(actor.progression);
            Deliver("item:fan",7);
            Deliver("item:lamp",10);
            Deliver("item:kofe",10);
            if(InventoryJournal.Count(actor,"item:strickle")!=1 || HubTrade.Caps(actor)!=1000)
                throw new InvalidOperationException("Общая премия за три поставки механику.");
            Deliver("item:motiv",10);
            Deliver("item:col2",12);
            Give("item:col1",19);
            if(Commit(Offer(TradePage.Orders,"item:col1"),"incomplete"))throw new InvalidOperationException("Неполная коллекция.");
            Deliver("item:col1",1);
            if(actor.progression.experience!=1000 || actor.progression.skillPoints!=1 || HubTrade.Caps(actor)!=8400 ||
                InventoryJournal.Count(actor,"item:impgr")!=10 || InventoryJournal.Count(actor,"item:repair")!=1 ||
                HubTrade.Offers(StateJson.Copy(actor),TradePage.Orders).Count!=0 || HubTrade.Offers(other,TradePage.Orders).Count!=6)
                throw new InvalidOperationException("Награды заказов или независимость персонажей.");
        }
    }
}
