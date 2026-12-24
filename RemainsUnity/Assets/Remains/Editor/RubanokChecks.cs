using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class RubanokChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Рубанок. "+detail);
        }

        public static void Run(WorldState source,string level,RoomLayout room)
        {
            var world=StateJson.Copy(source);
            var boss=world.Find(level+":0,0:slaversF1");
            Check(boss?.actorType=="slaver2-wquest1" && boss.weapon==LostPistol.Pistol && boss.factoryEnemy.trialHero &&
                room.stationaryWhenCalm.Contains(boss.id) && room.ignoresBroadcast.Contains(boss.id) &&
                ActorTypes.Get(boss.actorType).perception.hearingDistance==6,"Положение, слух или вооружение");
            var gun=boss.inventory.Single(i=>i.definition==LostPistol.Pistol);
            var definition=WeaponCatalog.Get(gun.definition);
            Check(gun.weaponState.rounds==12 && definition.magazineSize==12 && definition.ammo=="item:p308" &&
                definition.damage==26 && Mathf.Approximately(definition.cooldown,.3f) && definition.reloadSeconds==1,
                "Параметры пистолета");
            DroppedItemShapeCatalog.Require(gun.definition).Validate();

            var player=new ActorState {id="collector",owner="person",connected=true,player=true,health=100,
                level="hub",weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(player);
            var story=world.campaign=new CampaignState();
            var hub=RoomLayout.Load("hub",world);
            var station=hub.stations.Single(p=>p.kind==CampDialogue.Gunsmith);
            player.Position=new Vector2(station.x,station.y);
            var catalog=CampaignCatalog.Load();
            HubTrade.Quote Offer(CampaignState state)=>HubTrade.Offers(player,TradePage.Orders,new WorldState{campaign=state},station)
                .SingleOrDefault(o=>o.id==LostPistol.Pistol);
            bool Give(string key,string id)=>HubTrade.TryCommit(world,player,station,hub,key,id);
            Check(Offer(null)==null && Offer(story)==null,"Доступ до Манехэттена или в свободной игре");
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(14)-1;
            Check(Offer(story)==null,"Доступ без карты на 14-м уровне");
            player.progression.experience++;
            Check(Offer(story) is {allowed:true},"Доступ без карты на 15-м уровне");
            player.progression.experience=0;
            story.objectives.Add("storyMane",new(){1});
            var request=Offer(story);
            Check(request is {allowed:true,amount:0} && Give(request.key,"ask") && !Give(request.key,"ask2") &&
                CampaignProgress.Finish(story,"hub",LostPistol.Offer,catalog,out _) && Offer(story) is {allowed:false},"Взять задание");
            player.level=level;player.Position=boss.Position;
            boss.down=true;boss.health=0;
            var items=new SharedInventory(world);
            Check(items.PrepareClaim("gun",InventorySource.BodyId(boss.id),gun.id,player,out var reason),"Подбор "+reason);
            Check(!story.Done(LostPistol.Id,1),"До подтверждения");
            items.CommitGrant(world.pendingGrants.Single());
            world=StateJson.Copy(world);player=world.Find("collector");story=world.campaign;
            player.level="hub";player.Position=new Vector2(station.x,station.y);
            Check(story.Done(LostPistol.Id,1) && WeaponInventory.Select(player,gun.id,out _),"Подбор и загрузка");
            var turn=Offer(story);
            player.inventoryReservations.Add(gun.id,1);
            Check(!Give(turn.key,"held"),"Резерв");
            player.inventoryReservations.Clear();
            Check(Give(turn.key,"return") && !Give(turn.key,"return") && !Give(turn.key,"another") &&
                player.equippedWeaponItem==null && player.inventory.All(i=>i.definition!=gun.definition),"Сдача без повтора");
            var reward=player.inventory.Single(i=>i.definition=="weapon:psc:grade:1");
            Check(reward is {count:1,weaponState:{rounds:0,conditionFraction:1}} &&
                player.inventory.Single(i=>i.definition=="item:p50mg").count==50 &&
                player.inventory.Single(i=>i.definition=="item:p308").count==12,"Награда и возврат патронов");
            story=StateJson.Copy(story);
            Check(CampaignProgress.Finish(story,"hub",LostPistol.Report,catalog,out _) && story.reputation==3 &&
                !CampaignProgress.Finish(story,"hub",LostPistol.Report,catalog,out _) && Offer(story)==null &&
                story.completed.Contains(LostPistol.Id),"Разговор после загрузки");
            story.Validate();
            Debug.Log("RubanokChecks PASS, обыск, резерв, сохранение, возврат 12 патронов, награда и репутация");
        }
    }
}
