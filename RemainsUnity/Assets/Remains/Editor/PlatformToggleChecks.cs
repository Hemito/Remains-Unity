using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PlatformToggleChecks
    {
        static void Check(bool valid,string detail)
        {
            if(!valid)throw new InvalidOperationException("Стоки 2. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(106,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            string level=WorldFactories.StageLevel("canter",3);
            for(int i=0;i<=3;i++)FactoryPreparation.CreateRegion(world,WorldFactories.StageLevel("canter",i));
            LevelTimeMigration.Prepare(world,new[]{level});
            FactoryContentSources.Prepare(world,level);
            try
            {
                var room=FactoryContentSources.Require(world,level);
                var root=room.GetComponent<FactoryLevelRoot>();
                var batch=RoomContentBatch.Read(room,level);
                RoomContentInstaller.Apply(world,batch);
                var source=root.Objects.First(p=>p.Room.Template.Template=="remains:canter:stoki2" &&
                    p.Source.Code=="nfVdIexR7Ke3YmcK");
                var controls=root.Objects.Where(p=>p.Room==source.Room &&
                    p.Source.Code is "r0R5zesNfZXl8KHF" or "rCNEGWllFCzR7X4t").OrderBy(p=>p.Position.x).ToArray();
                Check(controls.Length==2,"Нет двух исходных кнопок.");
                CanterPlatformWalkChecks.Cross(world,source,controls);
                Verify(world,batch,source,controls);
            }
            finally{FactoryContentSources.Discard(world,level);}
        }

        static void Verify(WorldState world,RoomContentBatch batch,FactoryPlacedObject source,FactoryPlacedObject[] controls)
        {
            var platform=world.movingPlatforms.Single(p=>p.id==source.Id);
            var buttons=controls.Select(c=>world.mechanismButtons.Single(b=>b.id==c.Id)).ToArray();
            Check(platform.repeating && platform.segment==null && platform.travelSeconds==6 && platform.waitSeconds==1 &&
                platform.groupId=="d2" && (platform.End-platform.Start-new Vector2(source.Room.Cell.Mirror?-11.2f:11.2f,0)).sqrMagnitude<1e-8f,
                "Маршрут платформы "+source.Id);
            Check(buttons.All(b=>b.trial is {manual:true,platform:{action:"pop"}} && b.trial.platform.targets.Single()==platform.id &&
                b.groupId==platform.groupId && b.roomId==platform.roomId && b.repairState==MechanismRepairStates.NeedsRepair),
                "Связи кнопок "+source.Id);
            var actors=buttons.Select(b=>new ActorState {id="test:"+b.id,level=b.level,x=b.x,y=b.y,player=true,
                connected=true,health=100,actorType="pony",progression=new CharacterProgression {skills={["repair"]=2}}}).ToArray();
            world.actors.AddRange(actors);
            var type=MechanismCatalogAsset.Load().Button(buttons[0].definition).CreateDefinition();
            var motion=new MovingPlatformMotion(MechanismCatalogAsset.Load().Platform(platform.definition).CreateDefinition());
            var others=world.movingPlatforms.Where(p=>p.id!=source.Id).ToDictionary(p=>p.id,p=>p.revision);
            var ops=new MechanismOperations(world);
            var replica=new WorldReplicaCheck(world);
            void Repair(int n)
            {
                var button=buttons[n];
                string id="mechanism:repair:"+button.id;
                var hold=new ButtonRepairProgress();
                double duration=type.repairDurationSeconds;
                hold.Begin(id,actors[n],button,duration,type.interactionRadius);
                Check(hold.Step(actors[n],button,true,false,duration*.5).Outcome==ButtonRepairOutcome.InProgress,
                    "Раннее завершение ремонта "+id);
                var candidate=hold.Step(actors[n],button,true,false,duration*.5).Candidate;
                Check(candidate!=null && ops.ApplyRepair(actors[n],button,candidate,type.interactionRadius,id).Changed &&
                    !button.pressed && platform.segment==null,"Починка сама запустила платформу или не прошла "+id);
                replica.Send(id);
            }
            void Press(int n,double now)
            {
                var b=buttons[n];
                long revision=b.revision;
                string id="mechanism:toggle:"+b.id+":"+revision;
                MechanismOperationResult Use()=>ops.TryToggleDoors(actors[n],b,type.interactionRadius,revision,id,now);
                Check(Use().Changed && Use().Outcome==MechanismOperationOutcome.Duplicate &&
                    b.revision==revision+1 && others.All(p=>world.movingPlatforms.Single(q=>q.id==p.Key).revision==p.Value),
                    "Повтор или чужая платформа "+id);
                replica.Send(id);
            }
            void Sample(double time,double expected,bool moving)
            {
                foreach(var w in new[]{world,replica.Guest})
                {
                    var route=w.movingPlatforms.Single(p=>p.id==source.Id);
                    var sample=motion.Evaluate(route,time);
                    Check(Math.Abs(sample.Progress-expected)<1e-6 && sample.Moving==moving,
                        $"Фаза {time}, получено {sample.Progress}, движение {sample.Moving}");
                }
            }
            Repair(0);
            Check(ops.TryToggleDoors(actors[1],buttons[1],type.interactionRadius,0,"mechanism:locked",9).Outcome==
                MechanismOperationOutcome.Rejected && buttons[1].revision==0 && platform.segment==null,"Общий ремонт двух кнопок.");
            Repair(1);
            Press(0,10);Sample(10.5,0,false);Sample(14,.5,true);
            Press(1,14);Sample(39,.5,false);
            var saved=replica.Restore();
            RoomContentInstaller.Apply(saved,batch);
            var restored=saved.movingPlatforms.Single(p=>p.id==source.Id);
            Check(restored.segment.pausedAt==14 && !motion.Evaluate(restored,39).Moving,"Пауза при загрузке.");
            var other=saved.mechanismButtons.Single(b=>b.id==buttons[1].id);
            Check(new MechanismOperations(saved).TryToggleDoors(saved.Find(actors[1].id),other,type.interactionRadius,
                other.revision,"mechanism:resume",39).Changed && motion.Evaluate(restored,42).Progress==1,
                "Возобновление из копии гостя.");
            Press(1,39);Sample(40,2d/3,true);Sample(42.5,1,false);Sample(46,.5,true);
            Press(0,46);Sample(50,.5,false);
            Press(1,50);Sample(53.5,0,false);Sample(57,.5,true);
            Check(!buttons[0].pressed && buttons[1].pressed && platform.revision==5,"Состояние пультов после остановок.");
            Debug.Log($"PlatformToggleChecks PASS {source.Id} ticks={replica.Sequence} repairs=2 toggles=5");
        }
    }
}
