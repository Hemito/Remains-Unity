using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool DronePairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".drone-pair");
        string droneBoss;
        string[] droneFields;

        static void CheckDroneMotion(RoomLayout room,ActorState machine)
        {
            var marker=new TrainingPlacement {id="motion",type="dron1",facing=-1,x=machine.x,y=machine.y};
            var source=CreatureCatalog.Load().Require(marker.type).spawn.Create(marker,machine.level);
            var peer=source.Copy();
            var pilot=(source.creature??=new NpcCreatureState()).drone=new DroneCombat
                {tick=213,ammo=1,preparation=3,retreat=7,remainder=.625,distanceSquared=100};
            var writer=new Mirror.NetworkWriter();
            writer.Write(new Networking.PoseMessage {drone=DroneMotion.Capture(source)});
            var packet=new Mirror.NetworkReader(writer.ToArraySegment()).Read<Networking.PoseMessage>().drone;
            Require(packet!=null && packet.ValidFor(peer),"Не переданы часы дрона.");
            packet.Restore(peer);
            var late=source.Copy();
            late.creature.drone=new DroneCombat();
            peer.motionSequence=1;
            ActorMotionReplication.PreserveNewerMotion(peer,late);
            var resumed=late.creature.drone;
            Require(resumed!=peer.creature.drone && resumed.tick==213 && resumed.distanceSquared==100,
                "Запоздалый снимок сбросил таймеры дрона.");
            late.generation++;
            late.owner="next";
            var target=new ActorState {level=source.level,connected=true,health=100,Position=source.Position+Vector2.left*10};
            var profile=ActorTypes.Get(marker.type).motion;
            int shots=0;
            for(int i=0;i<130;i++)
            {
                source.Position=late.Position=machine.Position;
                bool fire=pilot.Step(source,profile,room,target,1f/30);
                if(fire)shots++;
                Require(fire==resumed.Step(late,profile,room,target,1f/30) && source.Position==late.Position &&
                    source.Velocity==late.Velocity && pilot.tick==resumed.tick && pilot.ammo==resumed.ammo &&
                    pilot.preparation==resumed.preparation && pilot.retreat==resumed.retreat &&
                    pilot.delay==resumed.delay && pilot.remainder==resumed.remainder,
                    $"Разошёлся полёт или огонь дрона на шаге {i}.");
            }
            ActorPose.CopyMotion(peer,late);
            Require(shots>1 && late.creature.drone.tick==343,"Старое поколение заменило такты или нет перезарядки.");
            peer.owner=late.owner;peer.generation=late.generation;late.lifecycleSequence++;
            ActorPose.CopyMotion(peer,late);
            Require(late.creature.drone.tick==343,"Старая жизнь заменила такты дрона.");
            packet.ammo=int.MaxValue;
            Require(!packet.ValidFor(peer),"Принят неверный магазин дрона.");
            peer.actorType="dron3";
            var dodge=new DroneMotion {tick=80,evadeTicks=45};
            Require(dodge.ValidFor(peer),"Не принято уклонение дрона.");
            dodge.Restore(peer);
            Require(peer.creature.drone.evadeTicks==45,"Потеряно уклонение дрона.");
            var wing=new DroneCombat.AirWing(room.BoundsAt(machine.Position),DroneCombat.Laser);
            peer.actorType=DroneCombat.Escort;
            peer.creature.drone.airWing=wing;
            var escort=new DroneMotion {tick=97,delay=1};
            Require(escort.ValidFor(peer),"Отклонена пауза дрона сопровождения.");
            escort.Restore(peer);
            Require(peer.creature.drone.airWing==wing && peer.creature.drone.delay==1,
                "Потеряны границы арены, оружие или пауза дрона сопровождения.");
            Debug.Log($"DroneMotion PASS ticks=130 shots={shots}");
        }

        IEnumerator DroneTogether(bool host)
        {
            var session=runtime.Session;
            var rifle=OriginalWeaponIds.Runtime("autor",0);
            evidence.stage="drone-entry";
            yield return EquipPairRifle(rifle);
            yield return PairMeeting(host,"dialRanger3","steel2");
            if(host)ApproachPairMarker("rangerStory2");
            yield return Until(()=>session.World.campaign.Done("storyRanger",2));
            var military=FactoryContentSources.Require(session.World,"mbase").GetComponent<FactoryLevelRoot>();
            droneFields=DroneEncounter.Fields(military,out var point).Select(p=>p.Id).ToArray();
            droneBoss=point.Id;
            var machine=session.World.Find(droneBoss);
            Require(droneFields.Length==3 && droneFields.All(id=>session.World.FindDoor(id).Blocks) &&
                machine is {actorType:DroneCombat.Boss,down:false,health:>0} && machine.factoryEnemy.baseHealth==5000,
                "Неверная начальная защита базы или состояние Мега-Дрона.");
            CheckDroneMotion(military.Prepared.Physics,machine);
            int advances=0;
            var clocks=new System.Collections.Generic.Dictionary<(string,int,int),int>();
            void TrackPose(ActorState actor)
            {
                if(actor.level!=machine.level || actor.down || actor.actorType is not ("dron1" or "dron2") ||
                    actor.creature?.drone is not {} pilot)return;
                var key=(actor.id,actor.generation,actor.lifecycleSequence);
                if(clocks.TryGetValue(key,out var last) && pilot.tick>last)advances++;
                clocks[key]=pilot.tick;
            }
            // The server launches these rockets directly, bypassing player AttackReceived.
            var rockets=new System.Collections.Generic.HashSet<string>();
            void Track(ProjectileFlight flight)
            {
                var launch=flight.state.launch;
                if(launch.attacker==droneBoss && launch.weapon==DroneCombat.Rocket)rockets.Add(launch.id);
            }
            int flashes=0;
            string prefix="explosion:breakup:"+session.World.worldId+":"+droneBoss+":";
            void Observe(Remains.Presentation.ExplosionVisual effect)
            {
                if(effect.TryGetFlash(out var light) && light.Id.StartsWith(prefix,System.StringComparison.Ordinal) &&
                    light.Id.EndsWith(":0",System.StringComparison.Ordinal))flashes++;
            }
            session.PoseReceived+=TrackPose;
            runtime.Combat.Projectiles.Created+=Track;
            runtime.Explosions.Created+=Observe;
            try
            {
                yield return FightRiflePair(military,rifle,host,droneBoss);
                yield return WatchDroneBreakup(host);
                yield return Until(()=>flashes>0);
                Require(flashes==1 && ActorPresence.Hidden(session.World.Find(droneBoss)),"Повтор вспышки или видимый Мега-Дрон.");
                if(!host)
                {
                    Require(advances>0,"Нет обновлений полёта малых дронов от хоста.");
                    Debug.Log($"DronePoses PASS advances={advances}");
                }
                Require(rockets.Count>0,"Не получены ракеты Мега-Дрона.");
                Debug.Log($"DroneFields PASS {droneBoss} fields={string.Join("|",droneFields)} flashes={flashes} rockets={rockets.Count}");
            }
            finally
            {
                session.PoseReceived-=TrackPose;
                runtime.Combat.Projectiles.Created-=Track;
                runtime.Explosions.Created-=Observe;
            }

            var gate=session.Travel.Points("mbase").Single(p=>p.destination==CampaignProgress.CommandPost);
            yield return CrossPairGate(gate);
            evidence.stage="drone-recognition";
            var cold=session.World.Find(CampaignProgress.ColdSight);
            Require(cold.actorType=="ranger3-lmg" && cold.weapon==OriginalWeaponIds.Runtime("lmg",1) && RaiderAlarm.Unhurt(cold),
                "Колдсайт отсутствует, ранен или без улучшенного пулемёта.");
            var saved=runtime.CommandSource;
            try
            {
                if(host)PlacePairPlayer(cold.Position+Vector2.right*1.6f);
                runtime.CommandSource=()=>default;
                yield return Until(()=>CampaignMeeting.Find(session.World.campaign,CampaignProgress.CommandPost)!=null ||
                    runtime.Hud.Dialogue.Current=="dialRanger4");
                if(host)
                {
                    cold=session.ServerWorld.Find(CampaignProgress.ColdSight);
                    Require(RaiderAlarm.Recognized(cold) && session.ServerWorld.Find(cold.target) is {player:true,level:CampaignProgress.CommandPost},
                        "Колдсайт не распознал игрока перед разговором.");
                    Debug.Log("DroneRecognition PASS "+cold.target);
                }
            }
            finally{runtime.CommandSource=saved;}
            yield return PairMeeting(host,"dialRanger4");
            var post=FactoryContentSources.Require(session.World,CampaignProgress.CommandPost).GetComponent<FactoryLevelRoot>();
            yield return FightRiflePair(post,rifle,host,CampaignProgress.ColdSight);
            deadline=Time.unscaledTime+120;
            yield return Until(()=>session.World.campaign.Done("storyRanger",3));
            yield return CrossPairGate(session.Travel.Find(gate.arrivalPoint,CampaignProgress.CommandPost));
            VerifyDrone(session.World);
            Debug.Log("DroneExit PASS "+session.LocalActor.id);
        }

        IEnumerator WatchDroneBreakup(bool host)
        {
            var session=runtime.Session;
            var saved=runtime.CommandSource;
            evidence.stage="drone-breakup";
            deadline=Time.unscaledTime+100;
            void Heal(DamageResult damage)
            {
                if(damage.actor==session.LocalActor.id)RestoreTestShooter(session.LocalActor);
            }
            runtime.Combat.DamageApplied+=Heal;
            try
            {
                // Keep the normal ownership and combat clocks ticking until all three barriers open.
                runtime.CommandSource=()=>new PlayerCommand{jump=!session.LocalActor.flightActive};
                double first=0,last=0;
                bool Complete()
                {
                    var boss=session.World.Find(droneBoss);
                    if(MachineDestruction.Pending(boss))
                    {
                        last=boss.creature.breakup;
                        if(first==0)first=last;
                        Require(droneFields.All(id=>session.World.FindDoor(id).Blocks),
                            $"Раннее открытие полей у {session.LocalActor.id}, осталось {last} тактов.");
                        return false;
                    }
                    return boss.down && droneFields.All(id=>session.World.FindDoor(id).open);
                }
                yield return Until(Complete);
                Require(first>80 && first<=MachineDestruction.Duration && last>0 && last<30,
                    $"Не прослежен отсчёт разрушения Мега-Дрона, начало {first}, конец {last}.");
                Debug.Log($"DroneBreakup PASS first={first} last={last}");
                if(host)
                {
                    var battle=session.ServerWorld.campaign.droneBattle;
                    Require(battle is {serial:>0,shots:>0,throws:>0},"Нет дронов, ракет или гранат в бою на базе.");
                    Debug.Log($"DroneFire PASS shots={battle.shots} throws={battle.throws} serial={battle.serial}");
                }
            }
            finally
            {
                runtime.Combat.DamageApplied-=Heal;
                runtime.CommandSource=saved;
            }
        }

        void VerifyDrone(WorldState world)
        {
            var story=world.campaign;
            var drone=world.Find(droneBoss);
            Require(TrialProgress.IsDefeatedEnemy(drone) && ActorPresence.Hidden(drone) &&
                droneFields.All(id=>world.FindDoor(id) is {open:true,Blocks:false}) &&
                TrialProgress.IsDefeatedEnemy(world.Find(CampaignProgress.ColdSight)) && story.Done("storyRanger",3),
                "Потерян исход боя на базе или цель рейнджеров.");
            foreach(var line in new[]{"dialRanger2","dialRanger3","dialRanger4"})
                Require(story.conversations.Count(s=>s==line)==1,"Потеря или повтор разговора "+line);
        }
    }
}
