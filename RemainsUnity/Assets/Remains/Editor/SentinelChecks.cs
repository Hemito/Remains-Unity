using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;
using Move=Remains.Domain.SentinelAttack.Action;

namespace Remains.Editor
{
    internal static class SentinelChecks
    {
        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();WeaponRigs.Load();
            var room=new RoomLayout {id="workshop",left=-30,right=30,bottom=-1,top=30,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-30,y=-1,width=60,height=1}}};
            RoomSurfaces.Prepare(room);
            foreach(string gun in new[]{"robogatl","robominigun"})
            {
                string type="sentinel-"+gun;
                CheckAttack(new ActorState {id="guard",actorType=type,anatomy=type,level=room.id,
                    facing=1,health=360,weapon="weapon:"+gun+":grade:0"},room);
            }
        }

        internal static void CheckAttack(ActorState source,RoomLayout room)
        {
            var actor=source.Copy();
            actor.owner="one";
            actor.factoryEnemy=FactoryEnemyScaling.Roll(104,"workshop:0,2:pNkBKDQDnl3AZqWB",2,FactoryEnemyScaling.Unit,360,0);
            actor.attackCooldown=2;
            var target=new ActorState {id="guest",actorType="pony",player=true,connected=true,level=actor.level,health=100};
            void Check(bool good,string message)
            {
                if(!good)throw new InvalidOperationException($"Страж {actor.actorType} в {target.Position}. {message}");
            }
            Move At(float x,float y,double now=10)
            {
                target.Position=new Vector2(x,y);
                return SentinelAttack.Select(actor,target,now);
            }
            float aligned=Anatomy.Movement(actor).height-Anatomy.Movement(target).height*.5f;
            Check(At(3.19f,aligned)==Move.None && At(-3.2f,aligned)==Move.Launch &&
                At(3.2f,aligned)==Move.Launch && At(2,aligned+1.59f)==Move.None &&
                At(2,aligned+1.61f)==Move.Launch && At(2,aligned-1.61f)==Move.Launch,"Границы обстрела");
            float touch=(Anatomy.Movement(actor).width+Anatomy.Movement(target).width)*.5f;
            Check(At(touch+.01f,aligned)==Move.None && At(.5f,aligned)==Move.Ram,"Перекрытие тел");
            var hit=NpcNaturalAttack.Touch(actor,target,0);
            Check(hit!=null && NpcNaturalAttack.Definition(actor.actorType) is {damage:25,damageType:DamageTypes.Physical},
                "Параметры удара");
            NpcNaturalAttack.ValidateEvent(hit,actor);
            var sounds=ActorTypes.Get(actor.actorType).attackSounds;
            Check(sounds is {Length:1} && sounds[0]=="exported:sound:46" && AudioClipSource.Load(sounds[0])!=null,
                "Запись удара hit_flesh");
            SentinelAttack.Record(actor,Move.Ram,10,true);
            Check(At(.5f,aligned,10.99)==Move.None && At(8,0)==Move.Launch,"Восстановление после удара");
            var gun=WeaponCatalog.Get(SentinelAttack.Rocket);
            var shot=CreatureSpells.Shot(actor,target,gun.id,room);
            Check(shot!=null && !CreatureSpells.Allows(target,gun.id) && CreatureSpells.Active(null,actor,gun.id) &&
                Mathf.Approximately(shot.originY,1.8f),"Встроенная ракетница");
            RangedShotPreparation.ValidateOwner(shot,actor,"check",gun,null);
            var blast=WeaponCatalog.Get(gun.impactBlast);
            Check(gun.damage==50 && gun.cooldown==5 && gun.projectileSpeed==6 && Mathf.Approximately(gun.flightAcceleration,12.6f)
                && Mathf.Approximately(FactoryEnemyScaling.AttackFactor(shot),1+actor.factoryEnemy.enemyLevel*.1f)
                && blast.explosive && blast.damage==150 && Mathf.Approximately(blast.range,3.6f),"Параметры ракеты и взрыва");
            // Add a wall after takeoff. Restore the in-flight shot under a new owner.
            var cover=new RoomLayout {id=room.id,left=-30,right=30,bottom=-1,top=30,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=4,y=0,width=1,height=4}}};
            RoomSurfaces.Prepare(cover);
            Check(CreatureSpells.Shot(actor,target,gun.id,cover)==null,"Пуск за укрытием");
            shot.sourceOwner=actor.owner;
            ProjectileLaunch.PrepareOwnerLaunch(shot,gun,.5f,.5f);
            var flight=ProjectileLaunch.Create(shot,gun);
            Check(ProjectileLifecycle.AcceptProgress(flight,actor.owner,flight.generation,1,1,false),"Начало полёта");
            target.owner="two";
            var restored=StateJson.Copy(new WorldState {actors={target},projectiles={flight}});
            ProjectileLifecycle.BeginSession(restored);
            ProjectileLifecycle.Reassign(restored,new[]{"two"});
            var next=restored.projectiles[0];
            float limit=ShotObstacles.Limit(cover,shot.Origin,shot.End)*Vector2.Distance(shot.Origin,shot.End);
            Check(next.traveled==1 && next.owner=="two" && next.launch.id==shot.id &&
                !ProjectileLifecycle.AcceptProgress(next,"one",flight.generation,2,limit,true) &&
                ProjectileLifecycle.AcceptProgress(next,"two",next.generation,1,limit,true) &&
                !ProjectileLifecycle.AcceptProgress(next,"two",next.generation,2,limit,true) &&
                Mathf.Approximately(next.Path().Position.x,4),"Повторное попадание или пролёт сквозь стену");
            SentinelAttack.Record(actor,Move.Launch,10,true);
            var old=actor;
            actor=StateJson.Copy(actor);
            actor.owner="two";actor.generation++;
            Check(!ActorVersion.CanPublishOwnerState(old,actor) && At(.5f,aligned,10.99)==Move.None &&
                At(.5f,aligned,11)==Move.Ram && At(8,0,14.999)==Move.None && At(8,0,15)==Move.Launch &&
                actor.attackCooldown==2 && actor.weapon==source.weapon,"Смена владельца и независимые таймеры");
            target.connected=false;
            Check(At(8,0,16)==Move.None,"Отключившийся игрок");
            Debug.Log($"SentinelChecks PASS {actor.actorType} {shot.weapon} {blast.id}");
        }
    }
}
