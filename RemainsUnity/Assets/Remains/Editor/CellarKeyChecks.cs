using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CellarKeyChecks
    {
        static void Require(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Подвал Кантерлота, key_rar. "+context);
        }

        public static void Check(WorldState seed,string level,RoomContentBatch batch)
        {
            Require(ItemUseDetails.InfoKey(CampaignKeys.CellarItem)=="item:key_rar[0]/info[0]","Описание ключа");
            var origin=StateJson.Copy(seed);
            FactoryPreparation.CreateRegion(origin,CampRooms.Bar);
            FactoryContentSources.Prepare(origin,CampRooms.Bar);
            var bar=RoomLayout.Load(CampRooms.Bar,origin);
            var shop=bar.stations.Single(p=>p.kind==CampRooms.Maps);
            var marker=batch.doors.doors.Single(d=>d.campaignKey==CampaignKeys.Cellar);
            Require(marker is {switchLocked:true,integrity:null,skillLock:null,CanInteract:false},"Исходная дверь");
            var rules=GameplayRuleSet.CreateDefault();
            foreach(bool buyFirst in new[]{true,false})
            {
                var world=StateJson.Copy(origin);
                if(!buyFirst)RoomContentInstaller.Apply(world,batch);
                var actor=new ActorState{id="buyer",player=true,connected=true,health=100,level=CampRooms.Bar,
                    Position=new Vector2(shop.x,shop.y),actorType="pony",anatomy="pony",progression=new CharacterProgression()};
                world.actors.Add(actor);
                HubTrade.Quote Offer()=>HubTrade.Offers(actor,TradePage.Buy,world,shop).SingleOrDefault();
                bool Buy(string key,string op)=>HubTrade.TryCommit(world,actor,shop,bar,key,op);
                actor.progression.skills["barter"]=13;
                Require(Offer()==null && !shop.OffersPage(TradePage.Orders) &&
                    !HubTrade.Offers(actor,TradePage.Buy,world).Any(o=>o.id==CampaignKeys.CellarItem),"Продажа вне бара или до ранга 4");
                actor.progression.skills["barter"]=14;
                var quote=Offer();
                Require(quote is {id:CampaignKeys.CellarItem,allowed:false,stock:1,caps:11600} &&
                    !Buy(quote.key,"poor"),"Цена и отказ без крышек, цена "+quote?.caps);
                InventoryStacks.Add(actor,SharedInventory.Create("item:money",20000));
                actor.progression.skills["barter"]=13;
                Require(!Buy(quote.key,"low"),"Покупка по устаревшему рангу");
                actor.progression.skills["barter"]=14;
                actor.Position+=Vector2.right*6;
                Require(!Buy(quote.key,"far"),"Покупка издалека");
                actor.Position=new Vector2(shop.x,shop.y);
                Require(Offer().allowed && Buy(quote.key,"buy-key") && !Buy(quote.key,"buy-key") && !Buy(quote.key,"repeat") &&
                    HubTrade.Caps(actor)==8400 && InventoryJournal.Count(actor,CampaignKeys.CellarItem)==1,"Покупка или повтор");
                world=StateJson.Copy(world);
                actor=world.Find(actor.id);
                actor.progression.AwardExperience(5000);
                Require(Offer()==null && actor.progression.trade.bought[CampaignKeys.CellarItem].count==1,"Повторная продажа после загрузки");
                if(buyFirst)RoomContentInstaller.Apply(world,batch);
                var door=world.FindDoor(marker.id);
                if(!buyFirst)
                {
                    door.switchLocked=false;
                    door.campaignKey=null;
                    int backups=0;
                    for(int i=0;i<2;i++)DoorContentInstaller.RestoreUnusedSkillLocks(world,new[]{batch.doors},()=>backups++);
                    Require(backups==1 && door.campaignKey==CampaignKeys.Cellar && door.switchLocked,"Миграция старой двери");
                }
                actor.level=level;
                actor.Position=new Vector2(door.x-1,door.y);
                var guest=new ActorState{id="friend",player=true,connected=true,health=100,level=level,Position=actor.Position,
                    actorType="pony",anatomy="pony"};
                world.actors.Add(guest);
                string Aim(ActorState player)=>InteractionSelection.Select(world,player,rules,door.InteractionBounds.center).id;
                DoorChange Request(ActorState player,long revision,bool open)=>DoorRequestRules.Apply(world,player,world.worldId,door.id,
                    player.generation,player.lifecycleSequence,revision,open,false,rules.DoorAccess,out _,DoorRequestRules.HoldSeconds(world,door));
                long first=door.revision;
                var keyItem=actor.inventory.Single(i=>i.definition==CampaignKeys.CellarItem);
                actor.inventoryReservations[keyItem.id]=1;
                Require(Request(actor,first,true)==DoorChange.Rejected,"Зарезервированный ключ");
                actor.inventoryReservations.Remove(keyItem.id);
                Require(Aim(actor)==door.id && Aim(guest)!=door.id && Request(guest,first,true)==DoorChange.Rejected &&
                    Request(actor,first+1,true)==DoorChange.Rejected && door.switchLocked && !door.open,"Доступ без ключа или по чужой ревизии");
                var ticks=new WorldTickComposer();
                var client=StateJson.Copy(world);
                var recovery=new WorldTickTexts(client);
                Require(ticks.Next(world,_=>true)==null,"Начальная копия");
                WorldChanges.Clear(world);
                Require(Request(actor,first,true)==DoorChange.Changed && door.open && !door.switchLocked &&
                    InventoryJournal.Count(actor,CampaignKeys.CellarItem)==1 && !world.trials[level].completed,"Отпирание");
                world.revision++;
                Require(ticks.TryDoor(world,world.DoorIndex(door.id),out var tick),"Такт отпирания");
                var wire=StateJson.Copy(tick);
                WorldTickApplier.Apply(client,WorldTickApplier.Parse(client,wire,recovery),null);
                recovery.Apply(wire);
                Require(StateJson.ToJson(client)==StateJson.ToJson(world) &&
                    recovery.Composition(WorldTickLists.Template(world)).Json==StateJson.ToJson(world),"Копия гостя и резерв");
                Require(Request(guest,door.revision,false)==DoorChange.Changed,"Закрытие гостем");
                world=StateJson.Copy(world);
                door=world.FindDoor(marker.id);
                guest=world.Find(guest.id);
                DoorContentInstaller.RestoreUnusedSkillLocks(world,new[]{batch.doors},()=>throw new InvalidOperationException("Повторная блокировка"));
                Require(door.CanInteract && !door.open && Request(guest,door.revision,true)==DoorChange.Changed,"Повторный вход без ключа");
                Debug.Log($"CellarKey PASS {level}, покупка до установки {buyFirst}, цена {quote.caps}, загрузка, гость и копия.");
            }
        }
    }
}
