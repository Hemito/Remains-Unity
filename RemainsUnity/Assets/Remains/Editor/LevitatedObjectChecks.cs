using System;
using System.Collections.Generic;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class LevitatedObjectChecks
    {
        sealed class NoticeRandom : System.Random
        {
            public override double NextDouble()=>.05;
            public override int Next(int min,int max)=>max-1;
        }
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Телекинез и наблюдатель. "+detail);
        }

        static ActorState Shooter()
        {
            var actor=new ActorState {id="r",actorType="raider5-p9mm",anatomy="raider5-p9mm",level="l",health=50,facing=1};
            NpcWeaponTestItems.Equip(actor);
            actor.perception.speech=new NpcSpeechState {cue=(byte)SpeechCue.Idle,at=6,delay=109};
            return actor;
        }

        public static void Run()
        {
            RangerGuardChecks.Run();
            var room=new RoomLayout {id="l",left=-20,right=20,bottom=-1,top=20,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-20,y=-1,width=40,height=1}}};
            RoomSurfaces.Prepare(room);
            var wall=new RoomLayout {id="l",platforms=new[]{new RoomSurface {x=2,y=0,width=1,height=5}}};
            var holder=new ActorState {id="player",player=true,connected=true,health=100,owner="b",level="l",x=-12};
            var objects=new LevitatedObjects();
            var actor=Shooter();
            var hull=Anatomy.Movement(actor);
            var center=actor.Position+Vector2.up*(hull.height*.5f);
            var random=new NoticeRandom();
            var mind=new RaiderMind();
            var pony=new PonyMind();
            bool Saw(RoomLayout layout)=>objects.Observe(actor,layout,hull,mind,pony,12,RaiderAttacker.Ranged,10,random);
            objects.Add(holder,center-Vector2.right*4);
            Check(!Saw(room),"Предмет за спиной.");
            objects.Clear();objects.Add(holder,center+Vector2.right*12);
            Check(!Saw(room),"Строгая граница обзора.");
            objects.Clear();objects.Add(holder,center+Vector2.right*4);
            Check(!Saw(wall),"Предмет за стеной.");
            holder.level="other";Check(!Saw(room),"Чужой уровень.");holder.level="l";
            actor.target=holder.id;Check(!Saw(room),"Игрок уже обнаружен.");actor.target=null;
            Check(Saw(room) && actor.perception.levitation.Active(10) && !actor.perception.levitation.Active(10.4) &&
                actor.perception.levitation.mine==null && actor.target==null && !actor.perception.hasKnownPosition &&
                mind.point.x==4,"Подозрение выдаёт позицию игрока или указывает не на предмет.");

            var mine=new MineState {id="mine",definition="hmine",side=MineRules.LevelSide,level="l",holder=holder.id,x=3,y=center.y};
            objects.Clear();objects.Add(holder,LevitatedObjects.Center(mine),mine);
            actor=Shooter();
            Check(Saw(room) && actor.perception.escape.direction==-1 && objects.Target(actor,10,out _)==null,"Отход от близкой мины.");
            actor=Shooter();mine.x=8;objects.Clear();objects.Add(holder,LevitatedObjects.Center(mine),mine);
            Check(Saw(room) && objects.Target(actor,10,out _)==mine && objects.Target(actor,13,out _)==null,"Ровно 400 px и истечение срока.");
            CheckPose(room,holder,mine);
            CheckController(room,holder,mine);
            foreach(int rate in new[]{30,60,144})
            {
                actor=Shooter();mine.holder=holder.id;mine.x=9;mine.y=.8f;
                objects.Clear();objects.Add(holder,LevitatedObjects.Center(mine),mine);
                var controller=new NpcRaiderController(MovementSettings.Load(),random) {HeldObjects=objects};
                var type=ActorTypes.Get(actor.actorType);
                RaiderActions action=default;
                for(int i=0;i<rate/2 && !action.weapon;i++)
                    action=controller.Step(actor,type,null,false,room,1f/rate,levelSeconds:10+i/(double)rate);
                var memory=actor.perception;
                Check(action.weapon && action.mine==mine && actor.target==null && !memory.hasKnownPosition &&
                    memory.speech.cue==(byte)SpeechCue.LevitatedObject,
                    $"{rate} Гц, решение {controller.Intent(actor.id)}, цель {action.mine?.id}, оружие {action.weapon}, реплика {memory.speech.cue}, обзор {type.perception.sightDistance}");
                var writer=new Mirror.NetworkWriter();
                writer.Write(new PoseMessage {perception=memory});
                var received=new Mirror.NetworkReader(writer.ToArraySegment()).Read<PoseMessage>().perception;
                var next=StateJson.Copy(actor);
                Check(next.perception.levitation.holder==holder.id && received.levitation.mine==mine.id &&
                    received.levitation.until==memory.levitation.until,"Сохранение и передача цели.");
                next.perception=received;next.generation++;
                var owner=new NpcRaiderController(MovementSettings.Load(),random) {HeldObjects=objects};
                var resumed=owner.Step(next,type,null,false,room,1f/30,levelSeconds:10.5);
                Check(resumed.mine==mine && next.perception.levitation.until==memory.levitation.until,
                    "Повторный выбор цели при смене владельца продлил срок реакции.");
                Check(objects.Target(next,10.5,out _)==mine && NpcAttackRules.TryBeginMine(next,mine),"Начало прицеливания после передачи.");
                mine.y=2.8f;
                var weapon=WeaponInventory.Selected(next).weaponState;
                int rounds=weapon.rounds;
                AttackEvent Fire(RoomLayout layout)
                {
                    next.attackRemaining=0;
                    return NpcAttackRules.Complete(next,null,layout,new GuardWeaponTiming(),shot=>true,mine);
                }
                var attack=Fire(room);
                Check(attack!=null && weapon.rounds==rounds-1 &&
                    SurfaceContact.Entry(MineRules.HitBounds(mine,MineRules.Profile(mine)),attack.Origin,attack.End).HasValue,
                    $"Выстрел по сместившейся мине, патроны {rounds} → {weapon.rounds}, луч {attack?.Origin} → {attack?.End}");
                next.attackCooldown=0;
                Check(NpcAttackRules.TryBeginMine(next,mine) && Fire(wall)==null && weapon.rounds==rounds-1,"Стена при подготовке.");
                next.attackCooldown=0;
                Check(NpcAttackRules.TryBeginMine(next,mine),"Повторное прицеливание.");
                mine.holder=null;
                Check(objects.Target(next,10.6,out _)==null && Fire(room)==null && weapon.rounds==rounds-1,"Выстрел после отпускания.");
            }
            Debug.Log("TeleSight PASS 30/60/144 visibility, boundary, speech, moving mine, ammo, release, save, pose");
        }

        static void CheckController(RoomLayout room,ActorState player,MineState mine)
        {
            var root=new GameObject("Реакция контроллера на мину у гостя");
            try
            {
                var session=root.AddComponent<CoopSession>();
                session.ConfigureRules(WeaponCatalog.Rules);
                var world=new WorldState {worldId="mine-controller"};
                var shooter=Shooter();shooter.owner="a";
                world.actors.Add(player);world.actors.Add(shooter);world.mines.Add(mine);
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                typeof(CoopSession).GetProperty("LocalOwner").SetValue(session,shooter.owner);
                using var geometry=new SimulationGeometry(_=>room);
                geometry.Reconcile(world);
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var clock=session.LevelTime;
                var replica=(LevelTimeReplica)typeof(SessionLevelTime).GetField("replica",flags).GetValue(clock);
                replica.Receive(world.worldId,1,0,new[]{new LevelTimeStamp {level=room.id,running=true,elapsedSeconds=10}});
                var playback=new LevelTimePlayback();
                playback.Advance(10,true,0);
                ((Dictionary<string,LevelTimePlayback>)typeof(SessionLevelTime).GetField("localClocks",flags).GetValue(clock)).Add(room.id,playback);
                var controller=new NpcController(session,geometry) {LevelBrightness=(_,_)=>1};
                var raiders=(NpcRaiderController)typeof(NpcController).GetField("raiders",flags).GetValue(controller);
                typeof(NpcRaiderController).GetField("random",flags).SetValue(raiders,new NoticeRandom());
                int rounds=WeaponInventory.Selected(shooter).weaponState.rounds;
                controller.Step(1f/30);
                Check(NpcAttackRules.AimingAtMine(shooter) && shooter.target==null && shooter.perception.levitation.mine==mine.id,
                    $"Контроллер не начал выстрел. Цель {shooter.target}, действие {shooter.attackTarget}, мина {shooter.perception.levitation.mine}.");
                mine.holder=null;
                for(int i=1;i<=30 && shooter.attackBusy;i++)
                {
                    playback.Advance(10+i/30d,true,1d/30);
                    controller.Step(1f/30);
                }
                Check(!shooter.attackBusy && WeaponInventory.Selected(shooter).weaponState.rounds==rounds &&
                    shooter.target==null && shooter.perception.levitation.mine==null,"Отпущенная мина или невидимый игрок оказались целью.");
                Debug.Log("TeleController PASS");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        static void CheckPose(RoomLayout room,ActorState player,MineState mine)
        {
            var root=new GameObject("Проверка позы мины у гостя");
            try
            {
                var session=root.AddComponent<CoopSession>();
                var world=new WorldState {worldId="mine-test"};
                world.actors.Add(player);world.mines.Add(mine);
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                var senses=new NpcSenses(session,new SimulationGeometry(_=>null));
                var message=new MinePoseMessage {mine=mine.id,holder=player.id,level=room.id,x=10,y=1,sequence=2};
                session.Mines.ApplyClientPose(message);
                message.x=2;message.sequence=1;session.Mines.ApplyClientPose(message);
                message.holder="other";message.sequence=3;session.Mines.ApplyClientPose(message);
                senses.UpdatePlayerReveal(new[]{player});
                var shooter=Shooter();
                Check(mine.x==10 && senses.Levitated.Observe(shooter,room,Anatomy.Movement(shooter),new RaiderMind(),
                    new PonyMind(),12,RaiderAttacker.Ranged,10,new NoticeRandom()) &&
                    senses.Levitated.Target(shooter,10,out var point)==mine && point==LevitatedObjects.Center(mine),
                    $"Положение у гостя после старого пакета или смены держащего, x={mine.x}.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
