using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZombieActionChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Особая атака гуля. "+detail);
        }

        static void CheckImpact(ActorState soldier,int rate)
        {
            var room=new RoomLayout {id=soldier.level,left=-15,right=15,bottom=-2,top=10,ladders=Array.Empty<RoomLadder>()};
            var floor=new RoomSurface {x=-15,y=-1,width=30,height=1,sourceWallBlockId="base"};
            var wall=new RoomSurface {x=5,y=0,width=.8f,height=4,sourceWallBlockId="block"};
            room.platforms=new[]{floor,wall};
            RoomSurfaces.Prepare(room);
            var world=new WorldState {worldId="soldier",branchId="test"};
            var block=new WallBlockState {id="block",level=room.id,maxHealth=100,health=100,damageThreshold=50};
            var ground=new WallBlockState {id="base",level=room.id,maxHealth=50,health=50,damageThreshold=1};
            world.wallBlocks.Add(block);
            world.wallBlocks.Add(ground);
            var player=new ActorState {id="target",actorType="pony",owner="peer",level=room.id,health=100,player=true,connected=true,x=9};
            soldier.owner=player.owner;
            soldier.perception=new NpcPerceptionMemory {hasKnownPosition=true,knownX=player.x};
            soldier.creature=new NpcCreatureState {mode=ZombieBrain.Hunt,timer=140};
            world.actors.Add(soldier);
            world.actors.Add(player);
            var type=ActorTypes.Get(soldier.actorType);
            var ai=new NpcRaiderController(MovementSettings.Load(),new System.Random(104));
            var motion=ai.Movement(soldier,type,room);
            NpcTerrainContactMessage contact=default;
            void Contact(ActorState actor,Vector2 feet,Vector2 speed)
            {
                if(speed.x<=0)return;
                contact=new NpcTerrainContactMessage {world=world.worldId,branch=world.branchId,level=room.id,
                    actor=actor.id,generation=actor.generation,life=actor.lifecycleSequence,
                    token=Guid.NewGuid().ToString("N"),feet=feet,speed=speed};
            }
            for(int i=0;i<rate*2 && contact.token==null;i++)
            {
                ai.Step(soldier,type,player,false,room,1f/rate);
                NpcTerrainImpact.Report(soldier,motion.ImpactCorner,motion.ImpactVelocity,Contact);
            }
            Check(contact.speed.x>6,$"разгон {rate} Гц, {soldier.Position}, скорость {soldier.Velocity}, режим {soldier.creature.mode}, бег {type.raider.RunSpeed}");
            bool Hit(NpcTerrainContactMessage hit,bool paused=false)=>CoopSession.ResolveTerrainContact(world,player,hit,_=>paused,_=>room);
            var slow=contact;slow.speed.x=6;
            var old=contact;old.generation++;
            Check(!Hit(contact,true) && !Hit(slow) && !Hit(old),"пауза, скорость, поколение");
            soldier.creature.mode=ZombieBrain.QuakeReady;
            Check(!Hit(contact),"удар в подготовке");
            soldier.creature.mode=ZombieBrain.Hunt;
            Check(Hit(contact) && block.health==50 && !Hit(contact) && block.revision==1,"первый удар и дубль");
            contact.token=Guid.NewGuid().ToString("N");
            soldier.creature.mode=ZombieBrain.Quake;
            Check(Hit(contact) && StateJson.Copy(block).Destroyed,"разрушение в особой атаке");
            var door=new DoorState {id="gate",definition="door2",surfaceTexture="metal",level=room.id,
                x=5,y=0,width=.8f,height=4,integrity=new DoorIntegrity {maxHealth=100,health=100}};
            world.doors.Add(door);
            wall.sourceWallBlockId=null;
            wall.sourceDoorId=door.id;
            RoomSurfaces.Prepare(room);
            contact.token=Guid.NewGuid().ToString("N");
            Check(!Hit(contact) && door.integrity.health==100,"порог усиленной двери");
            door.definition="door1";
            door.trialSealed=true;
            Check(!Hit(contact) && !door.Destroyed,"запечатанная дверь");
            door.trialSealed=false;
            Check(Hit(contact) && !Hit(contact) && door.integrity.health==50,"один удар по двери");
            contact.token=Guid.NewGuid().ToString("N");
            Check(Hit(contact) && door.Destroyed,"разрушение двери");
            room.platforms=new[]{floor};
            RoomSurfaces.Prepare(room);
            contact.token=Guid.NewGuid().ToString("N");
            soldier.Position=contact.feet=Vector2.zero;
            contact.speed=Vector2.down*7;
            Check(!Hit(contact) && ground.health==50,"порог пола при падении");
            ground.damageThreshold=0;
            soldier.creature.mode=null;
            contact.speed=Vector2.down*9;
            Check(!Hit(contact),"падение без разгона на границе скорости");
            contact.speed=Vector2.down*9.1f;
            Check(Hit(contact) && ground.Destroyed,"тяжёлое падение");
            Debug.Log($"ZombieImpact PASS {rate} Гц, разгон, два удара по 50, три состояния двери, падение и порог пола.");
        }

        static void CheckShaking(int rate,ActorState light,ActorState heavy)
        {
            float dt=1f/rate;
            var bounds=Rect.MinMaxRect(-5,-1,5,8);
            var room=new RoomLayout {id="quake",left=-12,right=12,bottom=-2,top=10,
                ladders=new[]{new RoomLadder {x=0,bottom=0,top=4}},
                platforms=new[]{new RoomSurface {x=-12,y=-1,width=24,height=1},
                    new RoomSurface {x=1,y=2.8f,width=3,height=.2f,oneWay=true}}};
            RoomSurfaces.Prepare(room);
            ActorState Player(float x=0,float y=0)=>new() {id="pony",player=true,connected=true,health=100,
                actorType="pony",level=room.id,x=x,y=y};
            var waves=new RoomQuakes(new System.Random(104));
            MovementController Controller()=>new(room) {Quakes=waves};
            void Advance()=>waves.Advance(dt,_=>false);
            var walker=Player();
            waves.Pulse(room.id,bounds,12.9f);
            waves.Pulse(room.id,bounds,4);
            waves.Advance(1,_=>true);
            Check(waves.Strength(walker,out _)==12,"сила после паузы");
            var remote=Player();remote.level="other";
            Check(waves.Strength(remote,out _)==0 && waves.Strength(Player(6),out _)==0,"граница толчка");
            Check(RoomQuakes.SpeedLimit(100,5)==3 && RoomQuakes.SpeedLimit(101,12)==0 &&
                Mathf.Approximately(RoomQuakes.SpeedLimit(50,5),4.5f) && RoomQuakes.SpeedLimit(50,12)==6,"масса и предел");
            Controller().Step(walker,Vector2.zero,false,dt);
            Check(walker.y>0 && walker.vy>0 && walker.vy<=6 && Mathf.Abs(walker.vx)<=6 && walker.health==100,
                $"подброс {rate}, {walker.Position}, {walker.Velocity}");
            Controller().Step(light,Vector2.zero,false,dt);
            Controller().Step(heavy,Vector2.zero,false,dt);
            Check(light.y>0 && heavy.y==0,$"массы NPC {light.y} и {heavy.y}");
            var jumping=Player(-2);
            Controller().Step(jumping,Vector2.zero,true,dt);
            Check(jumping.y>0 && jumping.vy>6,"обычный прыжок");
            var air=Player(-2,2);
            Controller().Step(air,Vector2.zero,false,dt);
            Check(air.vy<0 && air.vx==0,"подбрасывание в воздухе");
            var falling=Player(2,3.01f);
            falling.vy=-4;
            Controller().Step(falling,Vector2.zero,false,dt);
            Check(falling.y<3 && falling.vy<0,"прохождение балки");
            var ladder=Player(0,2);
            ladder.climbing=true;
            var motion=Controller();
            int samples=0;
            for(int i=0;i<rate && waves.Strength(ladder,out var tick)>5;i++)
            {
                if(tick)samples++;
                motion.Step(ladder,Vector2.up,false,dt);
                Check(!ladder.climbing,"повторный захват при сильном толчке");
                Advance();
            }
            Check(samples==7 && waves.Strength(ladder,out _)==5,"затухание до 5");
            motion.Step(ladder,Vector2.up,false,dt);
            Check(ladder.climbing,"возврат захвата лестницы при 5");
            falling=Player(2,3.01f);
            falling.vy=-4;
            Controller().Step(falling,Vector2.zero,false,dt);
            Check(falling.y==3 && falling.vy==0,$"возврат опоры балки при 5, {rate} Гц, y={falling.y}, vy={falling.vy}");
            for(int i=0;i<rate && waves.Strength(ladder,out var tick2)>0;i++)
            {
                if(tick2)samples++;
                Advance();
            }
            Check(samples==12 && waves.Strength(ladder,out _)==0,"число тактов "+samples);
            Debug.Log($"ZombieShaking PASS {rate} Гц, {samples} тактов, игрок, масса NPC, прыжок, лестница и балка.");
        }

        public static void CheckActions()
        {
            Anatomy.Load();
            WeaponCatalog.Load();
            ActorTypes.Load();
            Run(CreatureCatalog.Load());
        }

        public static void Run(CreatureCatalog catalog)
        {
            var room=new RoomLayout {id="quake",left=-40,right=40,bottom=-5,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-40,y=-1,width=80,height=1}}};
            RoomSurfaces.Prepare(room);
            ActorState Body(string id)=>catalog.Require(id).spawn.Create(new TrainingPlacement {id="foe",type=id,facing=1,x=0,y=0},room.id);
            foreach(int rate in new[]{30,60,144})CheckShaking(rate,Body("zombie1"),Body("zombie5"));
            foreach(int n in new[]{1,2,3,5,6,7,9})
            {
                string id="zombie"+n;
                var body=Body(id);
                var settings=ActorTypes.Get(id).raider;
                var atlas=GameAssets.Load<AtlasSpriteAsset>("Original/Creatures/"+id+"/artwork");
                string pose=n is 2 or 5 or 7?"super":"pre";
                int count=n switch {1 or 9=>24,2 or 7=>4,5=>17,_=>18};
                var clip=atlas.CreateDefinition().clips.Single(c=>c.pose==pose);
                var frames=atlas.Frames(pose);
                Check(clip.row==(n==5?1:8) && clip.count==count && frames.Length==count && frames.All(f=>f!=null) &&
                    clip.framesPerSecond==(n==5?60:30) && clip.loop==(pose=="super") && clip.loopStartFrame==(n==5?1:0),id+" кадры");
                body.creature=new NpcCreatureState {mode=n switch {1 or 9=>ZombieLeap.Ready,2 or 7=>"pull",
                    _=>ZombieBrain.Mode(n==5?RaiderState.Super:RaiderState.Prepare,settings.zombieSuper)}};
                StanceAnimation.Select(body,"idle",false);
                uint sequence=body.poseSequence;
                ActorPose.Advance(body,.1f);
                if(n is 2 or 7)body.creature.mode="pull-close";
                StanceAnimation.Select(body,"run",false);
                Check(body.pose==pose && body.poseTime>0 && body.poseSequence==sequence,id+" непрерывная поза");
                body.creature.mode=null;
                StanceAnimation.Select(body,"idle",false);
                Check(body.pose=="idle",id+" выход из позы");
            }

            CheckImpact(Body("zombie5"),30);
            CheckImpact(Body("zombie5"),60);
            GameAssets.Load<ExplosionVisual>("Presentation/Quake").Validate();
            var wave=GameAssets.Load<ExplosionAnimationAsset>("Presentation/QuakeAnimation").CreateArtwork();
            Check(wave.frames.Length==10 && wave.framesPerSecond==30,"длительность толчка");
            for(int i=0;i<10;i++)
            {
                var frame=wave.frames[i];
                var feet=new Vector2(17,8);
                var center=ZombieQuake.Center(feet,i+1);
                Check(frame.name==(i+1).ToString() && frame.pixelsPerUnit==50 &&
                    frame.rect==new Rect(i%5*194,i/5*194,194,194) && frame.pivot==new Vector2(97,97) &&
                    center.y==feet.y && Mathf.Abs(center.x-feet.x)<=.4f,"кадр кольца "+i);
            }
            var actor=Body("zombie5");
            actor.Position=Vector2.zero;
            actor.creature=new NpcCreatureState();
            var s=ActorTypes.Get(actor.actorType).raider;
            Check(s.zombieSuper==6 && s.angerFrames==220 && s.prepareFrames==15 && s.superFrames==45,"ss 6");
            var point=Vector2.right*9;
            var mind=new RaiderMind {state=RaiderState.Pursue,timer=500,alert=20,point=point};
            var senses=new RaiderSenses(true,point,true,point);
            var random=new System.Random(104);
            int pulses=0,starts=0;
            for(int i=1;i<=285;i++)
            {
                int before=actor.creature.quakeSerial;
                var action=ZombieBrain.Tick(mind,s,actor,room,senses,false,random);
                var state=actor.creature;
                state.mode=ZombieBrain.Mode(mind.state,s.zombieSuper);
                state.timer=mind.timer;
                Check(action.spit==null && action.bodyHit==0 && (i!=221 || state.mode==ZombieBrain.QuakeReady),"подготовка "+i);
                bool hit=ZombieQuake.Started(actor,before);
                Check(hit==(i>=237 && i<=281 && (i-237)%4==0),"такт "+i);
                if(hit)
                {
                    pulses++;
                    if(state.quakeStart)starts++;
                    Check(state.quakeStrength==12 && state.quakeStart==(pulses==1),"сила "+i);
                }
                if(i is 225 or 249)
                {
                    actor=StateJson.Copy(actor);
                    var saved=new RaiderMind();
                    ZombieBrain.Resume(saved,actor.creature,s.zombieSuper);
                    Check(saved.timer==mind.timer && saved.state==mind.state && !ZombieQuake.Started(actor,pulses),"загрузка "+i);
                    mind=saved;
                }
            }
            Check(pulses==12 && starts==1 && actor.creature.mode==ZombieBrain.Hunt,"конец серии");
            var policy=new NpcPerception(ActorTypes.Get(actor.actorType).perception);
            var listener=Body("zombie5");
            listener.id="listener";
            listener.Position=Vector2.right*15;
            HearingResult Hear(bool start)=>policy.ListenToBroadcast(room,listener,"quake:1",room.id,Vector2.zero,false,
                noiseVolume:ZombieQuake.Volume(start));
            Check(Hear(false)==HearingResult.Inaudible && Hear(true)==HearingResult.New,"слышимость на 15 м");
            listener.Position=Vector2.right*9;
            Check(Hear(false)==HearingResult.Updated && Mathf.Abs(listener.perception.KnownPosition.x)<=2.5f &&
                Mathf.Abs(listener.perception.KnownPosition.y)<=2.5f && listener.target==null,"слышимость на 9 м");
            var shake=new ChiefQuake();
            shake.Pulse(12);
            Check((shake.Sample(null,room.id,0)-new Vector2(.24f,.06f)).sqrMagnitude<.000001f,"амплитуда");
            shake.Reset();
            Check(shake.Sample(null,room.id,0)==Vector2.zero,"смена комнаты");
            Debug.Log("ZombieActionChecks PASS: семь анимаций, 12 толчков, две загрузки.");
        }
    }
}
