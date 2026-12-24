using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class HellhoundChecks
    {
        const string Type="hellhound1";
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Гончие. "+context);
        }
        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            world.actors.Add(new ActorState {id="viewer",player=true,connected=true,level="encl"});
            try
            {
                FactoryPreparation.CreateRegion(world,"encl");
                LevelTimeMigration.Prepare(world,new[]{"encl"});
                FactoryContentSources.Prepare(world,"encl");
                var room=FactoryContentSources.Require(world,"encl");
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,"encl"));
                Patrol(world,room.GetComponent<FactoryLevelRoot>());
            }
            finally{FactoryContentSources.Clear();}
        }

        public static void Trial(WorldState world,string level)
        {
            var pack=world.actors.Where(a=>a.level==level && a.actorType==Type).ToArray();
            Check(pack.Length==5 && pack.Count(a=>a.factoryEnemy?.trialHero==true)==1,"Состав испытания "+level);
            Check(pack.All(a=>a.inventory.Count(i=>i.definition=="item:kogt")== (a.factoryEnemy.rolledChampion>0?1:0)),"Коготь только у усиленной гончей");
            Check(pack.All(a=>ProgressionCatalog.Original.DefeatExperience(a)==(a.factoryEnemy.trialHero?5000:1000)),
                "Опыт в испытании");
        }
        static void CheckEnclaveFloor(WorldState source,ActorState hound)
        {
            const string level="encl";
            var world=StateJson.Copy(source);
            var viewer=world.actors.First(a=>a.player);
            viewer.connected=true;viewer.level=level;
            using var geometry=new SimulationGeometry(_=>RoomLayout.Load(level,world));
            geometry.Reconcile(world);
            var room=geometry.Get(level);
            var hull=Anatomy.Movement(hound);
            float step=room.terrain.Cell;
            foreach(var surface in room.platforms)
            {
                if(surface.oneWay || surface.slopeDirection!=0 || surface.sourceDoorId!=null ||
                    surface.sourceWallBlockId!=null || surface.width<hull.width+step*3)continue;
                for(float x=surface.x+step*1.5f+hull.width*.5f;x<surface.x+surface.width-step-hull.width*.5f;x+=step)
                {
                    var feet=new Vector2(x,surface.y+surface.height);
                    var center=new Vector2(x,feet.y-.01f);
                    string key=TerrainDurability.Target(room,surface,center);
                    if(key==null || !ActorTerrainMotion.IsClear(room,hull,feet) ||
                        room.WaterAt(feet,hull.height)!=WaterDepth.Dry)continue;
                    var material=room.terrain.Material(Mathf.FloorToInt(x/step),Mathf.RoundToInt(surface.y/step));
                    if(material.Hp>5000 || material.Threshold>5000)continue;
                    int count=world.wallBlocks.Count;
                    long revision=geometry.OcclusionRevision(level);
                    Check(NpcTerrainImpact.Apply(world,room,hull,feet,Vector2.down*8,5000,"test-fall"),"Пробой пола базы "+key);
                    var cut=world.wallBlocks.Skip(count).ToArray();
                    Check(cut.Length>=2 && cut.Any(b=>b.id==key) && cut.All(b=>b.Destroyed &&
                        TerrainDurability.Position(b,out var pos) && room.terrain.Bounds(pos).xMax>feet.x-hull.width*.5f &&
                        room.terrain.Bounds(pos).xMin<feet.x+hull.width*.5f),"Задеты лишние клетки или уцелела часть пола "+key);
                    geometry.Reconcile(world,WorldChangeKind.WallBlocks);
                    Check(geometry.OcclusionRevision(level)>revision && !ActorTerrainMotion.Supported(geometry.Get(level),hull,feet),
                        "После разрушения на базе осталась опора "+key);
                    var saved=StateJson.Copy(world);
                    using var next=new SimulationGeometry(_=>RoomLayout.Load(level,saved));
                    next.Reconcile(saved);
                    Check(!ActorTerrainMotion.Supported(next.Get(level),hull,feet),"Опора вернулась после загрузки "+key);
                    Debug.Log($"Hellhound enclave PASS: {key}, пробито клеток {cut.Length}, опоры нет после загрузки.");
                    return;
                }
            }
            throw new InvalidOperationException("На базе нет пригодной разрушаемой площадки для проверки гончей.");
        }

        static void Climb(ActorState hound,ActorTypeDefinition type)
        {
            const float dt=1f/60;
            var floor=new RoomSurface {x=-12,y=-1,width=24,height=1};
            var wall=new RoomSurface {x=2.4f,y=0,width=8,height=4};
            var room=new RoomLayout {id="climb",left=-12,right=12,bottom=-1,top=10,
                ladders=Array.Empty<RoomLadder>(),platforms=new[]{floor,wall}};
            RoomSurfaces.Prepare(room);
            var controller=new NpcCreatureController();
            var ground=new MovementController(room,NpcController.Movement(MovementSettings.Load(),type));
            var target=new ActorState {id="prey",level=room.id,player=true,connected=true,x=6,y=4};
            var clip=AtlasAnimationData.Get(type.artwork).Clip("climb");
            Check(clip.count==12,"Кадры лазания");
            void Tick(ActorState unit)
            {
                controller.Step(unit,type,target,target.Position,room,ground,dt);
                ActorPose.Advance(unit,dt);
                Check(ActorTerrainMotion.IsClear(room,Anatomy.Movement(unit),unit.Position),
                    $"Заход в стену {unit.Position} при {unit.pose}");
            }
            hound.level=room.id;hound.Position=hound.Velocity=Vector2.zero;
            hound.creature=new NpcCreatureState {timer=2.5f};
            for(int i=0;i<62;i++)
            {
                Tick(hound);
                Check(!hound.climbing && hound.y==0,$"Ранний зацеп {i} {hound.Position}");
            }
            for(int i=0;i<20;i++)Tick(hound);
            var hull=Anatomy.Movement(hound);
            Check(hound.climbing && hound.pose=="climb" && hound.crouched && hull.width==1.4f && hull.height==1.4f &&
                hound.y>1 && hound.y<3 && Mathf.Approximately(hound.vy,type.motion.runSpeed*.6f) && clip.Sample(hound)>0,
                $"Подъём {hound.Position} {hound.Velocity} {hound.pose} кадр {clip.Sample(hound)}");
            var saved=StateJson.Copy(hound);
            var writer=new Mirror.NetworkWriter();
            writer.Write(new PoseMessage {hound=CoopSession.HoundSample(hound),climbing=hound.climbing,crouched=hound.crouched});
            var sample=new Mirror.NetworkReader(writer.ToArraySegment()).Read<PoseMessage>();
            Check(sample.climbing && sample.crouched && sample.hound.Valid && sample.hound.jump>0 &&
                sample.hound.jump==hound.creature.hound.jump && sample.hound.pursuit==0,"Передача таймеров");
            var peer=hound.Copy();peer.creature=null;
            CoopSession.ApplyHoundTimers(peer,sample.hound);
            Check(peer.creature.hound!=sample.hound && peer.creature.hound.jump==saved.creature.hound.jump &&
                CoopSession.HoundSample(target)==null,"Получение таймеров");
            peer.creature.hound.jump=0;
            ActorPose.CopyMotion(saved,peer);
            Check(peer.creature.hound!=saved.creature.hound && peer.creature.hound.jump==sample.hound.jump,"Смена владельца");
            for(int i=0;i<90 && hound.x<4;i++)
            {
                Tick(hound);Tick(peer);
                Check(peer.Position==hound.Position && peer.climbing==hound.climbing,"Расхождение на стене после загрузки");
            }
            Check(hound.x>=4 && hound.y>=4 && !hound.climbing && !hound.crouched,$"Выход на уступ {hound.Position}");
            room.platforms=new[]{floor};RoomSurfaces.Prepare(room);
            Tick(saved);
            Check(!saved.climbing && !saved.crouched,"Зацеп после пролома");
            wall.x=-10.4f;
            room.platforms=new[]{floor,wall};RoomSurfaces.Prepare(room);
            target.x=-6;
            hound.Position=new Vector2(-1.7f,0);hound.Velocity=Vector2.zero;
            hound.creature.hound.pursuit=HellhoundTimers.GripDelay;
            Tick(hound);
            Check(hound.climbing && hound.facing==-1,"Зацеп слева");
            room.ladders=new[]{new RoomLadder {x=-1.4f,bottom=0,top=4,facing=LadderFacing.Right}};
            Tick(hound);
            Check(hound.climbing && hound.facing==1 && hound.x> -1.7f,"Приоритет лестницы у стены");
            controller.Step(hound,type,null,null,room,ground,dt);
            Check(!hound.climbing && !hound.crouched,"Потеря цели на лестнице");
            var platform=new RoomSurface {x=-3,y=3.8f,height=.2f,width=6,oneWay=true};
            room.platforms=new[]{floor,platform};RoomSurfaces.Prepare(room);
            room.ladders=new[]{new RoomLadder {x=0,bottom=0,top=4,facing=LadderFacing.Left}};
            target.Position=Vector2.zero;
            hound.Position=new Vector2(0,4);hound.Velocity=Vector2.zero;
            hound.creature.hound.pursuit=HellhoundTimers.GripDelay;
            for(int i=0;i<12;i++)Tick(hound);
            Check(hound.climbing && hound.poseTime<0 && hound.y<3.5f && hound.facing==-1,"Спуск сквозь балку по лестнице");
            for(int i=0;i<90;i++)Tick(hound);
            Check(!hound.climbing && Mathf.Abs(hound.y)<.01f,$"Низ лестницы {hound.Position}");
            platform.oneWay=false;RoomSurfaces.Prepare(room);
            hound.Position=new Vector2(0,4);hound.Velocity=Vector2.zero;
            for(int i=0;i<90;i++)Tick(hound);
            Check(!hound.climbing && hound.y>=4,"Спуск через твёрдую поверхность");
            Debug.Log("HellhoundClimb PASS, уступ, загрузка, передача позы, пролом, лестница и сплошной пол");
        }

        static void Charge(ActorState hound,ActorTypeDefinition type)
        {
            var room=new RoomLayout {id="rush",left=-12,right=12,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>()};
            var floor=new RoomSurface {x=-12,y=-1,width=24,height=1};
            var wall=new RoomSurface {x=4,y=0,width=.8f,height=4,sourceWallBlockId="wall"};
            room.platforms=new[]{floor,wall};
            RoomSurfaces.Prepare(room);
            var world=new WorldState {worldId="hunt",branchId="pack"};
            var block=new WallBlockState {id="wall",level=room.id,maxHealth=6000,health=6000,damageThreshold=1000};
            world.wallBlocks.Add(block);
            var player=new ActorState {id="prey",owner="peer",level=room.id,player=true,connected=true,x=7};
            hound.level=room.id;hound.owner=player.owner;hound.Position=hound.Velocity=Vector2.zero;
            hound.perception=new NpcPerceptionMemory();hound.target=null;hound.health=hound.factoryEnemy.maxHealth;
            world.actors.Add(hound);world.actors.Add(player);
            var senses=new NpcPerception(type.perception,true);
            void Smell()=>senses.Step(hound,hound.perception,new[]{player},(_,_)=>false,1,_=>0);
            player.x=8;Smell();
            Check(hound.target==null,"Запах за пределами 400 пикселей");
            player.x=7;Smell();
            Check(hound.target==player.id && hound.perception.hasKnownPosition &&
                !senses.CanSee(hound,player,(_,_)=>false),"Запах за преградой не должен открывать линию удара");
            var controller=new NpcCreatureController();
            var ground=new MovementController(room,NpcController.Movement(MovementSettings.Load(),type));
            NpcTerrainContactMessage contact=default;
            controller.TerrainContact+=(actor,feet,speed)=>contact=new NpcTerrainContactMessage {world=world.worldId,branch=world.branchId,
                level=actor.level,actor=actor.id,generation=actor.generation,life=actor.lifecycleSequence,
                token=Guid.NewGuid().ToString("N"),feet=feet,speed=speed};
            for(int i=0;i<90 && contact.token==null;i++)
                controller.Step(hound,type,player,hound.perception.KnownPosition,room,ground,1f/60);
            var hull=Anatomy.Movement(hound);
            Check(contact.speed.x>6 && Mathf.Abs(contact.feet.x+hull.width*.5f-wall.x)<.001f,
                $"Нет удара с разбега {contact.speed} в {contact.feet}, гончая {hound.Position}, габариты {hull.width} × {hull.height}");
            bool Hit(NpcTerrainContactMessage hit,bool paused=false)=>CoopSession.ResolveTerrainContact(world,player,hit,_=>paused,_=>room);
            var weak=contact;weak.speed.x=6;
            var stale=contact;stale.generation++;
            var other=contact;other.branch="other";
            var far=contact;far.feet.x-=5;
            Check(!Hit(weak) && !Hit(stale) && !Hit(other) && !Hit(far) && !Hit(contact,true),"Проверки авторитета и скорости");
            player.owner="other";Check(!Hit(contact),"Удар от чужого владельца");player.owner=hound.owner;
            float y=hound.perception.knownY;
            hound.perception.knownY=6;Check(!Hit(contact),"Цель на другом этаже");hound.perception.knownY=y;
            Check(Hit(contact) && block.health==5000 && !Hit(contact) && block.revision==1,
                $"Удар 1000, повтор, осталось {block.health}, высоты {hull.height}, {Anatomy.Movement(player).height}");
            hound.health=hound.factoryEnemy.maxHealth*.3f+.01f;
            Check(HellhoundImpact.Force(hound,player,contact.feet.y)==1000,"Усиление раньше 30%");
            hound.health=hound.factoryEnemy.maxHealth*.3f;
            contact.token=Guid.NewGuid().ToString("N");
            bool applied=Hit(contact);
            var saved=StateJson.Copy(block);
            Check(applied && block.Destroyed && block.revision==2 && saved.Destroyed,
                $"Удар 5000, применён {applied}, урон {HellhoundImpact.Force(hound,player,contact.feet.y)}, гончая {hound.health:R}/{hound.factoryEnemy.maxHealth:R}, блок {block.health}/{saved.health}, ревизия {block.revision}");
            // Stand in for publication of the changed geometry. No pass-through is granted by the AI.
            room.platforms=new[]{floor};RoomSurfaces.Prepare(room);
            for(int i=0;i<40 && hound.x<4.9f;i++)
                controller.Step(hound,type,player,hound.perception.KnownPosition,room,ground,1f/60);
            Check(hound.x>4.8f,"Проход после разрушения");
            var door=new DoorState {id="gate",definition="door1",surfaceTexture="metal",level=room.id,
                x=4,y=0,width=.8f,height=4,integrity=new DoorIntegrity {maxHealth=100,health=100}};
            world.doors.Add(door);
            wall.sourceWallBlockId=null;wall.sourceDoorId=door.id;
            room.platforms=new[]{floor,wall};RoomSurfaces.Prepare(room);
            hound.Position=contact.feet;
            contact.token=Guid.NewGuid().ToString("N");
            door.trialSealed=true;Check(!Hit(contact) && !door.Destroyed,"Запечатанная дверь");
            door.trialSealed=false;Check(Hit(contact) && door.Destroyed,"Разрушаемая дверь");
            floor.sourceWallBlockId="base";
            room.platforms=new[]{floor};RoomSurfaces.Prepare(room);
            var bottom=new WallBlockState {level=room.id,id="base",health=500,maxHealth=500};
            world.wallBlocks.Add(bottom);
            contact.token=Guid.NewGuid().ToString("N");
            contact.speed=Vector2.down*7;
            floor.oneWay=true;Check(!Hit(contact),"Сквозная балка");floor.oneWay=false;
            Check(Hit(contact) && bottom.Destroyed,"Удар вниз");
            Debug.Log($"Hellhound charge PASS: скорость {weak.speed.x} на пороге отклонена, разгон, запах, две силы удара, дверь и пол.");
        }

        static void PackRun(ActorState hound,ActorTypeDefinition type,RoomLayout room)
        {
            // NpcController shares movement between all actors of the same type on a level.
            foreach(int rate in new[]{30,60,144})
            {
                var settings=NpcController.Movement(MovementSettings.Load(),type);
                var ground=new MovementController(room,settings);
                var left=hound.Copy();var right=hound.Copy();
                left.id="left";right.id="right";
                left.Position=new Vector2(-1,0);right.Position=new Vector2(1,0);
                left.Velocity=right.Velocity=Vector2.zero;
                for(int i=0;i<rate/2;i++)
                {
                    ground.Step(left,Vector2.left,false,1f/rate,sprint:true);
                    ground.Step(right,Vector2.right,false,1f/rate,sprint:true);
                    Check(left.vx<0 && right.vx>0,$"Взаимный сброс разгона на {rate} Гц, такт {i}, скорости {left.vx} и {right.vx}");
                }
                Check(Mathf.Approximately(-left.vx,type.motion.runSpeed) && Mathf.Approximately(right.vx,type.motion.runSpeed),
                    $"Стая не разогналась на {rate} Гц, скорости {left.vx} и {right.vx}");
            }
            Debug.Log("HellhoundPack PASS 30/60/144");
        }

        public static void Patrol(WorldState world,FactoryLevelRoot root)
        {
            var sites=FactoryRandomEncounters.Plan(root).Where(p=>p.Unit=="hellhound").ToArray();
            Check(sites.Length==16 && sites.All(p=>world.Find("encl:"+p.LocalId)?.actorType==Type),"Расстановка на базе "+sites.Length);
            var hound=world.Find("encl:"+sites[0].LocalId).Copy();
            var room=new RoomLayout {id="hound",left=-12,right=12,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-12,y=-1,width=24,height=1}}};
            RoomSurfaces.Prepare(room);
            hound.level=room.id;hound.Position=Vector2.zero;
            var target=new ActorState {id="prey",actorType="pony",health=500,connected=true,player=true,level=room.id,x=7};
            var type=ActorTypes.Get(Type);
            var ground=new MovementController(room,NpcController.Movement(MovementSettings.Load(),type));
            var controller=new NpcCreatureController();
            PackRun(hound,type,room);
            AttackEvent hit=null;
            float peak=0;
            for(int i=0;i<120 && hit==null;i++)
            {
                bool close=controller.Step(hound,type,target,target.Position,room,ground,1f/60);
                peak=Mathf.Max(peak,hound.vx);
                if(close && NpcNaturalAttack.Begin(hound,target))hit=NpcNaturalAttack.Complete(hound,target,room);
            }
            Check(peak>type.motion.walkSpeed && hit!=null && hit.naturalAttackTarget==target.id,
                $"Преследование и удар, скорость {peak}, позиция {hound.Position}");
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            Check(receiver.Apply(target,hit,true) && target.health<500 && !receiver.Apply(target,hit,true),"Повтор укуса");
            hound=StateJson.Copy(hound);
            hound.Position=Vector2.zero;hound.Velocity=Vector2.zero;
            target.Position=new Vector2(4,3);
            controller.Step(hound,type,target,target.Position,room,ground,1f/60);
            Check(hound.vy>0 && hound.creature.hound.jump>=1 && hound.creature.hound.jump<80/30f,"Прыжок за целью");
            Climb(hound.Copy(),type);
            Charge(hound.Copy(),type);
            CheckEnclaveFloor(world,hound);
            Debug.Log($"HellhoundChecks PASS, 16 гончих, скорость {peak}, здоровье после укуса {target.health}, прыжок {hound.vy}");
        }
    }
}
