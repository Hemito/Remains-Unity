using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignTrialChecks
    {
        public static void Run()
        {
            var rules=RoomTrialCatalog.Load();
            var seed=NewGameWorld.Create(104,WorldMode.OriginalStory);
            Anatomy.Load();WeaponCatalog.Load();
            MechanismPersistence.Prepare(seed,()=>{});
            ContainerAppearancePersistence.Prepare(seed,()=>{});
            SewerStageChecks.Run();
            StableStageChecks.Run();
            CampaignLevelAdviceChecks.Run();
            foreach(var land in new[]{"mane","canter","encl"})
            {
                var catalog=FactoryCatalogAsset.ForLand(land);
                var (width,depth)=WorldFactories.Dimensions(land);
                var templates=catalog.Templates.Values.ToList();
                for(ulong number=104;number<116;number++)
                {
                    var generated=FactoryLayoutGenerator.Generate(templates,land,number,0,width,depth);
                    rules.Prepare(generated);
                    if(!generated.Cells.Any(c=>c.TrialId!=null) || generated.Cells.Any(c=>c.TrialId!=null && c.Start))
                        throw new InvalidOperationException($"Испытание на входе или нет испытаний {land}/{number}");
                }
                var store=FactoryPreparation.CreateRegion(seed,land);
                var layout=FactoryLayoutReader.Read(store.layout,land);
                rules.Prepare(layout);
                var doors=layout.Cells.Where(c=>c.TrialId!=null).ToArray();
                var expected=rules.Trials.Where(t=>t.land==land && t.band==0 && RoomTrialCatalog.CanAssign(t)).ToArray();
                int slots=layout.Cells.Count(c=>c.Role==FactoryCellRole.Trial && !string.IsNullOrEmpty(c.RolePoint));
                var firstVisit=expected.Select(t=>t.id).ToHashSet();
                var missing=rules.Trials.Where(t=>t.land==land && RoomTrialCatalog.CanAssign(t)).Select(t=>t.id).ToHashSet();
                if(layout.Write()!=store.layout || doors.Length==0 || doors.Length!=Math.Min(slots,expected.Length) ||
                    doors.Any(c=>!firstVisit.Remove(c.TrialId)))
                    throw new InvalidOperationException($"Неверные входы в испытания {land}, мест {slots}, входов {doors.Length}, вариантов {expected.Length}");
                FactoryContentSources.Prepare(seed,land);
                var source=FactoryContentSources.Require(seed,land);
                if(land=="mane")
                {
                    var physicsAtEntry=source.CreateLayout();
                    var visitor=new ActorState{id="water-check",level=land,x=physicsAtEntry.spawnX,y=physicsAtEntry.spawnY,health=100};
                    if(physicsAtEntry.waterDamageAt==null ||
                        new WaterContact().Advance(physicsAtEntry,visitor,WaterDepth.Swimming,1).ticks!=0)
                        throw new InvalidOperationException("Урон обычной воды "+land);
                }
                var points=RoomTravelPointAuthoring.ReadAll(source,land);
                foreach(var gate in doors)
                {
                    string level=RoomTrialCatalog.Level(land,gate);
                    if(!points.Any(p=>p.destination==level && p.trialId==gate.TrialId))
                        throw new InvalidOperationException("Нет перехода "+level);
                    CheckRoom(StateJson.Copy(seed),level,rules.Require(gate.TrialId));
                    missing.Remove(gate.TrialId);
                }
                for(int stage=1;stage<=2;stage++)
                {
                    var next=FactoryPreparation.CreateRegion(seed,WorldFactories.StageLevel(land,stage));
                    var saved=StateJson.Copy(seed);
                    var plan=WorldFactories.Require(saved,next.level,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
                    if(plan.Index!=stage || plan.Cells.Any(c=>c.Band!=stage) || plan.Write()!=next.layout)
                        throw new InvalidOperationException("Не сохранён участок "+next.level);
                    FactoryContentSources.Prepare(saved,next.level);
                    var region=FactoryContentSources.Require(saved,next.level);
                    var physics=region.GetComponent<FactoryLevelRoot>().Prepared.Physics;
                    var blocked=FactoryArrival.Rejection(physics,Anatomy.Movement("pony"),new Vector2(physics.spawnX,physics.spawnY));
                    if(blocked!=null)throw new InvalidOperationException(blocked);
                    var entries=RoomTravelPointAuthoring.ReadAll(region,next.level);
                    var exit=entries.First(p=>WorldFactories.IsExitRoom(p.destination)).destination;
                    FactoryContentSources.Prepare(saved,exit);
                    var choices=RoomTravelPointAuthoring.ReadAll(FactoryContentSources.Require(saved,exit),exit);
                    if(choices.Count(p=>p.kind==TravelPointKind.Exit && CampaignRoute.IsPassage(p))!=2 ||
                        !choices.Any(p=>p.destination==WorldFactories.StoryPassage(next.level)) ||
                        !choices.Any(p=>p.destination==WorldFactories.NextRegion(next.level)))
                        throw new InvalidOperationException("Неверная развилка "+exit);
                    foreach(var gate in plan.Cells.Where(c=>c.TrialId!=null))
                    {
                        string level=RoomTrialCatalog.Level(next.level,gate);
                        if(!entries.Any(p=>p.destination==level))throw new InvalidOperationException("Нет входа "+level);
                        CheckRoom(StateJson.Copy(saved),level,rules.Require(gate.TrialId));
                        missing.Remove(gate.TrialId);
                    }
                    Debug.Log("Stage PASS "+next.level);
                }
                FactoryContentSources.Clear();
                // There may be fewer entrances than rooms. Cover the rest via real assignments on other seeds.
                for(int number=105;number<116 && missing.Count>0;number++)
                {
                    var other=NewGameWorld.Create(number,WorldMode.OriginalStory);
                    MechanismPersistence.Prepare(other,()=>{});
                    ContainerAppearancePersistence.Prepare(other,()=>{});
                    for(int stage=0;stage<=2 && missing.Count>0;stage++)
                    {
                        string parent=stage==0?land:WorldFactories.StageLevel(land,stage);
                        var otherLayout=FactoryLayoutReader.Read(FactoryPreparation.CreateRegion(other,parent).layout,land);
                        foreach(var gate in otherLayout.Cells.Where(c=>c.TrialId!=null && missing.Contains(c.TrialId)))
                        {
                            FactoryContentSources.Prepare(other,parent);
                            string level=RoomTrialCatalog.Level(parent,gate);
                            if(!RoomTravelPointAuthoring.ReadAll(FactoryContentSources.Require(other,parent),parent)
                                .Any(p=>p.destination==level && p.trialId==gate.TrialId))
                                throw new InvalidOperationException("Нет перехода "+level);
                            CheckRoom(StateJson.Copy(other),level,rules.Require(gate.TrialId));
                            missing.Remove(gate.TrialId);
                            Debug.Log($"Дополнительный вход {gate.TrialId}, {parent}, seed {number}.");
                        }
                    }
                    FactoryContentSources.Clear();
                }
                if(missing.Count>0)throw new InvalidOperationException("Нет испытаний на 12 картах "+string.Join(",",missing));
            }
        }

        static void CheckHydroponics(WorldState world,string level,FactoryLevelRoot root,string key)
        {
            var actor=new ActorState{id="scribe-test",player=true,connected=true,level=level,health=100,
                progression=new CharacterProgression()};
            var catalog=CampaignCatalog.Load();
            var state=world.campaign;
            var trigger=root.Objects.Single(p=>p.Source.Id=="JZhM4ywdpZiyZb23");
            actor.x=trigger.Position.x;actor.y=trigger.Position.y;
            if(!FactoryContentSources.EnterCampaignArea(world,actor) || !state.Done(Hydroponics.Id,1) ||
                Hydroponics.Visible(state,Hydroponics.Id) || Hydroponics.CanReport(state))
                throw new InvalidOperationException("Вход в офис до получения задания");
            var terminal=FactoryContentSources.Security(world,level);
            var panel=terminal.Panel(key);
            actor.x=panel.area.center.x;actor.y=panel.area.yMin;
            if(!panel.OpenTerminal || panel.RequiresHold || panel.Alarm!=null || !panel.Available(world,actor,root.Prepared.Physics) ||
                terminal.AttemptPanel(world,panel,new PanelState(),actor,null)!=FactoryPanel.Result.Success)
                throw new InvalidOperationException("Нет доступа к терминалу Стойл-Тек");
            terminal.ReadData(world,actor,key);
            if(!CampaignProgress.Finish(state,level,Hydroponics.Download,catalog,out _) || Hydroponics.CanReport(state))
                throw new InvalidOperationException("Скачивание до разговора со СтилХувзом");
            var save=StateJson.Copy(world);
            FactoryPreparation.CreateRegion(save,"src");
            FactoryContentSources.Prepare(save,"src");
            var room=FactoryContentSources.Require(save,"src").GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var panels=FactoryContentSources.Security(save,"src").Panels;
            var receipt=panels.Single(p=>p.Dialogue==Hydroponics.Report);
            actor.level="src";
            actor.x=receipt.area.center.x;actor.y=receipt.area.yMin;
            if(receipt.Available(save,actor,room) || CampaignCast.Portrait("vendor_sr")?.sprite==null)
                throw new InvalidOperationException("Проверка писца Амаранты");
            foreach(string dialogue in new[]{Hydroponics.Offer,Hydroponics.Report})
            {
                var point=panels.Single(p=>p.Dialogue==dialogue);
                actor.x=point.area.center.x;actor.y=point.area.yMin;
                if(!point.BeginConversation(save,actor,room) ||
                    !CampaignProgress.Finish(save.campaign,"src",dialogue,catalog,out _) ||
                    CampaignProgress.Finish(save.campaign,"src",dialogue,catalog,out _))
                    throw new InvalidOperationException("Сдача задания "+dialogue);
            }
            Hydroponics.Grant(actor,catalog);
            var done=StateJson.Copy(save).campaign;
            done.Validate();
            if(!done.completed.Contains(Hydroponics.Id) || done.reputation!=2 || receipt.Available(save,actor,room))
                throw new InvalidOperationException("Повторная выдача наград за гидропонику");
            foreach(var (id,count) in new[]{("money",1000),("p50mg_1",40),("gren40_8",20),("crystal_6",120)})
                if(actor.inventory.Where(i=>i.definition=="item:"+id).Sum(i=>i.count)!=count)
                    throw new InvalidOperationException("Неверная награда "+id);
        }

        static void CheckRoom(WorldState world,string level,RoomTrial trial)
        {
            FactoryContentSources.Prepare(world,level);
            var room=FactoryContentSources.Require(world,level);
            var root=room.GetComponent<FactoryLevelRoot>();
            var physics=root.Prepared.Physics;
            var reason=FactoryArrival.Rejection(physics,Anatomy.Movement("pony"),new Vector2(physics.spawnX,physics.spawnY));
            if(reason!=null)throw new InvalidOperationException(trial.id+" "+reason);
            var batch=RoomContentBatch.Read(room,level);
            if(trial.id=="podval")CellarKeyChecks.Check(world,level,batch);
            if(trial.id is "podval" or "away")
                CampaignTrapChecks.Run(world,batch.hazards,physics,trial.id=="podval"?2:3);
            RoomContentInstaller.Apply(world,batch);
            if(trial.id is "podval" or "jump")
            {
                var slimes=world.actors.Where(a=>a.level==level && a.actorType=="pinkslime").ToArray();
                if(slimes.Length!=(trial.id=="podval"?3:4) || slimes.Any(a=>a.down || ConcealedSlime.Stationary(a) ||
                    a.inventory.Count>1 || a.inventory.Any(i=>i.definition!="item:pinkslime" || i.count!=1) ||
                    !root.Objects.Any(p=>p.Id==a.id && (p.Position-a.Position).sqrMagnitude<.000001f)))
                    throw new InvalidOperationException($"Неверная расстановка или добыча розовой слизи в {trial.id}.");
            }
            var state=world.trials[level];
            if(state.id!=trial.id || state.completed || state.remaining.Count!=trial.targets.Length)
                throw new InvalidOperationException("Неверный старт "+trial.id);
            TrialDoorChecks.Check(world,level,trial);
            NamedOpponentChecks.CheckRoom(world,root);
            if(trial.id=="biblio")LibraryChecks.Run(world,root);
            if(trial.id=="slavers")RubanokChecks.Run(world,level,physics);
            if(trial.id==GriffonSupport.Trial)GriffonChecks.Gravity(StateJson.Copy(world),level,root);
            if(trial.id=="griff")GriffonChecks.Trial(world,level);
            if(trial.id=="hounds")HellhoundChecks.Trial(world,level);
            if(trial.id=="buttons7")TrialTargetChecks.Run(world,level,physics);
            if(trial.id=="zaput")PsychicEffectChecks.Run(world,level,physics);
            if(trial.id=="talisman")AlicornFieldChecks.Run(world,level);
            if(trial.id=="sphera")DarkSphereChecks.Run(world,level,root);
            if(trial.id==AwaySafe.Trial)AwaySafeChecks.Run(world,level,root);
            if(trial.id==HiddenSafe.Trial)HiddenSafeChecks.Run(world,level,root);
            TrialRewardChecks.Check(world,level,trial);
            if(trial.waves.Length>0)
            {
                RegionChecks.CheckInstalledWaves(world,level);
                Debug.Log("CampaignTrialChecks PASS "+trial.id);
                return;
            }
            foreach(var target in trial.targets)
            {
                string key=level+":0,0:"+target.id;
                if(trial.id==AwaySafe.Trial)continue; // Already inspected via the real container operation.
                if(trial.id=="sttech")CheckHydroponics(world,level,root,key);
                else if(target.type=="remains:obj:knop2")
                {
                    var button=world.mechanismButtons.Single(b=>b.id==key);
                    if(button.trial?.objective!=true || !button.trial.Accepts("bullet") || button.trial.duration<=0)
                        throw new InvalidOperationException("Нет мишени "+key);
                    if(target==trial.targets[0])
                    {
                        TrialSwitch.Press(world,button,1);
                        if(!TrialSwitch.Expire(world,button,1+button.trial.duration) || !state.remaining.ContainsKey(key))
                            throw new InvalidOperationException("Не восстановлена мишень "+key);
                    }
                    TrialSwitch.Press(world,button,20);
                }
                else if(trial.id=="bloatking")BloatTrialChecks.Family(world,level,key);
                else if(target.kind=="unit")
                {
                    var actor=world.Find(key);
                    if(actor==null || actor.down || TrialProgress.RecordDefeat(world,actor,0))
                        throw new InvalidOperationException("Неактивная цель "+key);
                    actor.down=true;
                    actor.health=0;
                    if(!TrialProgress.RecordDefeat(world,actor,1) || TrialProgress.RecordDefeat(world,actor,2))
                        throw new InvalidOperationException("Неверный зачёт противника "+key);
                }
                else if(target.kind=="box")
                {
                    var box=world.containers.Single(b=>b.id==key);
                    if(box.trialSealed || !TrialProgress.Record(world,level,key,"box"))
                        throw new InvalidOperationException("Не засчитан контейнер "+key);
                }
                else throw new InvalidOperationException("Нет проверки для "+key);
            }
            if(!state.completed || !TravelPoint.FinishOpen(StateJson.Copy(world),level))
                throw new InvalidOperationException("Нет выхода после загрузки "+trial.id);
            Debug.Log("CampaignTrialChecks PASS "+trial.id);
        }
    }
}
