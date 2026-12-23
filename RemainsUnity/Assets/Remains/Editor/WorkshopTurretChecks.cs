using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class WorkshopTurretChecks
    {
        const string Front="workshop",Rear="workshop:back:1";
        const string Gun=Front+":1,2:turr1b",Pane=Front+":1,2:window1b";

        static void Check(bool value,string message)
        {
            if(!value)throw new InvalidOperationException("Турели цеха. "+message);
        }

        internal static void Run(WorldState source)
        {
            var world=StateJson.Copy(source);
            var guns=world.actors.Where(a=>NpcCreatureBehaviours.BossTurret(a) && a.level is Front or Rear).ToArray();
            Check(guns.Length==3 && guns.Count(a=>a.level==Rear)==2 &&
                guns.All(a=>a.weapon=="weapon:turret10:grade:0" && a.turretControl==TurretControl.Normal &&
                    a.orders.HasFlag(NpcOrders.IgnoreFootsteps)),"Состав на двух слоях");
            var gun=world.Find(Gun);
            var weapon=WeaponCatalog.Get(gun.weapon);
            Check(weapon.damage==25 && weapon.wallBlockDamage==10 && weapon.magazineSize==30 &&
                Mathf.Approximately(weapon.cooldown,.1f) && Mathf.Approximately(weapon.reloadSeconds,55f/30) &&
                weapon.unlimitedReserve && weapon.stopAtTerrain && weapon.projectileSpeed==120,"Параметры turret10");
            var room=RoomLayout.Load(Front,world);
            var actor=world.actors.First(a=>a.player);
            actor.level=Front;actor.connected=true;actor.down=false;actor.health=100;
            var access=RoomTravelPointAuthoring.ReadAll(FactoryContentSources.Require(world,Front),Front)
                .Single(p=>p.id==CampaignRoute.WorkshopPassage);
            actor.Position=access.Arrival;
            string Rejection()=>TravelRules.Rejection(actor,Front,Rear,actor.generation,actor.lifecycleSequence,false,access,world);
            Check(Rejection()==TravelNotice.Unavailable && world.FindDoor(Pane).Blocks,"Переход до входа в зону");
            var damage=new DamageReceiver(new PrototypeDamageRule());
            var hit=new AttackEvent {level=Front,id="turret-hit",attacker=actor.id,weapon="pistol",sourcePlayer=true};
            float hp=gun.health;
            Check(AttackScope.Includes(hit,gun) && !damage.Apply(gun,hit,true) && gun.health==hp,"Неуязвимость корпуса");
            var origin=WeaponPose.RangedAnchor(gun);
            Check(Vector2.Distance(origin,gun.Position+Vector2.up*.4f)<.001f,"Смещение ствола "+origin);
            var visitor=actor.Copy();
            visitor.Position=new Vector2(30,8);
            Check(!NpcAttackRules.SeesTarget(gun,visitor,room,origin,.55f) &&
                DroneCombat.Closest(gun,room,new[]{visitor,actor})==actor,"Граница наблюдения");
            Check(NpcAttackRules.TryBegin(gun,actor),"Начало выстрела");
            actor.Position=new Vector2(47,1);
            Check(FactoryContentSources.EnterCampaignArea(world,actor) && world.campaign.workshopBypassed &&
                !gun.down && !gun.attackBusy && gun.turretControl==TurretControl.Offline && gun.weaponAngle==-90 &&
                world.FindDoor(Pane).Destroyed && guns.Where(g=>g.level==Rear).All(g=>g.turretControl==TurretControl.Normal),
                "Отключение, отмена выстрела, стекло или задний слой");
            Check(!FactoryContentSources.EnterCampaignArea(world,actor),"Повтор команды");
            actor.Position=access.Arrival;
            Check(Rejection()==null,"Проход после команды "+Rejection());
            world.campaign.completed.Add(CampaignOrders.Paints);
            world.campaign.paintKeyReady=false;
            actor.Position=new Vector2(81.6f,8.8f);
            Check(FactoryContentSources.EnterCampaignArea(world,actor) && world.campaign.workshopResupplied &&
                world.campaign.paintKeyReady,"Обновление у торговцев");
            world.campaign.paintKeyReady=false;
            world=StateJson.Copy(world);
            actor=world.Find(actor.id);
            Check(!FactoryContentSources.EnterCampaignArea(world,actor) && !world.campaign.paintKeyReady &&
                access.Available(world) && world.FindDoor(Pane).Destroyed && world.Find(Gun).turretControl==TurretControl.Offline,
                "Сохранение отключения, двери, стекла и пополнения");
            TurretRoomChecks.CheckGarrison(gun.actorType);
            Debug.Log("WorkshopTurretChecks PASS, три установки, отмена выстрела, переход, стекло, пополнение и загрузка.");
        }
    }
}
