using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AlicornPatrolChecks
    {
        sealed class Choice : System.Random
        {
            readonly int decision;
            public Choice(int decision)=>this.decision=decision;
            public override int Next(int limit)=>decision;
            public override int Next(int min,int max)=>max-1;
            public override double NextDouble()=>.25;
        }

        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Патруль аликорнов. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            foreach(var kind in new[]{"alicorn1","alicorn2","alicorn3"})
            {
                var asset=GameAssets.Load<AtlasSpriteAsset>(ActorTypes.Get(kind).artwork);
                var walk=asset.Frames("walk");
                var clip=asset.CreateDefinition().clips.Single(c=>c.pose=="walk");
                Check(walk.Length==29 && walk.Select(f=>f.rect).Distinct().Count()==29 &&
                    walk[0].rect!=asset.Frames("jump")[0].rect && clip.row==0 && clip.loop && clip.loopStartFrame==1 &&
                    clip.framesPerSecond==30 && ActorTypes.Get(kind).motion.jumpSpeed==9,"Кадры или прыжок "+kind);
            }
            foreach(int rate in new[]{30,60,144})Motion(rate);
            var world=Prepare(104);
            FactoryPreparation.CreateRegion(world,"mtn");
            Guards(world,"mtn");
            var trial=RoomTrialCatalog.Load().Require("talisman");
            for(int seed=104;seed<116;seed++)
            {
                var other=Prepare(seed);
                string parent=trial.band==0?trial.land:WorldFactories.StageLevel(trial.land,trial.band);
                var plan=FactoryLayoutReader.Read(FactoryPreparation.CreateRegion(other,parent).layout,trial.land);
                foreach(var gate in plan.Cells.Where(c=>c.TrialId==trial.id))
                {
                    Guards(other,RoomTrialCatalog.Level(parent,gate));
                    Debug.Log($"AlicornPatrol PASS МТН и испытание, seed {seed}.");
                    return;
                }
            }
            throw new InvalidOperationException("Нет входа в испытание талисмана.");
        }

        static WorldState Prepare(int seed)
        {
            var world=NewGameWorld.Create(seed,WorldMode.OriginalStory);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            return world;
        }

        static void Guards(WorldState world,string level)
        {
            LevelTimeMigration.Prepare(world,new[]{level});
            FactoryContentSources.Prepare(world,level);
            try
            {
                var room=FactoryContentSources.Require(world,level);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                var root=room.GetComponent<FactoryLevelRoot>();
                var layout=root.Prepared.Physics;
                int guards=0,posts=0;
                foreach(var point in root.Objects.Where(p=>p.Source.Type=="remains:obj:alicorn"))
                {
                    guards++;
                    var actor=world.Find(point.Id);
                    bool post=point.Source.Params.TryGetValue("ai",out var ai) && ai is "quiet" or "stay";
                    Check(GuardTelekinesis.Guard(actor) && (layout.stationaryWhenCalm?.Contains(point.Id)==true)==post,
                        "Приказ "+point.Id);
                    if(post)posts++;
                }
                Check(level=="mtn"?guards==22 && posts==3:posts==1,$"Уровень {level}, охраны {guards}, постов {posts}");
                AlicornFieldChecks.Run(world,level);
                Debug.Log($"AlicornPosts PASS {level}, охраны {guards}, постов {posts}");
            }
            finally{FactoryContentSources.Discard(world,level);}
        }

        static void Motion(int rate)
        {
            var room=new RoomLayout {id="l",left=-12,right=12,top=10,bottom=-2,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-5,y=-1,width=10,height=1,oneWay=true},
                    new RoomSurface {x=-4,y=0,width=1,height=4}},stationaryWhenCalm=new HashSet<string>()};
            RoomSurfaces.Prepare(room);
            ActorState New()=>new() {actorType="alicorn1",anatomy="alicorn1",id="g",owner="a",level="l",
                creature=new NpcCreatureState {alicorn=new AlicornCombat(),patrol=new AlicornPatrol()}};
            var type=ActorTypes.Get("alicorn1");
            var random=new Choice(1);
            void Step(ActorState a,int frames,System.Random rng)
            {
                for(int i=0;i<frames;i++)a.creature.patrol.Step(a,type.motion,room,1f/rate,rng);
            }
            var actor=New();
            Step(actor,rate,random);
            Check(actor.pose=="walk" && actor.x>1.7f && actor.x<=1.81f && actor.creature.patrol.remaining==60,
                $"Частота {rate}, позиция {actor.Position}, таймер {actor.creature.patrol.remaining}");
            var message=new PoseMessage {patrol=AlicornPatrol.Capture(actor)};
            var writer=new Mirror.NetworkWriter();
            writer.Write(message);
            var received=new Mirror.NetworkReader(writer.ToArraySegment()).Read<PoseMessage>();
            Check(CoopSession.ValidCreatureMotion(actor,received) && !received.patrol.ValidFor(new ActorState {actorType="bossalicorn"}) &&
                !new AlicornPatrol {remaining=90}.ValidFor(actor) && !new AlicornPatrol {remainder=double.NaN}.ValidFor(actor),"Проверка позы");
            var owner=New();
            ActorPose.CopyMotion(actor,owner);
            Check(owner.creature.patrol.remaining==60 && !ReferenceEquals(actor.creature.patrol,owner.creature.patrol),"Копирование таймера");
            owner.creature.patrol=null;
            AlicornPatrol.Apply(owner,received.patrol);
            owner=StateJson.Copy(owner);
            owner.owner="b";owner.generation++;
            Step(owner,rate,random);Step(actor,rate,random);
            Check(actor.Position==owner.Position && owner.creature.patrol.remaining==30 && received.patrol.remaining==60,
                "Продолжение после передачи");
            Step(owner,rate,random);
            Check(owner.x<5 && owner.facing==-1 && owner.y==0,"Разворот у края");
            float wall=-3+Anatomy.Movement(owner).width*.5f;
            for(int i=0;i<4*rate && owner.facing<0;i++)
            {
                Step(owner,1,random);
                Check(owner.x>=wall-.001f,"Проход через стену "+owner.x);
            }
            Check(Mathf.Abs(owner.x-wall)<.001f && owner.facing==1,$"Разворот у стены, X={owner.x}, граница {wall}");

            var still=New();
            Step(still,rate,new Choice(0));
            Check(still.x==0 && still.creature.alicorn.cloak==300 && still.creature.alicorn.ability<0,"Маскировка в покое");
            room.stationaryWhenCalm.Add("g");
            var guard=New();guard.y=3;
            Step(guard,rate,random);
            Step(guard,4*rate,new Choice(0));
            Check(guard.y==0 && guard.x==0 && guard.pose=="idle" && guard.creature.alicorn.cloak==0,"Посадка на пост");
            var ai=new NpcCreatureController();
            ai.Step(guard,type,null,new Vector2(4,2),room,null,1f/rate);
            Check(guard.creature.patrol==null && guard.vx>0 && guard.pose=="jump","Пост не реагирует на цель");
            Debug.Log($"AlicornMotion PASS {rate} Гц");
        }
    }
}
