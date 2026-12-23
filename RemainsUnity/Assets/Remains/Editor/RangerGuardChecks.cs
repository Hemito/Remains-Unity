using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class RangerGuardChecks
    {
        const string Level="src";
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Охрана лагеря рейнджеров. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            FactoryPreparation.CreateRegion(world,Level);
            LevelTimeMigration.Prepare(world,new[]{Level});
            FactoryContentSources.Prepare(world,Level);
            try
            {
                var room=FactoryContentSources.Require(world,Level);
                var batch=RoomContentBatch.Read(room,Level);
                var older=StateJson.Copy(world);
                older.contentPatches.Add(Level+":base:factory-generated:creatures-v1");
                RoomContentInstaller.Apply(world,batch);
                RoomContentInstaller.Apply(older,batch);
                Verify(world,room.GetComponent<FactoryLevelRoot>());
                Verify(older,room.GetComponent<FactoryLevelRoot>());
                var sentry=older.actors.Single(x=>x.level==Level && x.id.EndsWith(":uC73xwT5M0kqgbp1"));
                Perception(sentry.Copy(),older.actors.Single(x=>x.level==Level && NpcPost.Guard(x) && !SapientPonies.Is(x)).Copy());
                sentry.health=15;
                string[] loot=sentry.inventory.Select(i=>i.id).ToArray();
                var saved=StateJson.Copy(older);
                RoomContentInstaller.Apply(saved,batch);
                var restored=saved.Find(sentry.id);
                Check(restored.health==15 && NpcPost.Guard(restored) && restored.inventory.Select(i=>i.id).SequenceEqual(loot) &&
                    saved.actors.Count(a=>a.level==Level && NpcPost.Guard(a))==6,"повторная установка изменила гарнизон");
                Debug.Log("RangerGuardChecks PASS, пять рейнджеров и турель, старый лагерь, сохранение, ответный огонь.");
            }
            finally {FactoryContentSources.Discard(world,Level);}
            Surface();
            PonyBrainChecks.Run();
            NpcPerceptionChecks.Run();
            NpcPerceptionIntegrationChecks.Run();
            FactoryEnemyScalingChecks.Run();
        }

        static void Perception(ActorState sentry,ActorState turret)
        {
            var root=new GameObject("Проверка целей охраны");
            try
            {
                var session=root.AddComponent<CoopSession>();
                var world=new WorldState();
                sentry.owner=turret.owner="local";
                sentry.Position=Vector2.zero;sentry.facing=1;
                turret.Position=new Vector2(1,1);
                var player=new ActorState {id="player",player=true,connected=true,level=Level,x=2,owner="local"};
                var enemy=new ActorState {id="intruder",level=Level,x=4,health=100,actorType="raider",anatomy="raider",facing=-1};
                world.actors.AddRange(new[]{sentry,turret,player,enemy});
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                typeof(CoopSession).GetProperty("LocalOwner").SetValue(session,"local");
                var room=Arena();
                var geometry=new SimulationGeometry(_=>room);
                geometry.Reconcile(world);
                var senses=new NpcSenses(session,geometry) {LevelBrightness=(_,_)=>1};
                var index=new ActorFrameIndex();
                index.Reconcile(world);
                senses.Step(sentry,1,index.Players,index);
                Check(sentry.target==null,"рейнджер сам нашёл противника");
                senses.Alarm(sentry,enemy);
                senses.Step(sentry,.1f,index.Players,index);
                Check(sentry.target==enemy.id,"ответная цель потеряна при опросе зрения");
                turret.turretControl=TurretControl.Allied;
                var nearby=new System.Collections.Generic.List<ActorState>();
                index.NearbyNpcs(turret,10,nearby);
                Check(nearby.Count==1 && nearby[0]==enemy,"союзник в списке целей перепрограммированной турели");
                enemy.down=true;
                senses.Step(sentry,.1f,index.Players,index);
                Check(sentry.target==null,"обстрел лежащего противника");
                Debug.Log("RangerGuardChecks Perception PASS, ответ на урон, проверка индекса и сброс цели.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        static void Surface()
        {
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            FactoryPreparation.CreateRegion(world,"pis");
            LevelTimeMigration.Prepare(world,new[]{"pis"});
            FactoryContentSources.Prepare(world,"pis");
            try
            {
                var room=FactoryContentSources.Require(world,"pis");
                var batch=RoomContentBatch.Read(room,"pis");
                RoomContentInstaller.Apply(world,batch);
                var markers=room.GetComponent<FactoryLevelRoot>().Objects;
                var first=world.Find(markers.Single(p=>p.Source.Code=="bJg14ht9A4x6Z5h8").Id);
                var second=world.Find(markers.Single(p=>p.Source.Code=="Ck6QGXCnOlZNtZnU").Id);
                foreach(var actor in new[]{first,second})
                {
                    var profile=actor.factoryEnemy;
                    Check(NpcPost.Guard(actor) && NpcPost.Sniper(actor) && actor.facing==1 &&
                        profile.baseHealth==20*CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth,
                        "снайпер у Стойла Пи "+actor.id);
                    actor.orders&=~NpcOrders.PlayerFaction;
                    profile.baseHealth/=20;profile.maxHealth/=20;
                }
                first.health=first.factoryEnemy.maxHealth*.35f;
                first.target=first.attackTarget="guest";first.attackBusy=true;
                second.health=0;second.down=true;
                var saved=StateJson.Copy(world);
                RoomContentInstaller.Apply(saved,batch);
                var survivor=saved.Find(first.id);
                var fallen=saved.Find(second.id);
                Check(NpcPost.Guard(survivor) && NpcPost.Guard(fallen) && survivor.target==null && !survivor.attackBusy &&
                    survivor.attackTarget==null && Mathf.Approximately(survivor.factoryEnemy.maxHealth,first.factoryEnemy.maxHealth*20) &&
                    Mathf.Approximately(survivor.health,survivor.factoryEnemy.maxHealth*.35f) && fallen.down && fallen.health==0 &&
                    !FactoryEnemyScalingContent.NeedsApply(saved,batch),"снайперы в сохранении");
                Debug.Log("RangerGuardChecks Surface PASS, два союзных снайпера, здоровье ×20, после загрузки 35% и нокдаун.");
            }
            finally {FactoryContentSources.Discard(world,"pis");}
        }

        internal static void Verify(WorldState world,FactoryLevelRoot root)
        {
            var guards=world.actors.Where(x=>x.level==Level && NpcPost.Guard(x)).ToArray();
            var room=root.Prepared.Physics;
            Check(guards.Length==6 && guards.Count(SapientPonies.Is)==5,"состав "+string.Join(",",guards.Select(x=>x.actorType)));
            foreach(string code in new[]{"O4CeiswdkFjqYLZi","ij9xtbJmYTurWuhe","gqzIPbGjaFZlCmQ2","CHnaONIWRGW7RoWu","HcGGVZsXq9vNDanI","cyW5clVrRdsBMPKN"})
            {
                var marker=root.Objects.Single(p=>p.Source.Code==code);
                var guard=guards.Single(x=>x.id==marker.Id);
                var type=ActorTypes.Get(guard.actorType);
                bool turret=code=="cyW5clVrRdsBMPKN";
                Check(type.combatAi && guard.Position==marker.Position && guard.health>0 &&
                    NpcCreatureBehaviours.Fixed(type.behavior)==turret && guard.turretControl==TurretControl.Normal,
                    $"положение или тип {guard.id} {guard.actorType} в {guard.Position} вместо {marker.Position}");
                if(!turret)Check(RaiderBrain.CanStroll(type.raider,room,guard)==(code!="O4CeiswdkFjqYLZi"),"патруль "+code);
                Response(guard.Copy(),type,turret);
            }
        }

        static RoomLayout Arena()
        {
            var room=new RoomLayout {id=Level,left=-20,right=20,bottom=-1,top=20,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-20,y=-1,width=40,height=1}}};
            RoomSurfaces.Prepare(room);
            return room;
        }

        static void Response(ActorState guard,ActorTypeDefinition type,bool turret)
        {
            var policy=new NpcPerception(type.perception);
            guard.Position=Vector2.zero;guard.facing=1;guard.weaponAngle=0;
            var intruder=new ActorState {id="intruder",level=Level,x=4,health=100,actorType="raider",anatomy="raider",facing=-1};
            var player=new ActorState {id="guest",level=Level,player=true,connected=true,x=2,health=100,actorType="pony",anatomy="pony"};
            var friend=guard.Copy();friend.id="ally";friend.x=1;
            var actors=new[]{guard,intruder,player,friend};
            bool Sees(Vector2 a,Vector2 b)=>true;
            policy.Step(guard,guard.perception,actors,Sees,10);
            Check(guard.target==null && !policy.Alarm(guard,guard.perception,player,Sees) &&
                !policy.Alarm(guard,guard.perception,friend,Sees) && !NpcAttackRules.TryBegin(guard,player),"атакует первым "+guard.id);
            Check(policy.Alarm(guard,guard.perception,intruder,Sees),"игнорирует нападение "+guard.id);
            policy.Step(guard,guard.perception,actors,Sees,.1f);
            Check(guard.target==intruder.id && NpcAttackRules.ActiveTarget(intruder),"цель без подключения "+guard.id);
            var room=Arena();
            var shot=new AttackEvent {level=Level,weapon="pistol",attacker=guard.id,sourcePlayer=true,originX=0,originY=.55f,endX=6,endY=.55f};
            Check(!NpcLineOfFire.SafeVolley(actors,new[]{shot},room,true),"союзник на линии огня "+guard.id);
            Check(!NpcLineOfFire.SafeVolley(new[]{guard,player,intruder},new[]{shot},room,true),"игрок на линии огня "+guard.id);
            Check(NpcLineOfFire.SafeVolley(new[]{guard,intruder},new[]{shot},room,true),"свободная линия огня "+guard.id);
            var random=new System.Random(104);
            var brain=new NpcRaiderController(MovementSettings.Load(),random);
            var duel=new[]{guard,intruder};
            if(turret)NpcTurret.Alarm(guard,type,intruder.Position);
            for(int i=0;i<600;i++)
            {
                bool fire=turret?NpcTurret.Step(guard,type,intruder,true,intruder.Position,room,1f/60,random):
                    brain.Step(guard,type,intruder,true,room,1f/60,actors:duel).weapon;
                if(!fire || !NpcAttackRules.TryBegin(guard,intruder))continue;
                guard.attackRemaining=0;
                var result=NpcAttackRules.Complete(guard,intruder,room);
                if(result!=null && result.attacker==guard.id && result.weapon==guard.weapon)return;
                guard.attackCooldown=0;
            }
            throw new InvalidOperationException($"Нет ответной атаки {guard.id} {guard.actorType} {guard.weapon} {brain.Intent(guard.id)}.");
        }
    }
}
