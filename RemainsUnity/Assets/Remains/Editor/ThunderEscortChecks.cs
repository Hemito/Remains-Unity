using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ThunderEscortChecks
    {
        static void VerifyBlasts()
        {
            var world=new WorldState();
            var pilot=new ActorState{id="pilot",player=true,connected=true,level="thunder"};
            var ship=new ActorState{id=CampaignFinal.ShipId,actorType="thunderhead",level="thunder"};
            world.actors.Add(pilot);world.actors.Add(ship);
            for(int i=0;i<1247;i++)
            {
                string key="impact:"+i;
                var gun=WeaponCatalog.Get(ThunderBattery.Gun(4+i%2));
                world.explosions.Add(new ExplosionState {attack=new AttackEvent {id=key,weapon=gun.impactBlast},
                    players={pilot.id},enemies={ship.id}});
                if(i<1243)pilot.resolvedExplosions.Add(key);
                if(i<1239 || i>=1243)ship.resolvedExplosions.Add(key);
            }
            world.explosions.Add(new ExplosionState {attack=new AttackEvent {id="other",weapon="ordinary"}});
            ExplosionRules.Collect(world);
            if(world.explosions.Count!=9 || world.explosions[0].attack.id!="impact:1239")
                throw new InvalidOperationException("Потеряны решения владельцев или остались подтверждённые взрывы.");
            for(int i=1239;i<1247;i++)(i<1243?ship:pilot).resolvedExplosions.Add("impact:"+i);
            ExplosionRules.Collect(world);
            if(world.explosions.Count!=1 || world.explosions[0].attack.id!="other" ||
                pilot.resolvedExplosions.Count!=1247 || ship.resolvedExplosions.Count!=1247)
                throw new InvalidOperationException("Неверная очистка залпов после подтверждения.");
        }

        public static void Run()
        {
            void Check(bool success,string error)
            {
                if(!success)throw new InvalidOperationException("Сопровождение Тандерхеда, "+error);
            }
            WeaponCatalog.Load();WeaponRigs.Load();Anatomy.Load();ActorTypes.Load();
            var escort=new ThunderEscort(CreatureCatalog.Load());
            var random=new System.Random(104);
            var room=new RoomLayout{id="thunder",openSky=true,right=115.2f,top=60,spawnX=30,spawnY=40,
                platforms=Array.Empty<RoomSurface>(),ladders=Array.Empty<RoomLadder>()};
            var world=new WorldState {seed=104,worldId="escort",campaign=new CampaignState()};
            var ship=new ActorState {id=CampaignFinal.ShipId,actorType="thunderhead",anatomy="thunderhead",level="thunder",
                health=200000,creature=new NpcCreatureState {thunder=new ThunderFlight()}};
            ship.creature.thunder.Step(ship,room,0);
            world.actors.Add(ship);
            var pilot=new ActorState {id="pilot",player=true,connected=true,level="thunder",health=500,Position=new Vector2(30,40)};
            var players=new[]{pilot};
            bool Emit()=>escort.Step(world,players,random);
            Check(!Emit(),"начало боя с сюжетным кораблём без этажа");
            ship.health=134000;
            Check(!Emit(),"ранний вылет");
            ship.health=132000;
            pilot.connected=false;
            Check(!Emit(),"нет пилота");
            pilot.connected=true;
            Check(Emit() && !Emit(),"первый вылет");
            world=StateJson.Copy(world);
            ship=world.Find(CampaignFinal.ShipId);
            Check(!Emit(),"повтор после загрузки");
            var child=world.actors.Single(x=>x.actorType==DroneCombat.Escort);
            var brain=child.creature.drone;
            Check(Mathf.Abs(child.x-111.2f)<.001f && child.factoryEnemy==null && child.health==7000 &&
                NpcActivity.Awake(players,child) && !string.IsNullOrEmpty(DroneCombat.Gun(child)),"позиция, здоровье, оружие или сон");
            var recoil=new SmoothWeaponRecoilRule();
            for(int i=1;i<=6;i++)
            {
                brain.airWing.weapon=ThunderBattery.Gun(i);
                var shot=CreatureSpells.Shot(child,pilot,DroneCombat.Gun(child),room);
                Check(shot!=null && !AttackScope.CanAffect(shot,ship,true) && AttackScope.CanAffect(shot,pilot,true),"цель "+i);
                Check(!CreatureSpells.Allows(child,ThunderBattery.Gun(i%6+1)),"чужой ствол "+i);
                RangedShotPreparation.ValidateOwner(shot,child,world.worldId,WeaponCatalog.Get(shot.weapon),recoil);
                RangedShotPreparation.ValidateReceived(shot,world.worldId);
            }
            Check(brain.Step(child,ActorTypes.Get(child.actorType).motion,room,pilot,1f/30) && child.vx<0,"преследование и выстрел");
            var hull=Anatomy.Movement(child);
            var sky=ship.creature.thunder.Sky;
            foreach(var v in new[]{Vector2.down,Vector2.up,Vector2.left,Vector2.right})
            {
                child.Position=sky.center;
                child.Velocity=v*200;
                var hit=FlyerMotion.Step(child,room,child.Velocity,0,1);
                Check((v.x==0?hit.BlockedY:hit.BlockedX) && brain.airWing.Active(child.Position) &&
                    child.y+hull.height<=sky.yMax+.001f && child.y>=sky.yMin &&
                    child.Velocity==Vector2.zero && DroneCombat.Closest(child,room,players)==pilot,
                    "вылет за границу "+v+" "+child.Position);
            }
            child.Position=new Vector2(pilot.x,.01f);
            child.Velocity=Vector2.down*10;
            brain.retreat=30;
            for(int t=0;t<30;t++)
            {
                brain.Step(child,ActorTypes.Get(child.actorType).motion,room,pilot,1f/30);
                Check(brain.airWing.Active(child.Position),"отступление под арену "+child.Position);
            }
            child.Position=new Vector2(44.68884f,-3.04049158f);
            child.Velocity=new Vector2(2,-4);
            var lost=StateJson.Copy(world).Find(child.id);
            Check(DroneCombat.RestoreEscort(lost) && !DroneCombat.RestoreEscort(lost) &&
                lost.y==sky.yMin && lost.vx==2 && lost.vy==0 &&
                DroneCombat.Closest(lost,room,players)==pilot,"сохранение с дроном ниже арены");
            child.down=true;child.health=0;
            VerifyBlasts();
            var settings=MovementSettings.Load();
            child.y=3;child.vy=-12;
            for(int t=0;t<90;t++)PassiveActorMotion.Step(child,room,1f/30,settings);
            Check(child.y==sky.yMin && child.vy==0,"обломки ниже неба");
            child.y=-3523.11f;child.vy=-66;
            var debris=StateJson.Copy(world).Find(child.id);
            PassiveActorMotion.Step(debris,room,1f/30,settings);
            Check(debris.y==sky.yMin && debris.vy==0 && debris.down,"обломки за границей в старом снимке");
            var fallenPilot=new ActorState{id="fallen",actorType="pony",player=true,down=true,level="thunder",
                x=30,y=.01f,vy=-8};
            PassiveActorMotion.Step(fallenPilot,room,1f/30,settings);
            Check(fallenPilot.y==0 && fallenPilot.vy==0,"пилот без управления под ареной");
            room.openSky=false;
            PassiveActorMotion.Step(fallenPilot,room,1f/30,settings);
            Check(fallenPilot.y<0 && fallenPilot.vy<0,"невидимая опора под палубой");
            room.openSky=true;
            child.y=0;child.vy=0;
            Check(!Emit(),"возврат погибшего");
            ship.health=1;
            for(int i=0;i<9;i++)Check(Emit(),"выход "+i);
            Check(world.campaign.thunderEscorts==10 && !Emit() &&
                world.actors.Count(actor=>actor.actorType==DroneCombat.Escort)==10,"верхний порог");
            var scaled=new WorldState {seed=104,worldId="scaled",campaign=new CampaignState()};
            ship.factoryEnemy=FactoryEnemyScaling.Roll(104,ship.id,0,FactoryEnemyScaling.Unit,200000);
            scaled.actors.Add(ship);
            Check(escort.Step(scaled,players,random) && scaled.actors.Single(x=>x.actorType==DroneCombat.Escort)
                .factoryEnemy.baseHealth==7000,"вариант с масштабированием");
            Debug.Log("ThunderEscort PASS, 10 дронов, 6 вооружений, сопровождение, проверка выстрелов и загрузка.");
        }
    }
}
