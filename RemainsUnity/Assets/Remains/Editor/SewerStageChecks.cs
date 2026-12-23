using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Persistence;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class SewerStageChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Канализация. "+detail);
        }

        static RoomContentBatch Install(WorldState world,string level)
        {
            LevelTimeMigration.Prepare(world,new[]{level});
            FactoryContentSources.Prepare(world,level);
            var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
            RoomContentInstaller.Apply(world,batch);
            return batch;
        }

        // Start both branches from the real door. Do not put the visitor inside an exit.
        static void Walk(WorldState world,ActorState visitor,TravelPoint back,TravelPoint exit,TravelPoint[] points,bool climb)
        {
            var room=TravelLanding.Preview(world,back.level,RoomLayout.Load(back.level,world));
            var actor=visitor.Copy();
            TravelRules.Apply(actor,back.level,room,back);
            var motion=new MovementController(room);
            motion.PositionRecovered+=a=>throw new InvalidOperationException("Выталкивание в "+a.level+" "+a.Position);
            float x=climb?LadderMotion.Axis(room.ladders.Single()):exit.Bounds.center.x;
            bool attached=false;
            for(int i=0;i<960;i++)
            {
                float dx=x-actor.x;
                var input=Mathf.Abs(dx)>.16f && !attached?new Vector2(Mathf.Sign(dx),0):climb?Vector2.up:Vector2.down;
                motion.Step(actor,input,input.y<0 && i%10==0,1f/60);
                attached|=actor.climbing;
                if((!climb || attached) && exit.Interactable(world,actor,room))
                {
                    InteriorTravelChecks.CheckPointer(world,exit,actor,points);
                    return;
                }
            }
            throw new InvalidOperationException($"Нет пути к {exit.id}, цель {exit.Bounds}, X={x}, конец {actor.Position}, лестница {attached}");
        }

        static void Route(WorldState world,TravelPoint gate,ActorState actor,bool story)
        {
            string level=gate.destination;
            var points=Install(world,level).travelPoints;
            var back=points.Single(p=>p.id==gate.arrivalPoint && p.arrivalPoint==gate.id && p.destination==gate.level);
            InteriorTravelChecks.CheckRoundTrip(world,gate,back);
            actor.level=level;
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var exits=points.Where(p=>p.kind==TravelPointKind.Exit).ToArray();
            Check(exits.Length==(story?2:1),"Число выходов "+level);
            foreach(var exit in exits)
            {
                actor.Position=exit.Bounds.center;
                InteriorTravelChecks.CheckPointer(world,exit,actor,points);
                string Reject(bool paused)=>TravelRules.Rejection(actor,level,exit.destination,actor.generation,
                    actor.lifecycleSequence,paused,exit,world);
                Check(Reject(false)==null && Reject(true)==TravelNotice.Paused,"Пауза "+exit.id);
                actor.Position+=Vector2.left*10;
                Check(exit.Rejection(actor)!=null,"Переход издалека "+exit.id);
            }
            if(!story)
            {
                Check(exits.Single().destination==WorldFactories.Stable,"Прямой путь в Стойло");
                return;
            }
            var next=exits.Single(p=>p.destination==WorldFactories.StageLevel("sewer",WorldFactories.Stage(gate.level)+1));
            Check(next.id.EndsWith(":8LZc2lAtcUXqO9z8",StringComparison.Ordinal),"Маркер Exit "+next.id);
            Check(!exits.Any(p=>p.destination=="stable"),"Пропущен терминал Фолс Спрингс");
            var trigger=root.Objects.Single(p=>p.Source.Id=="trig_sewerNextLevel");
            actor.Position=trigger.Position;
            var state=world.campaign;
            if(!state.conversations.Contains("sewerNextLevel"))
            {
                var other=StateJson.Copy(world);
                other.campaign.pending.Add(level=="sewer:exit:7,0"?"sewer:exit:7,1":"sewer:exit:7,0","sewerNextLevel");
                Check(!FactoryContentSources.EnterCampaignArea(other,actor) && other.campaign.pending.Count==1,
                    "Два одновременных запуска реплики");
                Check(FactoryContentSources.EnterCampaignArea(world,actor) &&
                    CampaignProgress.Finish(state,level,"sewerNextLevel",CampaignCatalog.Load(),out int xp) && xp==0,
                    "Реплика на первом выходе "+level);
            }
            Check(!FactoryContentSources.EnterCampaignArea(world,actor),"Повтор реплики "+level);
            var up=exits.Single(p=>p.destination=="raiders");
            Walk(world,actor,back,next,points,false);
            Walk(world,actor,back,up,points,true);
            var target=CampaignReturns.Arrival(world,actor,up,"raiders",Array.Empty<TravelPoint>());
            Check(target.id=="raiders:2,2:43W6B4YvaZlu5OZ3","Прибытие "+target.id);
            var room=TravelLanding.Preview(world,"raiders",RoomLayout.Load("raiders",world));
            Check(TravelPoint.LandingRejection(room,Anatomy.Movement(actor),target)==null,"Опора "+target.Arrival);
        }

        static void InspectCamp(WorldState world,ActorState guest)
        {
            string level=guest.level;
            var state=world.campaign;
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var entrance=CampaignAreas.AreaBounds(root.Objects.Single(p=>p.Source.Code=="EVpHus1UkObuXgfj"));
            var panel=FactoryContentSources.Security(world,level).Panels.Single(p=>p.Dialogue==CampaignSearch.CampInspection);
            var room=RoomLayout.Load(level,world);
            var before=guest.Position;
            guest.Position=panel.area.center;
            Check(!panel.Available(world,guest,room),"Осмотр до обнаружения лагеря");
            guest.Position=entrance.center;
            Check(FactoryContentSources.EnterCampaignArea(world,guest) &&
                CampaignProgress.Pending(state,level)==CampaignSearch.CampArrival &&
                !FactoryContentSources.EnterCampaignArea(world,guest),"Обнаружение лагеря "+level);
            var catalog=CampaignCatalog.Load();
            Check(CampaignProgress.Finish(state,level,CampaignSearch.CampArrival,catalog,out int xp) && xp==0 &&
                !state.Done(CampaignSearch.Quest,2) && !FactoryContentSources.EnterCampaignArea(world,guest),"Появление цели осмотра");
            guest.Position=panel.area.center;
            Check(panel.Available(world,guest,room) && !panel.AcceptsDuration(guest,1.99) && panel.AcceptsDuration(guest,2) &&
                panel.BeginConversation(world,guest,room) && !panel.BeginConversation(world,guest,room),"Время и повтор осмотра");
            var copy=StateJson.Copy(world);
            Check(CampaignProgress.Finish(copy.campaign,level,CampaignSearch.CampInspection,catalog,out xp) &&
                xp==0 && !copy.campaign.Done(CampaignSearch.Quest,2),"Загрузка во время осмотра");
            Check(CampaignProgress.Finish(state,level,CampaignSearch.CampInspection,catalog,out xp) &&
                xp==0 && !state.Done(CampaignSearch.Quest,2) && !panel.Available(world,guest,room),"Осмотр до дневника");
            guest.Position=before;
        }

        static void Diary(WorldState world,string level)
        {
            Install(world,level);
            var progress=world.trials[level];
            string id=level+":0,0:campF1";
            var chest=world.containers.Single(c=>c.id==id);
            Check(progress.id=="camp" && progress.remaining.ContainsKey(id) && !progress.completed,"Цель лагеря "+id);
            var diary=chest.items.Single(i=>i.definition==ProgressionCatalog.Diary);
            world.campaign.objectives.TryAdd(CampaignSearch.Quest,new());
            ActorState Visitor(string owner)=>new() {id="visitor-"+owner,owner=owner,player=true,connected=true,
                level=level,Position=chest.Position,health=100,anatomy="pony",progression=new CharacterProgression()};
            var guest=Visitor("guest");
            var host=Visitor("host");
            world.actors.Add(host);
            world.actors.Add(guest);
            InspectCamp(world,guest);
            if(LockSkillRules.IsLocked(chest))TrialInteractionChecks.ModelUnlock(chest,guest);
            Check(ContainerInspectionRules.Apply(world,guest,new ContainerInspectionContext(world,guest,chest),
                false,null,null,out string reason)==ContainerInspectChange.Changed && progress.completed,
                $"Осмотр лагеря {id}, {reason}");
            WorldChanges.Track(world);
            var sender=new WorldTickComposer();
            sender.Next(world,part=>WorldChanges.IsMarked(world,part));
            var receiver=new WorldTickReceiver();
            receiver.Reset(StateJson.Copy(world),sender.Seq);
            var inventory=new SharedInventory(world);
            Check(inventory.PrepareClaim("guest-diary",id,diary.id,guest,out reason) &&
                !inventory.PrepareClaim("host-diary",id,diary.id,host) && world.campaign.evidence==null,
                $"Резерв дневника {id}, {reason}");
            // An acknowledged reservation survives travel and recovery on the next host.
            guest.level="hub";
            guest.revision++;
            var tick=sender.Next(world,part=>WorldChanges.IsMarked(world,part));
            Check(tick!=null && sender.LastUnmarked==0,"Потерян резерв в обновлении "+id);
            tick.recovery=WorldTickLists.Template(world);
            WorldTick accepted=null;
            WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,part=>
            {
                if(receiver.Receive(part,out var received)==WorldTickReceiver.Result.Applied)accepted=received;
            });
            Check(accepted?.seq==tick.seq && receiver.Canonical.Find(guest.id).level=="hub" &&
                receiver.Canonical.campaign.conversations.Contains(CampaignSearch.CampArrival) &&
                receiver.Canonical.campaign.conversations.Contains(CampaignSearch.CampInspection) &&
                receiver.Canonical.pendingGrants.Single().clueLevel==level,"Резерв у гостя "+id);
            string snapshot=receiver.Texts.Composition(accepted.recovery).Json;
            Check(snapshot==StateJson.ToJson(world),"Копия гостя перед выдачей "+id);
            var restored=StateJson.FromJson<WorldState>(snapshot);
            var grant=restored.pendingGrants.Single();
            Check(grant.clueLevel==level,"Не сохранено место получения дневника "+id);
            world.pendingGrants.Single().clueLevel=null;
            var legacy=StateJson.Copy(world);
            new SharedInventory(legacy).CommitGrant(legacy.pendingGrants.Single());
            Check(CampaignSearch.Pending(legacy.campaign,level)=="velvetDial6","Старый резерв дневника "+id);
            inventory=new SharedInventory(restored);
            inventory.CommitGrant(grant);
            inventory.CommitGrant(grant);
            var state=restored.campaign;
            state.Validate();
            const string line="velvetDial6";
            Check(InventoryJournal.Count(restored.Find(guest.id),ProgressionCatalog.Diary)==1 &&
                InventoryJournal.Count(restored.Find(host.id),ProgressionCatalog.Diary)==0 &&
                restored.pendingGrants.Count==0 && restored.trials[level].completed,"Выдача дневника "+id);
            Check(state.evidence!=null && state.evidence.TryGetValue(line,out string source) && source==level && CampaignProgress.Pending(state,level)==line &&
                CampaignProgress.Pending(state,"hub")==line,"Нет улики после смены локации "+id);
            var catalog=CampaignCatalog.Load();
            Check(CampaignProgress.Finish(state,"hub",line,catalog,out int bonus) && bonus==5000 &&
                state.Done(CampaignSearch.Quest,2) && !CampaignProgress.Finish(state,level,line,catalog,out bonus) &&
                bonus==0 && state.evidence.Count==0,"Зачёт дневника "+id);
            state.Validate();
            Debug.Log($"SewerDiary PASS {id}, резерв в сетевой копии, выдача в хабе, этап 2, 5000 опыта.");
        }

        static void OldSewer()
        {
            // Previous campaigns used the same saved horizontal bands as free play.
            var legacy=NewGameWorld.Create(104);
            string plan=FactoryPreparation.CreateRegion(legacy,"sewer").layout;
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            var catalog=FactoryCatalogAsset.ForLand("sewer");
            var record=WorldFactories.Add(world,FactoryLayoutReader.Read(plan,"sewer"),
                FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
            record.storyLootLimit=4;
            world=StateJson.Copy(world);
            try
            {
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                Install(world,"sewer");
                var factory=FactoryContentSources.Require(world,"sewer").GetComponent<FactoryLevelRoot>();
                var group=FactoryRandomEncounters.Plan(factory).Where(p=>p.Unit=="fish")
                    .Select(p=>world.Find("sewer:"+p.LocalId)).ToArray();
                Check(group.Length==54 && group.All(f=>factory.Prepared.Physics.WaterAt(f.Position,
                    Anatomy.Movement(f).height)==WaterDepth.Swimming),"Прежнее распределение рыб");
                FactoryPreparation.CreateRegion(world,"sewer:stage:1");
                Check(WorldFactories.Find(world,"sewer").layout==plan,"Перезапись старого участка");
                Debug.Log("SewerLegacy PASS, 54 подводные точки, сохранена исходная раскладка.");
            }
            finally{FactoryContentSources.Clear();}
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            OldSewer();
            foreach(bool story in new[]{false,true})
            {
                var world=NewGameWorld.Create(104,story?WorldMode.StorySkipIntro:WorldMode.FreePlay);
                var actor=new ActorState {id="visitor",player=true,connected=true,anatomy="pony",health=100,
                    progression=new CharacterProgression()};
                var map=new TravelPoint {kind=TravelPointKind.Map,level="hub",destination="factory:0"};
                try
                {
                    MechanismPersistence.Prepare(world,()=>{});
                    ContainerAppearancePersistence.Prepare(world,()=>{});
                    if(story)
                    {
                        FactoryPreparation.CreateRegion(world,"raiders");
                        var falls=Install(world,"raiders");
                        actor.level="hub";
                        Check(CampaignReturns.Arrival(world,actor,map,"raiders",falls.travelPoints)==null,"Вход с карты");
                    }
                    bool diaryChecked=false;
                    for(int i=0;i<(story?3:1);i++)
                    {
                        string level=WorldFactories.StageLevel("sewer",i);
                        Check(!TravelRules.RegionOnMap(world,map,level),"Неоткрытый участок "+level);
                        var saved=FactoryPreparation.CreateRegion(world,level);
                        var plan=FactoryLayoutReader.Read(saved.layout,level);
                        Check(plan.Index==i && (!story || plan.Cells.All(c=>c.Band==i)) && plan.WaterEncounters &&
                            saved.zombieBiome==(story?1:0),"Параметры "+level);
                        var main=Install(world,level);
                        var room=RoomLayout.Load(level,world);
                        Check(TravelPoint.LandingRejection(TravelLanding.Preview(world,level,room,main),
                            Anatomy.Movement(actor),null)==null,"Вход "+level);
                        var gates=main.travelPoints.Where(p=>WorldFactories.IsExitRoom(p.destination)).ToArray();
                        Check(gates.Length==3,"Три выхода "+level);
                        foreach(var gate in gates)Route(world,gate,actor,story);
                        var copy=StateJson.Copy(world);
                        Check(TravelRules.RegionOnMap(copy,map,level) && WorldFactories.Find(copy,level).layout==saved.layout &&
                            !TravelRules.RegionOnMap(copy,map,WorldFactories.StageLevel("sewer",i+1)),"Загрузка "+level);
                        if(story)
                        {
                            foreach(var door in main.travelPoints.Where(p=>p.trialId=="camp"))
                            {
                                Diary(StateJson.Copy(world),door.destination);
                                diaryChecked=true;
                            }
                            copy.campaign.objectives.TryAdd(CampaignSearch.Quest,new());
                            CampaignSearch.Collect(copy.campaign,level+":trial:1,2","campF1","item:diary");
                            copy.campaign.Validate();
                            Check(copy.campaign.evidence?["velvetDial6"]==level+":trial:1,2","Дневник "+level);
                        }
                        Debug.Log($"SewerStage PASS {level}, сюжет={story}, выходов {gates.Length}, испытаний {plan.Cells.Count(c=>c.TrialId!=null)}.");
                    }
                    if(story)Check(diaryChecked,"Нет входа в лагерь с дневником");
                }
                finally{FactoryContentSources.Clear();}
            }
        }
    }
}
