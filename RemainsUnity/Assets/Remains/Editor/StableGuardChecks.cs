using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class StableGuardChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Охрана Стойла Пи. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            foreach(var (level,visitor) in new[]{("pi",1),("pi_atk",1),("pi",31),("pi_atk",31),("pis",31),("thunder",31)})
            {
                var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                var region=FactoryPreparation.CreateRegion(world,level,visitor);
                if(level is "pi" or "pi_atk")Check(region.residentDifficulty==Math.Max(1,visitor-1),"ступень при входе "+level);
                LevelTimeMigration.Prepare(world,new[]{level});
                FactoryContentSources.Prepare(world,level);
                try
                {
                    var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
                    RoomContentInstaller.Apply(world,batch);
                    Verify(world,level);
                    if(level is "pi" or "pi_atk")
                    {
                        var guard=world.actors.First(a=>a.level==level && NpcPost.Guard(a));
                        guard.health*=.5f;
                        var other=StateJson.Copy(world);
                        WorldFactories.Find(other,level).residentDifficulty=visitor==1?30:1;
                        bool rejected=false;
                        try {FactoryEnemyScalingContent.NeedsApply(other,batch);}
                        catch(InvalidOperationException ex) when(ex.Message.Contains(guard.id) || ex.Message.Contains("Стойло Пи")) {rejected=true;}
                        Check(rejected,"принята подмена сложности "+level);
                    }
                    var saved=StateJson.Copy(world);
                    FactoryContentSources.Discard(world,level);
                    FactoryContentSources.Prepare(saved,level);
                    batch=RoomContentBatch.Read(FactoryContentSources.Require(saved,level),level);
                    RoomContentInstaller.Apply(saved,batch);
                    Verify(saved,level);
                    Check(saved.actors.Count==world.actors.Count,"лишнее создание после загрузки "+level);
                    if(level is "pi" or "pi_atk")
                    {
                        foreach(var actor in saved.actors.Where(a=>a.level==level && !a.player))
                        {
                            var previous=world.Find(actor.id);
                            Check(previous.health==actor.health && FactoryEnemyScaling.Same(previous.factoryEnemy,actor.factoryEnemy),
                                "после загрузки изменился "+actor.id);
                        }
                    }
                    if(level=="pi")StableResidentChecks.Run(saved);
                    if(level=="pi_atk")
                    {
                        StableResidentChecks.CheckShelter(world);
                        var room=FactoryContentSources.Require(world,level);
                        var placement=room.GetComponentsInChildren<RoomActorPlacement>(true).First(p=>
                            NpcCreatureBehaviours.Fixed(ActorTypes.Get(p.Read(room).type).behavior));
                        foreach(string other in new[]{"pis","thunder","pi:back:0,1","pi_atk:back:5,0"})
                        {
                            var copy=placement.ReadNpc(room,other);
                            Check(NpcPost.Guard(copy)==other.Contains(":back:") &&
                                copy.turretControl==(other.StartsWith("pi_atk:",StringComparison.Ordinal)
                                    ?TurretControl.Allied:TurretControl.Normal),"одна турель в разных зонах "+other);
                        }
                    }
                }
                finally {FactoryContentSources.Discard(world,level);}
            }
            FactoryEnemyScalingChecks.Run();
            Debug.Log("StableGuardChecks PASS");
        }

        internal static void Verify(WorldState world,string level)
        {
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var actors=world.actors.Where(a=>!a.player && a.level==level).ToArray();
            var guns=actors.Where(a=>NpcCreatureBehaviours.Fixed(ActorTypes.Get(a.actorType).behavior)).ToArray();
            if(level is "pis" or "thunder")
            {
                Check(guns.All(a=>a.turretControl==TurretControl.Normal && !NpcPost.Guard(a)),level+" получил оборону Стойла");
                Debug.Log($"StableGuardChecks {level} ordinary={guns.Length}");
                return;
            }
            bool attack=level=="pi_atk";
            var fixedIds=root.Objects.Where(p=>p.Source.Type is "remains:obj:turret" or "remains:obj:armturret"
                or "remains:obj:landturret" or "remains:obj:hturret" or "remains:obj:wturret").Select(p=>p.Id).ToArray();
            var plan=FactoryRandomEncounters.Plan(root,saved:WorldFactories.Find(world,level));
            int rank=WorldFactories.Find(world,level).residentDifficulty.Value;
            Check(plan.All(p=>p.Danger==rank && !p.Hidden && p.Kind is not (RandomEncounterRules.Crawling or RandomEncounterRules.Trap)) &&
                !world.mines.Any(m=>m.level==level),level+" лишние мины или случайные противники");
            foreach(var actor in actors)
            {
                var scale=actor.factoryEnemy;
                Check(scale!=null && scale.enemyLevel>=Math.Floor(.7*rank+.5) && scale.enemyLevel<=Math.Floor(1.1*rank+.5),
                    $"ступень {rank}, {actor.id}, уровень {scale?.enemyLevel}");
                bool turret=NpcCreatureBehaviours.Fixed(ActorTypes.Get(actor.actorType).behavior);
                float factor=1+scale.enemyLevel*(turret?.2f:.11f);
                Check(Mathf.Approximately(scale.maxHealth,scale.baseHealth*factor),"здоровье "+actor.id);
                if(turret)Check(Mathf.Approximately(FactoryEnemyScaling.AttackFactor(new AttackEvent {factoryEnemy=scale}),
                    1+scale.enemyLevel*.12f),"урон "+actor.id);
            }
            var random=plan.Where(e=>e.Unit is "turret" or "landturret").Select(e=>e.Point.Id).ToArray();
            var expected=fixedIds.Concat(random).ToHashSet();
            Check(expected.Count>0 && expected.Count==guns.Length && expected.SetEquals(guns.Select(a=>a.id)),
                level+" расстановка, ожидались "+string.Join(",",expected)+" получены "+string.Join(",",guns.Select(a=>a.id)));
            Check(guns.All(a=>NpcPost.Guard(a) && a.turretControl==(attack?TurretControl.Allied:TurretControl.Normal)),level+" режим");
            if(attack)
                Check(actors.Except(guns).Any() && actors.Except(guns).All(NpcPost.HostileNpc),"смена стороны нападающих");
            else
                Check(actors.All(NpcPost.Guard) && plan.All(e=>e.Point.Source.Type=="remains:obj:enc1" &&
                    e.Unit=="turret" && !e.Hidden),"враждебная расстановка дома");
            var gun=guns[0].Copy();
            gun.facing=1;gun.Position=Vector2.zero;
            var player=new ActorState {id="visitor",player=true,connected=true,level=level,x=.5f,health=100};
            var enemy=new ActorState {id="intruder",level=level,x=1,health=100,actorType="raider",anatomy="raider"};
            var policy=new NpcPerception(ActorTypes.Get(gun.actorType).perception);
            policy.Step(gun,gun.perception,new[]{player,enemy},(_,_)=>true,2);
            Check(gun.target==(attack?enemy.id:null) && !NpcAttackRules.TryBegin(gun,player),level+" цель "+gun.target);
            gun.health=0;gun.down=true;
            if(attack)Check(!TrialProgress.IsDefeatedEnemy(gun),"опыт за перепрограммированную турель");
            Debug.Log($"StableGuardChecks {level} rank={rank} placed={fixedIds.Length} random={random.Length} actors={actors.Length} levels={actors.Min(a=>a.factoryEnemy.enemyLevel)}..{actors.Max(a=>a.factoryEnemy.enemyLevel)}");
        }
    }
}
