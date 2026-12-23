using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class StableStageChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Стойло. "+detail);
        }

        static TravelPoint[] Install(WorldState world,string level)
        {
            LevelTimeMigration.Prepare(world,new[]{level});
            FactoryContentSources.Prepare(world,level);
            var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
            RoomContentInstaller.Apply(world,batch);
            return batch.travelPoints;
        }

        static RoomLayout Physics(WorldState world,string level)=>
            TravelLanding.Preview(world,level,RoomLayout.Load(level,world));

        static void Walk(WorldState world,TravelPoint back,TravelPoint next,TravelPoint core,TravelPoint[] points)
        {
            string level=back.level;
            var room=Physics(world,level);
            var actor=new ActorState {id="visitor",player=true,connected=true,anatomy="pony",health=100,
                progression=new CharacterProgression()};
            TravelRules.Apply(actor,level,room,back);
            var motion=new MovementController(room);
            motion.PositionRecovered+=a=>throw new InvalidOperationException("Выталкивание "+level+" "+a.Position);
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var area=root.Objects.Single(p=>p.Source.Id==(core==null?"trig_stableNextLevel":"trig_stableNextLevel2"));
            string dialogue=core==null?"stableNextLevel":"stableNextLevel2";
            var state=world.campaign;
            for(int i=0;i<600 && !next.Interactable(world,actor,room);i++)
            {
                motion.Step(actor,Vector2.right,false,1f/60);
                if(CampaignAreas.AreaBounds(area).Contains(actor.Position))
                    FactoryContentSources.EnterCampaignArea(world,actor);
            }
            if(!state.conversations.Contains(dialogue))
                Check(CampaignProgress.Finish(state,level,dialogue,CampaignCatalog.Load(),out int xp) && xp==0,"Реплика "+level);
            Check(!state.pending.ContainsKey(level) && next.Interactable(world,actor,room),"Верхняя дверь "+level+" "+actor.Position);
            InteriorTravelChecks.CheckPointer(world,next,actor,points);
            if(core==null)return;

            // Fall through the beam between the two solid ledges, then walk into the closed field.
            TravelRules.Apply(actor,level,room,back);
            var terminal=root.Objects.Single(FactorySecurity.DirectFieldTerminal);
            var barrier=FactorySecurity.DirectField(root,terminal);
            var field=world.FindDoor(barrier.Id);
            var security=FactoryContentSources.Security(world,level);
            var panel=security.Panel(terminal.Id);
            Check(field!=null && field.Blocks && !field.CanInteract && field.integrity==null &&
                panel?.OpenTerminal==true && !panel.RequiresHold && panel.kind==PanelKind.Data,"Поле "+barrier.Id);
            for(int i=0;i<720;i++)
            {
                bool drop=actor.x>=area.Position.x-4 && actor.x<area.Position.x && actor.y>barrier.Position.y+.5f;
                motion.Step(actor,drop?Vector2.down:Vector2.right,drop && i%10==0,1f/60);
            }
            Check(actor.x<field.Bounds.xMin && actor.x>=terminal.Position.x && !core.Interactable(world,actor,room),
                $"Проход через закрытое поле {field.id} у {field.Bounds}, игрок {actor.Position}");
            for(int i=0;i<120 && !panel.Available(world,actor,room);i++)motion.Step(actor,Vector2.left,false,1f/60);
            Check(panel.Available(world,actor,room) && security.AttemptPanel(world,panel,new PanelState(),actor,new System.Random(104))==
                FactoryPanel.Result.Success,"Доступ к терминалу "+panel.id+" из "+actor.Position);
            security.ReadData(world,actor,panel.id);
            Check(field.open && !field.Blocks && !panel.Available(world,actor,room),"Открытие "+field.id);
            room=Physics(world,level);
            motion=new MovementController(room);
            motion.PositionRecovered+=a=>throw new InvalidOperationException("Выталкивание после терминала "+a.Position);
            for(int i=0;i<300 && !core.Interactable(world,actor,room);i++)motion.Step(actor,Vector2.right,false,1f/60);
            Check(actor.x>field.Bounds.xMax && core.Interactable(world,actor,room),"Нет прохода к ядру "+level+" "+actor.Position);
            InteriorTravelChecks.CheckPointer(world,core,actor,points);
            Check(TravelRules.Rejection(actor,level,"core",actor.generation,actor.lifecycleSequence,false,core,world)==null &&
                TravelRules.Rejection(actor,level,"core",actor.generation,actor.lifecycleSequence,true,core,world)==TravelNotice.Paused,
                "Переход к ядру "+level);
        }

        static void PreviousLayout()
        {
            var free=NewGameWorld.Create(104);
            string plan=FactoryPreparation.CreateRegion(free,"stable").layout;
            var layout=FactoryLayoutReader.Read(plan,"stable");
            Check(layout.Depth==12 && layout.Cells.Count(c=>c.TrialId!=null)==14,"Прежняя раскладка");
            var campaign=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            campaign.campaign.objectives.Add("storyStable",new(){1,2});
            var catalog=FactoryCatalogAsset.ForLand("stable");
            WorldFactories.Add(campaign,layout,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint).storyLootLimit=4;
            foreach(var world in new[]{free,StateJson.Copy(campaign)})
            {
                try
                {
                    MechanismPersistence.Prepare(world,()=>{});
                    ContainerAppearancePersistence.Prepare(world,()=>{});
                    var main=Install(world,"stable");
                    Check(main.Count(p=>p.kind==TravelPointKind.Lift)==4,"Старые лифты");
                    var gates=main.Where(p=>WorldFactories.IsExitRoom(p.destination)).ToArray();
                    Check(gates.Length==2,"Прежние выходы");
                    foreach(var gate in gates)
                    {
                        var onward=Install(world,gate.destination).Single(p=>p.kind==TravelPointKind.Exit);
                        Check(onward.Available(world) && onward.destination==(world.campaign==null?"hub":"stable:stage:1"),
                            "Прежняя комната "+gate.destination);
                    }
                    if(world.campaign!=null)FactoryPreparation.CreateRegion(world,"stable:stage:1");
                    Check(WorldFactories.Find(world,"stable").layout==plan,"Замена сохранённого участка");
                }
                finally{FactoryContentSources.Clear();}
            }
            Debug.Log("StableStage PASS, прежние 4×12, четыре лифта, две комнаты выхода.");
        }

        internal static void Run()
        {
            PreviousLayout();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            world.campaign.objectives.Add("storyStable",new(){1,2});
            var map=new TravelPoint {kind=TravelPointKind.Map,level="hub",destination="factory:0"};
            try
            {
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                for(int i=0;i<3;i++)
                {
                    string level=WorldFactories.StageLevel("stable",i);
                    Check(!TravelRules.RegionOnMap(world,map,level),"Участок виден до открытия "+level);
                    var record=FactoryPreparation.CreateRegion(world,level);
                    var plan=FactoryLayoutReader.Read(record.layout,level);
                    Check(plan.Width==4 && plan.Depth==6 && plan.Cells.All(c=>c.Band==i && c.Level<=i) &&
                        record.zombieBiome==2 && plan.Cells.Count(c=>c.RoleRequired && c.TrialId!=null)==2,"Раскладка "+level);
                    var main=Install(world,level);
                    var lift=main.Single(p=>p.kind==TravelPointKind.Lift);
                    Check(lift.liftBand==i && LiftAccess.Rank(level)==4,"Лифт "+level);
                    var exits=main.Where(p=>WorldFactories.IsExitRoom(p.destination)).ToArray();
                    Check(exits.Length==2,"Два нижних выхода "+level);
                    foreach(var gate in exits)
                    {
                        var points=Install(world,gate.destination);
                        var back=points.Single(p=>p.id==gate.arrivalPoint && p.arrivalPoint==gate.id);
                        InteriorTravelChecks.CheckRoundTrip(world,gate,back);
                        var next=points.Single(p=>p.destination==WorldFactories.StageLevel("stable",i+1));
                        var core=points.SingleOrDefault(p=>p.destination=="core");
                        Check((core==null)==(i==0) && !points.Any(p=>p.destination=="hub") && next.Available(world),
                            "Направления "+gate.destination);
                        Walk(world,back,next,core,points);
                    }
                    var copy=StateJson.Copy(world);
                    Check(TravelRules.RegionOnMap(copy,map,level) && WorldFactories.Find(copy,level).layout==record.layout &&
                        !TravelRules.RegionOnMap(copy,map,WorldFactories.StageLevel("stable",i+1)),"Загрузка "+level);
                    FactoryContentSources.Clear();
                    world=copy;
                    if(i>0)foreach(var gate in exits)
                    {
                        Install(world,gate.destination);
                        var root=FactoryContentSources.Require(world,gate.destination).GetComponent<FactoryLevelRoot>();
                        var terminal=root.Objects.Single(FactorySecurity.DirectFieldTerminal);
                        Check(world.FindDoor(FactorySecurity.DirectField(root,terminal).Id).open &&
                            FactorySecurity.Disabled(world,terminal.Id),"Сброшено поле "+gate.destination);
                    }
                    Debug.Log($"StableStage PASS {level}, выходов {exits.Length}, к ядру {i>0}.");
                }
            }
            finally{FactoryContentSources.Clear();}
        }
    }
}
