using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZombiePullChecks
    {
        // Enter at the same event as an accepted NPC hit from Mirror. No sockets or gameplay input.
        static void CheckHitResponse(ActorState caster,ActorState shooter,RoomLayout room)
        {
            var root=new GameObject("ZombiePullHitCheck");
            root.SetActive(false);
            try
            {
                var world=new WorldState {worldId="pull-hit"};
                var player=new ActorState {id="visitor",actorType="pony",player=true,connected=true,health=100,
                    level=room.id,owner=caster.owner,x=caster.x+1};
                world.actors.Add(player);world.actors.Add(caster);world.actors.Add(shooter);
                var session=root.AddComponent<CoopSession>();
                session.ConfigureRules(WeaponCatalog.Rules);
                var type=typeof(CoopSession);
                type.GetProperty(nameof(session.World)).SetValue(session,world);
                type.GetProperty(nameof(session.LocalActorId)).SetValue(session,player.id);
                type.GetProperty(nameof(session.LocalOwner)).SetValue(session,caster.owner);
                using var geometry=new SimulationGeometry(_=>room);
                geometry.Reconcile(world);
                var combat=new CombatController(session,geometry);
                var npcs=new NpcController(session,geometry,combat) {LevelBrightness=(_,_)=>1};
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                ((Action)type.GetField(nameof(session.ClientReady),flags).GetValue(session))();
                var receive=(Action<NpcHitMessage>)type.GetField(nameof(session.NpcHitReceived),flags).GetValue(session);
                var attack=new AttackEvent {id="raider-shot",attacker=shooter.id,weapon="pistol",level=room.id,
                    originX=shooter.x,originY=.7f,endX=caster.x,endY=.7f};
                var msg=new NpcHitMessage {target=caster.id,generation=caster.generation,attackJson=StateJson.ToJson(attack)};
                float hp=caster.health;
                receive(msg);
                if(caster.health>=hp || caster.down || caster.target!=shooter.id)
                    throw new InvalidOperationException($"Нет ответа на попадание {caster.id}: {hp} → {caster.health}, цель {caster.target}.");
                float after=caster.health;
                receive(msg);
                npcs.Step(.11f);
                if(caster.health!=after || caster.target!=shooter.id)
                    throw new InvalidOperationException($"Повтор урона или смена цели {caster.id}: {after} → {caster.health}, цель {caster.target}.");
                shooter.x=6;
                npcs.Step(.11f);
                if(caster.target==shooter.id)
                    throw new InvalidOperationException($"Преследование сквозь стену {caster.id}.");
                Debug.Log($"ZombiePullHit PASS {caster.actorType}, {hp} → {after}, повтор, приоритет и потеря видимости.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        static void NpcVictim(CreatureCatalog catalog,ActorState caster,RoomLayout room,string kind)
        {
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException($"Захват NPC {caster.actorType} → {kind}, {detail}.");
            }
            ActorState Body(string name)=>catalog.Require(name).spawn.Create(new TrainingPlacement
                {id="attacker:"+name,type=name,facing=-1,x=-4,y=0},room.id);
            var victim=Body(kind);
            victim.owner="guest";
            var world=new WorldState {worldId="pull-npc"};
            world.actors.Add(caster);
            world.actors.Add(victim);
            var type=ActorTypes.Get(caster.actorType);
            var policy=new NpcPerception(type.perception);
            policy.Step(caster,caster.perception,new[]{victim},(_,_)=>true,2);
            Check(caster.target==null,"прохожий принят за нападающего");
            bool Track(ActorState attacker)=>policy.TrackPullAttacker(caster,attacker,room,_=>1);
            Check(!Track(Body("zombie1")) && !Track(Body("zombie7")),"союзник");
            var inactive=Body(kind);
            inactive.creature=new NpcCreatureState {dormantUntil="event"};
            Check(!Track(inactive),"спящий NPC");
            caster.x=2;
            victim.x=5;
            Check(!Track(victim),"цель за стеной");
            caster.x=-8;
            victim.x=1;
            if(kind=="raider1-mach")CheckHitResponse(StateJson.Copy(caster),StateJson.Copy(victim),StateJson.Copy(room));
            Check(!victim.player && !victim.connected && Track(victim) && caster.target==victim.id &&
                caster.perception.KnownPosition==victim.Position,"приоритет обидчика");
            if(type.raider.zombieSuper==7)
            {
                // In firing range each attack attempt can lower anger before the threshold.
                var close=new RaiderMind {state=RaiderState.Pursue,timer=500,alert=20,point=new Vector2(-4,0)};
                var near=new RaiderSenses(true,close.point,true,close.point);
                var rolls=new System.Random(104);
                int shots=0;
                for(int i=0;i<132;i++)
                    if(ZombieBrain.Tick(close,type.raider,caster,room,near,false,rolls,victim.id).spit==ZombieBrain.Necro)shots++;
                Check(shots>0 && close.anger<=120 && close.state==RaiderState.Pursue,"стрельба с 4 м");
            }
            var random=new System.Random(104);
            var mind=new RaiderMind {state=RaiderState.Pursue,timer=500,alert=20,point=victim.Position};
            for(int i=0;i<132;i++)
            {
                var senses=new RaiderSenses(true,victim.Position,true,victim.Position);
                ZombieBrain.Tick(mind,type.raider,caster,room,senses,false,random,caster.target);
                caster.creature??=new NpcCreatureState();
                caster.creature.mode=ZombiePull.Record(mind,caster);
            }
            Check(ZombiePull.Casting(caster) && caster.creature.pullVictim==victim.id,"запуск от выбранной цели");
            caster.target=null;
            Check(!ZombiePull.Acquire(world,caster,room),"подмена цели");
            var gun=Body("turret3-1");world.actors.Add(gun);
            caster.target=caster.creature.pullVictim=gun.id;
            Check(!ZombiePull.Acquire(world,caster,room),"захват неподвижной турели");
            caster.target=caster.creature.pullVictim=victim.id;
            victim.attackBusy=true;
            Check(ZombiePull.Acquire(world,caster,room) && !ActorHoldRules.Active(victim) &&
                !ZombiePull.Acquire(world,caster,room),"ожидание уже начатой атаки");
            victim.attackBusy=false;
            var owners=new[]{"host","guest"};
            Check(ActorHoldRules.Reconcile(world,owners) && ActorHoldRules.Active(victim),"окончание атаки");
            var epoch=victim.holdEpoch;
            for(int i=0;i<20;i++)
            {
                if(i==10)
                {
                    world=StateJson.Copy(world);
                    caster=world.Find(caster.id);victim=world.Find(victim.id);
                    victim.owner="host";victim.generation++;
                }
                Check(!ActorHoldRules.Reconcile(world,owners) && victim.holdEpoch==epoch,"передача жертвы");
                ActorHoldMotion.Step(victim,room,1f/60,null,caster);
            }
            Check(victim.x<0 && victim.vx<0,"перемещение NPC "+victim.Position);
            victim.down=true;
            Check(ActorHoldRules.Reconcile(world,owners) && victim.hold==null && victim.holdEpoch==epoch+1 &&
                !ActorHoldRules.Reconcile(world,owners),"гибель жертвы");
            Debug.Log($"ZombiePullNpc PASS {caster.actorType} → {kind}, приоритет, захват, передача, отпускание.");
        }

        public static void Run(CreatureCatalog catalog)
        {
            foreach(int power in new[]{2,7})
            {
                string id="zombie"+power;
                void Check(bool ok,string detail)
                {
                    if(!ok)throw new InvalidOperationException($"Телекинез {id}, {detail}.");
                }
                var room=new RoomLayout {id="pull",left=-40,right=40,bottom=-5,top=10,ladders=Array.Empty<RoomLadder>(),
                    platforms=new[]{new RoomSurface {x=-40,y=-1,width=80,height=1},new RoomSurface {x=4,y=0,width=.1f,height=4}}};
                RoomSurfaces.Prepare(room);
                var caster=catalog.Require(id).spawn.Create(new TrainingPlacement {id="foe",type=id,facing=1},room.id);
                caster.Position=new Vector2(-8,0);
                caster.owner="host";
                if(power==2)HeldFireChecks.Run(catalog,StateJson.Copy(caster),room);
                NpcVictim(catalog,StateJson.Copy(caster),room,"raider1-mach");
                NpcVictim(catalog,StateJson.Copy(caster),room,"protect-roboplasma");
                var player=new ActorState {id="visitor",actorType="pony",player=true,connected=true,level=room.id,
                    health=100,owner="guest",Position=Vector2.zero,climbing=true,jumpSupportRemaining=1};
                var world=new WorldState {worldId="pull"};
                world.actors.Add(caster);
                world.actors.Add(player);
                var settings=ActorTypes.Get(id).raider;
                Check(settings.zombieSuper==power && settings.angerFrames==120 && settings.prepareFrames==10 &&
                    settings.superFrames==50,"параметры");
                var aim=new Vector2(4.2f,4.2f);
                var mind=new RaiderMind {state=RaiderState.Pursue,timer=500,alert=20,point=aim};
                ZombiePull.Prepare(mind,power,caster,room,player.id,aim);
                Check(power==2?Mathf.Abs(mind.pullAnchor.x-4)>.5f && Mathf.Abs(mind.pullAnchor.y-2.8f)<.01f:
                    mind.pullAnchor==caster.Position,"просвет для высокой цели");
                var random=new System.Random(104);
                void Tick(string victim)
                {
                    var senses=new RaiderSenses(true,player.Position,true,player.Position);
                    ZombieBrain.Tick(mind,settings,caster,room,senses,false,random,victim);
                    caster.creature??=new NpcCreatureState();
                    caster.creature.mode=ZombiePull.Record(mind,caster);
                }
                for(int i=0;i<120;i++)Tick(player.id);
                Check(mind.state==RaiderState.Pursue,"ранняя подготовка");
                Tick(player.id);
                Check(mind.state==RaiderState.Prepare && !ZombiePull.Acquire(world,caster,room),"подготовка");
                for(int i=0;i<10;i++)Tick(player.id);
                Check(!ZombiePull.Casting(caster),"ранний захват");
                Tick(player.id);
                Check(ZombiePull.Acquire(world,caster,room) && ZombiePull.Holding(player) &&
                    !player.climbing && player.jumpSupportRemaining==0 && !ZombiePull.Acquire(world,caster,room),"начало захвата");
                var epoch=player.holdEpoch;
                var owners=new[]{"host","guest"};
                for(int i=0;i<20;i++)
                {
                    if(i==10)
                    {
                        world=StateJson.Copy(world);
                        player=world.Find(player.id);
                        caster=world.Find(caster.id);
                        caster.generation++;
                        caster.owner="guest";
                        mind=new RaiderMind();
                        ZombiePull.Resume(mind,caster.creature);
                        Check(mind.timer==40 && mind.state==RaiderState.Super && player.holdEpoch==epoch,"передача владельцу");
                    }
                    caster.x=-9;
                    Tick("other");
                    Check(mind.pullVictim==player.id && mind.pullAnchor.x==(i<19?-8:-9),"подмена цели или точки "+i);
                    Check(!ActorHoldRules.Reconcile(world,owners,1f/30),"досрочное отпускание");
                    ActorHoldMotion.Step(player,room,1f/30,null,caster);
                    if(i==0)Check(Mathf.Abs(player.vx+1.2f)<.001f,"ускорение");
                }
                Check(Mathf.Abs(player.vx+6*(1-Mathf.Pow(.8f,20)))<.001f && player.x< -3,"скорость "+player.vx);
                foreach(int hz in new[]{30,60,120})
                {
                    var blocked=StateJson.Copy(player);
                    blocked.Position=new Vector2(6,0);
                    for(int i=0;i<hz;i++)ActorHoldMotion.Step(blocked,room,1f/hz,null,caster);
                    Check(blocked.x>4 && blocked.x<5.5f && blocked.vx==0,"стена при "+hz+" Гц");
                }
                ZombieHoverChecks.Run(world,player.id,caster.id,room,owners);
                foreach(string reason in new[]{"death","disconnect","stun","level"})
                {
                    var copy=StateJson.Copy(world);
                    var other=copy.Find(player.id);
                    var source=copy.Find(caster.id);
                    if(reason=="death")source.down=true;
                    if(reason=="disconnect")other.connected=false;
                    if(reason=="stun")source.stunRemaining=1;
                    if(reason=="level")source.level="other";
                    Check(ActorHoldRules.Reconcile(copy,owners) && other.hold==null && other.holdEpoch==epoch+1,"прерывание "+reason);
                }
                var runner=new NpcRaiderController(MovementSettings.Load(),random);
                for(int i=0;i<60;i++)runner.Step(caster,ActorTypes.Get(id),player,true,room,1f/60);
                Check(ZombiePull.Casting(caster) && caster.creature.timer==0,"длительность после смены владельца");
                runner.Step(caster,ActorTypes.Get(id),player,true,room,1f/30);
                Check(!ZombiePull.Casting(caster) && ActorHoldRules.Reconcile(world,owners) && player.hold==null &&
                    player.holdEpoch==epoch+1 && !ActorHoldRules.Reconcile(world,owners),"окончание захвата");
                Debug.Log($"ZombiePull PASS {id}, смена владельца, 50 тактов, стена, 4 прерывания.");
            }
        }
    }
}
