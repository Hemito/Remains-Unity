using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Serialization;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace Remains.Editor
{
    public static class CampaignChecks
    {
        private static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Кампания, проверка не пройдена. "+context);
        }
        private static void CheckCast(FactoryLevelRoot root)
        {
            var zebras=root.Objects.Where(p=>p.Source.Type==CampaignCast.ZebraType).ToArray();
            if(root.Prepared.Level==ZebraEncounter.Road || root.Prepared.Level==ZebraEncounter.Village)
                Check(zebras.Length==(root.Prepared.Level==ZebraEncounter.Road?5:6),"Число зебр "+root.Prepared.Level);
            foreach(var point in zebras)
            {
                var model=CampaignCast.Zebra(point);
                Check(model.sharedMaterial.shader.name=="Remains/WorldLit" && model.sprite.bounds.size.y is >1.8f and <2.2f,
                    "Материал или рост зебры "+point.Id);
            }
            foreach(var point in root.Objects.Where(p=>p.Source.Type=="remains:obj:npc"))
            {
                string id=point.Source.Params["npc"];
                var portrait=CampaignCast.Portrait(id);
                Check(portrait!=null && portrait.sprite!=null && portrait.sharedMaterial!=null &&
                    portrait.sharedMaterial.shader.name=="Remains/WorldLit" && portrait.sharedMaterial.mainTexture==null &&
                    Mathf.Approximately(portrait.sprite.pixelsPerUnit,150),"Собеседник "+point.Id+" / "+id);
            }
        }
        public static void RunAll()
        {
            CampaignArmorChecks.Run();
            PlantSupplyChecks.Run();
            ZebraEncounterChecks.Run();
            VendorTopicChecks.Run();
            GraveOpeningChecks.Run();
            CampaignShieldChecks.Run();
            ThunderEscortChecks.Run();
            GuidedCourseChecks.Run();
            ActorDeathAudioChecks.CheckCatalog();
            CampaignOrderChecks.Run();
            ReputationChecks.Run();
            HuntChecks.Run();
            CryoChecks.Run();
            CampaignDataChecks.Run();
            AutoDocRepairChecks.Run();
            CampaignPatientChecks.Run();
            PrisonerChecks.Run();
            PreplacedBodyChecks.Run();
            EnclavePostChecks.Run();
            FishChecks.Run();
            PhoenixChecks.Run();
            CampaignReturnChecks.CheckArtwork();
            HiddenCheckpointChecks.Run();
            CampaignTrialChecks.Run();
            CampaignChiefChecks.Run();
            Run();
            CampRoomChecks.Run();
            CampArenaChecks.Run();
            CampaignFurnitureChecks.Run();
            CheckResearch();
            CheckIntro();
            CheckTowerLanding();
            CheckAirspace();
            Debug.Log("CampaignChecks RunAll PASS");
        }
        public static void CheckTowerLanding()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            const string level="mane:stage:1";
            var world=NewGameWorld.Create(2111097785,WorldMode.OriginalStory);
            try
            {
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                FactoryPreparation.CreateRegion(world,"mane");
                FactoryPreparation.CreateRegion(world,level);
                FactoryContentSources.Prepare(world,level);
                var room=FactoryContentSources.Require(world,level);
                var tower=room.GetComponent<FactoryLevelRoot>();
                var marker=FactoryArrival.Require(tower.Prepared,tower.Objects);
                var preview=TravelLanding.Preview(world,level,tower.Prepared.Physics,RoomContentBatch.Read(room,level));
                var hull=Anatomy.Movement("pony");
                Check(marker.Room.Template.Template=="remains:mane:ko-sluzh-pom-2" &&
                    !ActorTerrainMotion.Supported(preview,hull,marker.Position),"Проверка должна начинаться над шахтой");
                var actor=new ActorState {id="visitor",player=true,health=100,level="mane:exit:0,0"};
                Check(TravelPoint.LandingRejection(preview,hull,null)==null,"Отказ входа с крыши в служебное помещение");
                TravelRules.Apply(actor,level,preview);
                Check(Mathf.Approximately(actor.x,marker.Position.x) && Mathf.Approximately(actor.y,7.2f) &&
                    ActorTerrainMotion.Supported(preview,hull,actor.Position),"Неверное дно шахты "+actor.Position);
                Debug.Log($"CampaignChecks tower landing PASS {marker.Id} {marker.Position} -> {actor.Position}");
            }
            finally{FactoryContentSources.Clear();}
        }
        // Drive the avatar through the first three authored rooms at 60 Hz. No placement inside triggers.
        private static ActorState WalkToCheckpoint(WorldState world,ActorState player)
        {
            var walker=player.Copy();
            walker.progression??=new CharacterProgression();
            world.actors.Add(walker);
            try
            {
                using var geometry=new Gameplay.SimulationGeometry(id=>RoomLayout.Load(id,world));
                var players=new[]{walker};
                var room=geometry.InteractionRoom(world,players,"begin");
                Gameplay.MovementController Motion()
                {
                    var controller=new Gameplay.MovementController(room);
                    controller.PositionRecovered+=a=>throw new InvalidOperationException("Выталкивание в обучении "+a.Position);
                    return controller;
                }
                var motion=Motion();
                void Move(Vector2 input,int frames,float untilX=float.PositiveInfinity,bool jump=false,bool drop=false)
                {
                    for(int i=0;i<frames && walker.x<untilX;i++)
                        motion.Step(walker,input,i==0 && jump,1f/60,jumpHeld:jump,dropThrough:drop && i==0);
                }
                Move(Vector2.right,260,16);
                Move(Vector2.right,90,jump:true);
                Move(Vector2.right,200,29.75f);
                Move(Vector2.up,230);
                Check(walker.y>93,"Подъём из первого зала "+walker.Position);
                Move(Vector2.right,120,jump:true);
                Move(new Vector2(1,-1),520,51.45f);
                Move(Vector2.down,115,jump:true,drop:true);
                Check(walker.x>51 && Mathf.Abs(walker.y-84)<.01f,"Спуск за лазом "+walker.Position);
                Move(Vector2.right,200,61.5f);
                Move(Vector2.right,84,jump:true);
                var door=world.doors.Single(d=>d.level=="begin" && d.id.EndsWith(":I4morF6K27PVfkeT",StringComparison.Ordinal));
                Check(DoorOperations.SetOpen(door,walker,door.revision,true,new NearbyDoorAccess(),false,out var reason)
                    ==DoorChange.Changed,"Первая дверь "+walker.Position+" "+reason);
                room=geometry.InteractionRoom(world,players,"begin");
                motion=Motion();
                Move(new Vector2(1,-1),140);
                Move(Vector2.right,760,90);
                CheckStationScene(world,walker);
                Debug.Log("CampaignChecks Walk PASS "+walker.Position);
                return walker;
            }
            finally{world.actors.Remove(walker);}
        }
        static void CheckStationScene(WorldState world,ActorState walker)
        {
            var state=world.campaign;
            var catalog=CampaignCatalog.Load();
            const string line=TutorialStation.Dialogue;
            const string code="RAjyxYOw8qcyS0t0";
            bool Step(double tick)=>FactoryContentSources.EnterCampaignArea(world,walker,levelTime:tick/30d);
            bool Finished()=>CampaignProgress.Finish(state,"begin",line,catalog,out _);
            string Music()=>FactoryContentSources.SceneMusic(world,walker.level,FactoryContentSources.ListenerRoom(world,walker));
            string Current()=>CampaignCheckpoints.Current(state,walker.id,"begin");
            var xp=walker.progression.experience;
            Check(Step(0) && !Step(0) && Music()==null && CampaignProgress.Pending(state,"begin")==null,
                "Подход к контрольной точке "+walker.Position);
            Check(Step(1) && Music()=="music_strange" && CampaignProgress.Pending(state,"begin")==null,
                "Музыка контрольной точки МТН");
            Check(Step(2) && CampaignProgress.Pending(state,"begin")==line && catalog.Length(line)==7,"Начало beginMtn");
            var meeting=CampaignMeeting.Find(state,"begin");
            Check(!Step(61) && TutorialStation.Page(meeting.tick)==0 && !Finished() &&
                Step(62) && TutorialStation.Page(meeting.tick)==1 && !Step(121) &&
                !TutorialStation.Acknowledge(state,walker,5),"Длительность первых двух реплик");
            Check(Step(122) && TutorialStation.Page(meeting.tick)==2 && !Step(300) && Current()==null &&
                !Finished() && !state.objectives.ContainsKey("toExit"),"Ожидание на третьей реплике");
            var guest=walker.Copy();
            guest.id="guest";
            guest.x=-100;
            Check(TutorialStation.Acknowledge(state,walker,10) && !TutorialStation.Acknowledge(state,guest,10) &&
                !FactoryContentSources.EnterCampaignArea(world,guest,levelTime:10) &&
                CampaignCheckpoints.Current(state,guest.id,"begin")==null,"Повтор и удалённый гость");
            Check(Step(300) && Current()==code && walker.progression.experience==xp+300 && !Step(359) && !Finished() &&
                world.FindDoor(CampaignProgress.TutorialDoor).switchLocked,"Станция до открытия двери");
            guest.Position=walker.Position;
            Check(FactoryContentSources.EnterCampaignArea(world,guest,levelTime:11.99) &&
                CampaignCheckpoints.Current(state,guest.id,"begin")==code && guest.progression.experience==xp+300 &&
                !FactoryContentSources.EnterCampaignArea(world,guest,levelTime:11.99),"Гость у станции");
            var saved=StateJson.Copy(state);
            saved.Validate();
            var resumed=CampaignMeeting.Find(saved,"begin");
            Check(resumed.tick==TutorialStation.Activating && !TutorialStation.Advance(resumed,11.99) &&
                TutorialStation.Advance(resumed,12) && Step(360) && TutorialStation.Page(meeting.tick)==3 &&
                !Step(361) && walker.progression.experience==xp+300,"Загрузка во время работы МТН");
            saved.meetings=null;
            Check(CampaignProgress.Finish(saved,"begin",line,catalog,out _),"Старое сохранение с открытым диалогом");
            Debug.Log("CampaignChecks beginMtn PASS, 7 реплик, включение после третьей, гость, загрузка.");
        }

        public static void CheckIntro()
        {
            Anatomy.Load();WeaponCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.OriginalStory);
            var catalog=CampaignCatalog.Load();
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            var actor=new ActorState {id="viewer",player=true,connected=true,health=100};
            Check(CampaignState.EntryLevel(world)=="begin","Старт в технических тоннелях");
            int xp=0;
            try
            {
                foreach(string level in new[]{"begin","surf"})
                {
                    if(level=="surf")FactoryPreparation.CreateRegion(world,level);
                    FactoryContentSources.Prepare(world,level);
                    LampContent.Install(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    var batch=RoomContentBatch.Read(room,level);
                    var layout=RoomLayout.Load(level,world);
                    var preview=TravelLanding.Preview(world,level,layout,batch);
                    Check(TravelPoint.LandingRejection(preview,Anatomy.Movement(actor),null)==null,"Точка входа "+level);
                    RoomContentInstaller.Apply(world,batch);
                    LevelTimeMigration.Prepare(world,new[]{level});
                    TrainingEntryChecks.Run(world,level,layout);
                    TravelRules.Apply(actor,level,layout);
                    var stranded=StateJson.Copy(world);
                    var victim=actor.Copy();
                    var checkpoint=batch.travelPoints.First(p=>p.kind==TravelPointKind.Checkpoint);
                    victim.Position=checkpoint.Arrival;
                    Check(CampaignCheckpoints.Select(stranded,victim,checkpoint,false),"Учебная точка "+level);
                    victim.down=true;victim.health=0;
                    stranded.actors.Add(victim);
                    var map=new TravelPoint {kind=TravelPointKind.Map,level="hub",destination="factory:0"};
                    Check(PartyRules.ResolveDefeat(stranded) && victim.level=="hub" && victim.health==1 &&
                        CampaignProgress.Pending(stranded.campaign,"hub")==null &&
                        TravelRules.RegionOnMap(stranded,map,level) &&
                        CampaignReturns.Arrival(stranded,victim,map,level,batch.travelPoints)==checkpoint &&
                        !TravelRules.RegionOnMap(stranded,map,level=="begin"?"surf":"begin"),
                        "Возврат к обучению после поражения "+level);
                    var exit=batch.travelPoints.Single(t=>t.id==level+":onward");
                    string Rejection()=>TravelRules.Rejection(actor,level,exit.destination,actor.generation,actor.lifecycleSequence,false,exit,world);
                    var landing=actor.Position;
                    actor.Position=exit.Arrival;
                    Check(Rejection()!=null,"Выход до событий "+level);
                    actor.Position=landing;
                    var source=room.GetComponent<FactoryLevelRoot>();
                    CheckCast(source);
                    TrainingEnemyChecks.Run(world,batch.npcs,layout);
                    void Complete(string id,string script=null)
                    {
                        if(script!=null)
                        {
                            actor.Position=source.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string key) && key==script).Position;
                            Check(FactoryContentSources.EnterCampaignArea(world,actor),"Триггер "+script);
                            Check(!FactoryContentSources.EnterCampaignArea(world,actor),"Повтор триггера "+script);
                        }
                        Check(CampaignProgress.Finish(world.campaign,level,id,catalog,out int amount),id);
                        xp+=amount;
                        Check(!CampaignProgress.Finish(world.campaign,level,id,catalog,out _),"Повтор "+id);
                    }
                    if(level=="begin")
                    {
                        TunnelOpeningChecks.Run(world,actor,catalog);
                        var door=world.FindDoor(CampaignProgress.TutorialDoor);
                        Check(door is {switchLocked:true,CanInteract:false,Blocks:true},"Дверь до включения контрольной точки");
                        TunnelChargeChecks.Run(world,actor,source,batch.hazards);
                        ExitLightChecks.CheckLevel(source);
                        GearChecks.Run(world);
                        var walker=WalkToCheckpoint(world,actor);
                        Complete("begDialCP");
                        CampaignProgress.UnlockDoors(world,"begin","begDoor");
                        Check(door.CanInteract && !door.open,"После контрольной точки дверь можно открыть");
                        CampaignTunnelChecks.Run(world,walker,exit);
                        actor.Position=source.Objects.Single(x=>x.Source.Code=="srrGwklIxXAAv9eC").Position;
                        TunnelLessonChecks.Jump(world,actor);
                        actor.Position=source.Objects.Single(x=>x.Source.Code=="Q0DOgcHoPVJu32Hp").Position;
                        Check(FactoryContentSources.TunnelHint(world,actor)=="trLevit","Подсказка двойного прыжка");
                        var visitor=actor.Copy();
                        visitor.level="hub";
                        Check(!CampaignProgress.TeachAirJump(visitor),"Награда за пределами тоннелей");
                        Check(actor.progression.perkPoints==0 &&
                            ProgressionCatalog.Original.AirJumpBaseImpulse(actor.progression)>0 &&
                            !CampaignProgress.TeachAirJump(actor) && actor.progression.perks["levitation"]==1,
                            "Бесплатный двойной прыжок и повторное получение");
                        actor.Position=source.Objects.Single(x=>x.Source.Code=="VN08VNx96n9XqL3S").Position;
                        xp+=TunnelLessonChecks.Exit(world,actor);
                        Complete("storyDial1","beginStory");
                        CheckFirstSpell(StateJson.Copy(world));
                    }
                    else
                    {
                        world.campaign=CampaignSurfaceChecks.Run(world,actor,exit);
                    }
                    actor.Position=exit.Arrival;
                    Check(Rejection()==null,"Выход после событий "+level);
                    var snapshot=RecoverySnapshot.FromWorld(world);
                    Check(RecoverySnapshot.FromReceived(snapshot.Json).Id==snapshot.Id,"Снимок "+level);
                }
                Check(world.campaign.TrainingDestination()==null,"Повторный вход в пройденное обучение");
                Check(xp==5000 && CampaignProgress.Pending(world.campaign,"hub")=="rblDialM","Прибытие в лагерь");
                Debug.Log("CampaignChecks Intro PASS");
            }
            finally{FactoryContentSources.Clear();}
        }
        static void CheckFirstSpell(WorldState world)
        {
            string key=OriginalWeaponIds.Runtime("telebul",0);
            var box=world.containers.Single(c=>c.level=="begin" && c.items.Any(i=>i.definition==key));
            var book=box.items.Single(i=>i.definition==key);
            Check(book is {count:1,weaponState:{rounds:0}},"Состояние заклинания в тоннелях");
            var reader=new ActorState {id="reader",owner="guest",level=box.level,player=true,connected=true,
                health=100,mana=100,weaponInventoryVersion=1,progression=new CharacterProgression(),Position=box.Position};
            world.actors.Add(reader);
            var inventory=new SharedInventory(world);
            Check(inventory.PrepareClaim("learn",box.id,book.id,reader,out var reason),"Подбор заклинания "+reason);
            inventory.CommitGrant(world.pendingGrants.Single(g=>g.transaction=="learn"));
            Check(!inventory.PrepareClaim("duplicate",box.id,book.id,reader),"Повторная выдача книги");
            var copy=StateJson.Copy(world).Find(reader.id);
            Check(WeaponInventory.Select(copy,book.id,out reason) && copy.weapon==key,"Выбор после загрузки "+reason);
            Check(WeaponAmmunition.SpendHostShot(copy,WeaponCatalog.Get(key),out reason) &&
                copy.mana==85 && ManaHealth.Current(copy.progression)==396,"Первый выстрел "+reason);
            Debug.Log("TunnelSpell PASS "+box.id+" "+book.id);
        }

        static void CheckGarages(WorldState world,RoomContentBatch batch,RoomLayout room)
        {
            const string level="garages";
            const string previous="garages:base:factory-generated:creatures-v2";
            var group=world.actors.Where(x=>x.level==level && !x.player).ToArray();
            var scorpion=group.Single(x=>x.actorType.StartsWith("scorp",StringComparison.Ordinal));
            var guards=group.Where(x=>x.actorType.StartsWith("ranger",StringComparison.Ordinal)).ToArray();
            Check(group.Length==5 && group.Count(x=>x.actorType is "ant1" or "ant2")==1 &&
                group.Count(x=>x.actorType.StartsWith("protect1-",StringComparison.Ordinal) && x.facing==-1)==1 &&
                guards.Length==2,"Состав встречи в гаражах");
            foreach(string weapon in new[]{"minigun","incin"})
            {
                var guard=guards.Single(x=>x.actorType=="ranger1-"+weapon);
                Check(guard.weapon==OriginalWeaponIds.Runtime(weapon,0) && guard.facing==-1 &&
                    room.ObservationOffset(guard.id)==50 && room.stationaryWhenCalm.Contains(guard.id),
                    "Пост рейнджера в гаражах "+guard.id);
            }
            // Only the scorpion was installed by the previous garage layout.
            var old=StateJson.Copy(world);
            old.actors.RemoveAll(x=>x.level==level && !x.player && x.id!=scorpion.id);
            old.contentPatches.Remove(batch.npcs.patch);
            old.contentPatches.Add(previous);
            var upgraded=StateJson.Copy(old);
            upgraded.Find(scorpion.id).health=1;
            RoomContentInstaller.Apply(upgraded,batch);
            Check(upgraded.Find(scorpion.id).health==1 && group.All(x=>upgraded.Find(x.id)?.actorType==x.actorType),
                "При обновлении гаражей изменился состав или здоровье скорпиона");
            var gunner=upgraded.Find(guards[0].id);
            gunner.down=true;gunner.health=0;
            var saved=StateJson.Copy(upgraded);
            RoomContentInstaller.Apply(saved,batch);
            Check(saved.Find(gunner.id).down && saved.Find(gunner.id).health==0 &&
                saved.actors.Count(x=>x.level==level && !x.player)==5,"Повторная установка обитателей гаражей");
            Debug.Log("GarageChecks PASS, скорпион, муравей, два рейнджера и робот, обновление и загрузка.");
        }

        static void CheckDelayedNotes(WorldState world,string player)
        {
            var reader=world.Find(player);
            var inventory=new SharedInventory(world);
            void Claim(string id,string item,string clue)
            {
                var body=world.Find(id);
                body.health=0;
                body.down=true;
                var note=body.inventory.Single(i=>i.definition==item);
                reader.level=body.level;
                reader.Position=body.Position;
                Check(inventory.PrepareClaim("reserve:"+id,InventorySource.BodyId(id),note.id,reader,out var reason),
                    $"Резерв {item} у {id}, {reason}");
                reader.level="factory:0";
                var grant=world.pendingGrants.Single();
                inventory.CommitGrant(grant);
                Check(grant.clueLevel==body.level && CampaignSearch.Pending(world.campaign,body.level)==clue &&
                    CampaignSearch.Pending(world.campaign,reader.level)==null && InventoryJournal.Count(reader,item)==1,
                    "Место подбора записки "+id);
            }
            Claim(CampaignSearch.Butch,"item:sl_note1","slNote1");
            Claim(CampaignSearch.Sharp,"item:sl_note2","slNote2");
            world.campaign.Validate();
            Debug.Log("DelayedNotes PASS, обе записки привязаны к месту обыска.");
        }

        internal static void CheckPlantRoute(WorldState world,ActorState actor,TravelPoint map)
        {
            var factory=WorldFactories.Find(world,"factory:0");
            var grid=Remains.RoomFormat.FactoryLayoutReader.Read(factory.layout,"Проверка выхода");
            string exit=grid.Cells.Select(cell=>WorldFactories.ExitRoom(factory.level,grid,cell)).First(id=>id!=null);
            string research=WorldFactories.ResearchExit(exit);
            TravelPoint[] Doors(string roomId)
            {
                FactoryContentSources.Prepare(world,roomId);
                var room=FactoryContentSources.Require(world,roomId);
                if(WorldFactories.IsExitRoom(roomId))
                {
                    LevelTimeMigration.Prepare(world,new[]{roomId});
                    RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,roomId));
                }
                return room.TravelPoints(roomId);
            }
            var entry=Doors(factory.level).Single(p=>p.destination==exit);
            var first=Doors(exit);
            var next=first.Single(p=>p.destination==research);
            var outlets=Doors(research);
            var sewer=outlets.Single(p=>p.destination==WorldFactories.Sewer);
            var passage=outlets.Single(p=>p.destination=="nio");
            var back=outlets.Single(p=>p.id==next.arrivalPoint);
            Check(TravelRules.MatchesInterior(entry,first.Single(p=>p.id==entry.arrivalPoint)) &&
                TravelRules.MatchesInterior(next,back) && sewer.Available(world) && !passage.Available(world),
                "Двери завода до планов");
            TravelRules.Apply(actor,exit,RoomLayout.Load(exit,world),first.Single(p=>p.id==entry.arrivalPoint));
            world.actors.Add(actor);
            try
            {
                using var walk=CampaignWalk.Resume(world,actor);
                float plans=FactoryContentSources.Require(world,exit).GetComponent<FactoryLevelRoot>().Objects
                    .Single(p=>p.Source.Params.TryGetValue("scr",out string key) && key=="plantStory1").Position.x;
                walk.Move(Vector2.right,600,plans);
                walk.Finish("plantNextLevel");
                walk.Move(Vector2.right,600,next.Bounds.center.x);
                walk.CrossInterior(next.id);
                walk.CheckExit(back);
                var room=FactoryContentSources.Require(world,research).GetComponent<FactoryLevelRoot>();
                var zone=room.Objects.Single(p=>p.Source.Id=="trig_plantNio");
                walk.Move(Vector2.right,600,zone.Position.x);
                walk.Finish("plantNio");
                var tip=FactoryContentSources.LevelAdvice(world,actor);
                walk.Check(tip?.Destination=="nio" && tip.Bounds.center.x>actor.x && passage.Bounds.center.x>tip.Bounds.center.x &&
                    !TravelRules.RegionOnMap(world,map,"nio"),"Порядок зон отдела исследований");
                walk.Move(Vector2.right,600,sewer.Bounds.center.x);
                walk.CheckExit(sewer);
                walk.Move(Vector2.right,600,tip.Bounds.center.x);
                walk.Check(CampaignAreas.InArea(actor,tip.Bounds),"Рекомендация уровня");
                walk.Move(Vector2.right,600,passage.Bounds.center.x);
                walk.CheckExit(passage);
                Debug.Log($"ResearchExit Walk PASS {exit} → {research}, выходы {sewer.id} и {passage.id}.");
            }
            finally{world.actors.Remove(actor);}
        }

        internal static void WalkGarages(WorldState world,ActorState actor,Action<string,string,bool> visit,Action<string> finish)
        {
            const string level="garages";
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var meeting=root.Objects.Single(p=>p.Source.Code=="slf3WcY3wVcVFLez");
            var wreck=root.Objects.Single(p=>p.Source.Code=="zpSiQPNi4cpbf2Ec");
            using var walk=CampaignWalk.Enter(world,actor,level);
            visit(level,"garages",true);
            walk.Check(FactoryContentSources.SceneMusic(world,level,FactoryContentSources.ListenerRoom(world,actor))==null,
                "Музыка встречи запустилась в начале маршрута");
            walk.Move(Vector2.right,900,CampaignAreas.AreaBounds(meeting).xMin-.35f);
            visit(level,meeting.Source.Id,true);
            finish("meetDial1");
            // Six cells of sunken floor separate the meeting and the wreck.
            float edge=meeting.Position.x+4.5f*(float)meeting.Room.Template.Cell;
            walk.Move(Vector2.right,120,edge-.4f,sprint:true);
            walk.Move(Vector2.right,180,wreck.Position.x,jump:true,sprint:true);
            walk.Move(Vector2.zero,60);
            walk.Check(!world.campaign.completed.Contains("storyMeet") &&
                world.actors.Count(a=>a.level==level && !a.player && !a.down)==5,"Состояние встречи перед осмотром");
            visit(level,"brspr",true);
            finish("meetDial2");
            walk.Check(InventoryJournal.Count(actor,"item:kogit")==1,"Когитатор пропал при осмотре обломков");
            walk.Move(Vector2.left,120,edge+5.2f,sprint:true);
            walk.Move(Vector2.left,140,meeting.Position.x,jump:true,sprint:true);
            var exit=FactoryContentSources.Require(world,level).TravelPoints(level).Single(p=>p.destination=="hub");
            walk.Move(Vector2.left,900,exit.Bounds.center.x);
            walk.CheckExit(exit);
            Debug.Log($"GarageWalk PASS {meeting.Id}, {wreck.Id}, {exit.id}.");
        }

        public static void CheckResearch()
        {
            Anatomy.Load();WeaponCatalog.Load();
            ActorTypes.Load();
            PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            // FactoryContainerLoot uses world identity as well as layout seed. Set it before preparing any loot.
            world.worldId="4ed9c6a0b1364c9892047ee6606d4851";
            var catalog=CampaignCatalog.Load();
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            var actor=new ActorState {id="viewer",owner="research",player=true,connected=true,health=100,
                level="begin",weapon="crowbar",progression=new CharacterProgression()};
            PlayerStarterInventory.Give(actor);
            Check(CampaignProgress.TeachAirJump(actor),"Левитация для проверки маршрутов");
            actor.level="hub";
            var state=world.campaign;
            var map=new TravelPoint {kind=TravelPointKind.Map,level="hub",destination="factory:0"};
            int xp=0;
            void Finish(string dialogue)
            {
                string level=actor.level;
                if(CampRooms.SpeakerFor(dialogue) is {} contact)
                {
                    level=CampRooms.Bar;
                    Check(CampRooms.Ask(state,contact),dialogue);
                }
                else if(CampDialogue.SpeakerFor(dialogue) is {} resident)
                    Check(level=="hub" && CampaignProgress.Pending(state,level)==null &&
                        CampDialogue.Ask(state,resident,actor),dialogue);
                string track=dialogue switch
                {
                    "dialVelvet1" or "roomLP"=>"music_enc",
                    "meetDial1" or "dialAlicorn1" or "dialAlicorn2" or "dialMinst1" or "dialRanger2" or "dialRanger4" or "dialEncl1"=>"pre_1",
                    _=>null
                };
                if(track!=null)
                {
                    var room=FactoryContentSources.ListenerRoom(world,actor);
                    Check(FactoryContentSources.SceneMusic(world,level,room)==track,$"Музыка {track}, диалог {dialogue}, комната {room?.Template}, игрок {actor.Position}");
                    Debug.Log($"SceneMusic PASS {dialogue} {track}, комната {room.Template}, у копыт {FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>().Prepared.Grid.At(actor.x,actor.y)?.Template.Template}");
                }
                Check(CampaignProgress.Finish(state,level,dialogue,catalog,out var amount,dialogue switch
                {
                    EnclavePostState.Dialogue or MentorVisit.First=>2,
                    CouncilVisit.Dialogue=>5,
                    ThunderBoarding.Dialogue=>11,
                    _=>0
                },actor.id,new[]{actor}),dialogue);
                xp+=amount;
                if(dialogue==MentorVisit.First)MentorVisitChecks.Run(world,actor,catalog);
                else Check(CampaignMeeting.Find(state,level)==null,"Не завершена постановка "+dialogue);
                Check(!CampaignProgress.Finish(state,level,dialogue,catalog,out _),"Повтор "+dialogue);
            }
            void Visit(string level,string marker,bool onSite=false)
            {
                var source=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
                if(onSite)Check(actor.level==level,"Не тот уровень у "+marker);
                else
                {
                    actor.level=level;
                    var point=source.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string key) && key==marker ||
                        x.Source.Params.TryGetValue("npc",out var npc) && npc==marker || x.Source.Id==marker);
                    actor.Position=Remains.Runtime.CharacterSelectionProbe.Approach(source,point,actor);
                }
                var surface=CampaignFinal.SurfaceContact(level,marker);
                if(surface!=null || marker is "fortRocks2" or "helpCampOk" or "brspr" or CampaignInteraction.CoreTerminal)
                {
                    Check(!FactoryContentSources.EnterCampaignArea(world,actor),"Терминал включился при приближении "+marker);
                    var panels=FactoryContentSources.Security(world,level).Panels;
                    var panel=panels.Single(p=>p.kind==PanelKind.Conversation && (surface==null || p.Dialogue==surface));
                    var room=source.Prepared.Physics;
                    var choice=InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),panel.area.center,
                        mechanismPoints:panels.Select(p=>new MechanismInteractionPoint(p)).ToArray(),room:room);
                    Check(choice.panel==panel && panel.RequiresHold==(marker is "brspr" or CampaignInteraction.CoreTerminal),"Выбор терминала "+marker+" / "+choice.kind);
                    var position=actor.Position;
                    actor.Position+=Vector2.right*5;
                    Check(!panel.BeginConversation(world,actor,room),"Удалённый запуск "+marker);
                    actor.Position=position;
                    if(marker==CampaignInteraction.CoreTerminal)
                        Check(panel.HoldSeconds(actor)==1.5 && !new InteractionAttempt(world,actor,0,1.49).MatchesPanel(world,actor,panel,room),
                            "Короткое нажатие у ядра");
                    if(marker=="brspr")
                        Check(panel.HoldSeconds(actor)==2 && !new InteractionAttempt(world,actor,0,1.99).MatchesPanel(world,actor,panel,room),
                            "Короткое нажатие у обломков");
                    Check(new InteractionAttempt(world,actor,0,panel.HoldSeconds(actor)).MatchesPanel(world,actor,panel,room) &&
                        panel.BeginConversation(world,actor,room) && !panel.BeginConversation(world,actor,room) &&
                        !world.factoryPanels.ContainsKey(panel.id),"Однократное действие терминала "+marker);
                    return;
                }
                Check(FactoryContentSources.EnterCampaignArea(world,actor,levelTime:0),"Триггер "+marker+" из "+actor.Position);
                CampaignMeetingChecks.Advance(world,actor,marker);
            }
            try
            {
                foreach(string id in new[]{"storyDial1","rblDialM","vendor_bar_hi","vendor_bar_task"})Finish(id);
                Check(!TravelRules.RegionOnMap(world,map,"nio"),"Отдел открыт до получения планов");
                CheckPlantRoute(world,actor,map);
                FactoryPreparation.CreateRegion(world,"nio");
                Check(TravelRules.RegionOnMap(world,map,"nio"),"Повторный вход в отдел с карты");
                const string back="nio:back:1";
                TravelPoint[] Install(string level)
                {
                    LevelTimeMigration.Prepare(world,new[]{level});
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    CheckCast(room.GetComponent<FactoryLevelRoot>());
                    var batch=RoomContentBatch.Read(room,level);
                    CampaignReturnChecks.Layout(room.GetComponent<FactoryLevelRoot>(),batch.travelPoints);
                    RoomContentInstaller.Apply(world,batch);
                    NamedOpponentChecks.CheckRoom(world,room.GetComponent<FactoryLevelRoot>());
                    if(level=="garages")CheckGarages(world,batch,room.GetComponent<FactoryLevelRoot>().Prepared.Physics);
                    if(level is "mbase" or "hql")MineChecks.CheckCampaign(world,batch.mines,room.GetComponent<FactoryLevelRoot>());
                    if(level is "hql" or "raiders" or "minst" or "art")CampaignTrapChecks.Run(world,batch.hazards,room.GetComponent<FactoryLevelRoot>().Prepared.Physics);
                    if(WorldFactories.ParentLevel(level) is "pi_atk" or "pis" or "thunder" or "grave")
                    {
                        var layout=room.GetComponent<FactoryLevelRoot>().Prepared.Physics;
                        string error=TravelPoint.LandingRejection(layout,Anatomy.Movement("pony"),null);
                        Check(error==null,$"StoryLanding {level} {layout.spawnX},{layout.spawnY} {error}");
                        if(level=="thunder")Check(FactoryArrival.BoardingPoint(world).HasLanding(layout,Anatomy.Movement("pony")),"Высадка на Тандерхед");
                    }
                    return batch.travelPoints;
                }
                var front=Install("nio");var rear=Install(back);
                RobotSalvageChecks.Run(world);
                Check(rear.Length==31,"Переходы второго слоя");
                foreach(var door in rear)
                {
                    var pair=front.Single(x=>x.id==door.arrivalPoint);
                    Check(TravelRules.MatchesInterior(pair,door) && TravelRules.MatchesInterior(door,pair),"Пара "+door.id);
                }
                var fields=world.doors.Where(d=>d.level=="nio" && d.definition=="door4").ToArray();
                Check(fields.Length==10 && fields.All(d=>d.Locked && d.Blocks),"Защитные поля отдела "+fields.Length);
                var linked=world.mechanismButtons.Where(b=>b.level=="nio" && b.trial?.action=="open" &&
                    b.doors.Any(id=>fields.Any(field=>field.id==id))).ToArray();
                Check(linked.Length==5,"Группы полей "+linked.Length);
                var gate=world.doors.Single(d=>d.campaignKey=="key_sewer" && d.definition=="door3");
                Check(world.doors.Count(d=>d.campaignKey=="key_sewer")==2,"Обе двери отдела должны принимать ключ");
                var chiefSafe=world.containers.Single(c=>c.id==CampaignKeys.ChiefSafe);
                Check(chiefSafe.items.Any(i=>i.definition=="item:alc1"),"Нет исходного содержимого сейфа главаря");
                Check(gate.switchLocked && gate.integrity==null && gate.Blocks,"Ключевая дверь");
                var button=world.mechanismButtons.Single(b=>b.trial?.action=="liftOn");
                var stop=world.mechanismButtons.Single(b=>b.trial?.action=="liftOff");
                var lift=RoomLayout.Load("nio",world).lifts.Single(x=>x.SwitchId==button.id);
                lift.Bind(world,"nio");Check(!lift.Active,"Начальное состояние подъёмника");
                TrialSwitch.Press(world,button,1);TrialSwitch.Press(world,button,2);
                Check(lift.Active,"Включение подъёмника");
                TrialSwitch.Press(world,stop,3);Check(!lift.Active,"Выключение подъёмника");
                actor.level="nio";Check(CampaignProgress.Pending(state,actor.level)==null,"Повтор диалога при входе в отдел");
                var boss=world.actors.Single(x=>x.level==back && x.id.EndsWith(":bossraiderF1",StringComparison.Ordinal));
                Check(boss.actorType=="bossraider2-flamer" && boss.factoryEnemy.baseHealth==2000 && boss.weapon?.Split(':').Contains("flamer")==true,"Параметры главаря "+boss.weapon);
                var key=boss.inventory.Single(item=>item.definition=="item:key_sewer");
                var inventory=new SharedInventory(world);
                world.actors.Add(actor);
                string reason;
                using(var researchWalk=CampaignWalk.Enter(world,actor,"nio"))
                {
                    var route=new CampaignResearchWalkChecks(researchWalk);
                    route.ApproachChief();
                    // Бой пропускаем. Подбор с тела выполняет тот же игрок на месте гибели.
                    boss.health=0;boss.down=true;
                    Check(inventory.PrepareClaim("research-key",InventorySource.BodyId(boss.id),key.id,actor,out reason),"Подбор ключа "+reason);
                    Check(gate.switchLocked,"Ключ сработал до подтверждения выдачи");
                    CampArenaChecks.CheckAccess(world,actor,"bossraider1",false);
                    inventory.CommitGrant(world.pendingGrants.Single());
                    CampArenaChecks.CheckAccess(world,actor,"bossraider1",true);
                    Check(chiefSafe.lockLevel==0 && !world.doors.Any(d=>d.campaignKey=="key_sewer" && d.switchLocked) && state.Done("storyMain",3),"Ключ не разблокировал дверь");
                    route.EnterDepartment();
                    Visit("nio","plantStory2",true);Finish("nioDial1");
                    route.OpenFields();
                    Check(linked.All(b=>b.pressed),"Пять кнопок отдела");
                    Check(fields.Count(field=>field.open && !field.Locked)==8,"Отключение восьми полей кнопками");
                    CampaignBarrierChecks.CheckTerminal(world,fields,"7NIbX7BCbSJMJxmi",2);
                    route.ToMainframe();
                    Visit(back,"mainframe",true);Finish("storyDial2");Finish("velvetDial1");
                }
                actor.level="hub";Finish("velvetDial2");Finish("velvetDial3");Finish("vendor_bar_stable");
                Check(xp==14000 && state.completed.Contains("storyMain") && state.Done("storyStable",1) &&
                    state.Done("storyFind",1),"Итог поиска мейнфрейма");
                state.Validate();
                var copy=StateJson.Copy(world);
                Check(copy.campaign.Done("storyMain",5) && !copy.FindDoor(gate.id).switchLocked,"Сохранение ключа и мейнфрейма");
                // Clues are optional and cannot be farmed by dropping and picking up a document.
                var clues=StateJson.Copy(world).campaign;
                CampaignSearch.Collect(clues,"raiders","loose","item:sl_note1");
                Check(clues.evidence==null,"Посторонняя записка");
                CampaignSearch.Collect(clues,"raiders",InventorySource.BodyId("raiders:8,1:buch"),"item:sl_note1");
                CampaignSearch.Collect(clues,"core",InventorySource.BodyId("core:4,0:sharp"),"item:sl_note2");
                CampaignSearch.Collect(clues,"sewer:trial:1,2","campF1","item:diary");
                clues.Validate();
                foreach(var clue in new[]{"slNote1","slNote2","velvetDial6"})
                {
                    var location=clues.evidence[clue];
                    Check(CampaignProgress.Finish(clues,location,clue,catalog,out int bonus) && bonus==5000,"Опыт за "+clue);
                    for(int i=0;i<catalog.Length(clue);i++)
                    {
                        var line=CampaignCatalog.Source(clue,i);
                        Check(line.line<catalog.conversations[line.id].speakers.Length,"Строка "+line);
                    }
                }
                Check(clues.Done("storyFind",2) && clues.Done("storyFind",3) && catalog.Length("slNote2")==11,"Этапы поиска");
                CampaignSearch.Collect(clues,"core",InventorySource.BodyId("core:4,0:sharp"),"item:sl_note2");
                Check(clues.evidence.Count==0,"Повторная записка");
                Debug.Log("CampaignChecks Research PASS");
                Check(TravelRules.RegionOnMap(world,map,"raiders") && !TravelRules.RegionOnMap(world,map,"garages"),"Доступ в Фолс Спрингс");
                FactoryPreparation.CreateRegion(world,"raiders");
                var terminal=Install("raiders").Single(p=>p.id==CampaignRoute.Terminal);
                FishChecks.CheckLevel(world,"raiders",7);
                FallsGarrisonChecks.Run(world,actor);
                CaptiveChecks.Run(world,actor);
                var butch=world.Find(CampaignSearch.Butch);
                Check(butch?.actorType=="bossraider1-carbine" && butch.factoryEnemy.baseHealth==2000 &&
                    butch.inventory.Count(i=>i.definition=="item:sl_note1")==1,"Буч, карабин и записка");
                actor.level="raiders";actor.Position=terminal.Bounds.center;
                Check(TravelRules.Rejection(actor,actor.level,"stable",actor.generation,actor.lifecycleSequence,false,terminal,world)==null,"Терминал Стойла");
                Check(terminal.holdSeconds==2 && !terminal.AcceptsDuration(0) && !terminal.AcceptsDuration(1.99) &&
                    !terminal.AcceptsDuration(double.NaN) && terminal.AcceptsDuration(2),"Время перехода через терминал");
                var hold=new TerminalHold();
                bool StepTerminal(bool start,bool held,double dt)=>hold.Step(world,actor,terminal.id,0,terminal.holdSeconds,
                    start,held,false,dt,out _);
                Check(!StepTerminal(true,true,0) && !StepTerminal(false,true,1.9) && !StepTerminal(false,false,.1) &&
                    !StepTerminal(false,true,2) && !StepTerminal(true,true,0) && !StepTerminal(false,true,1) &&
                    StepTerminal(false,true,1) && !StepTerminal(false,true,2),"Отпускание клавиши и повторное удержание");
                FactoryPreparation.CreateRegion(world,"stable");
                CampaignRoute.Arrive(world,terminal);
                CampaignRoute.Arrive(world,terminal);
                Install("stable");
                var stable=WorldFactories.Find(world,"stable");
                var layout=Remains.RoomFormat.FactoryLayoutReader.Read(stable.layout,"Проверка Стойла");
                var outlet=layout.Cells.Select(cell=>WorldFactories.ExitRoom(stable.level,layout,cell)).First(id=>id!=null);
                var onward=Install(outlet).Single(p=>p.kind==TravelPointKind.Exit && p.Available(world));
                Check(onward.destination=="stable:stage:1","Спуск на второй участок Стойла");
                FactoryPreparation.CreateRegion(world,onward.destination);
                var nextGate=Install(onward.destination).First(p=>WorldFactories.IsExitRoom(p.destination));
                var deeper=Install(nextGate.destination).Where(p=>p.kind==TravelPointKind.Exit && p.Available(world)).ToArray();
                Check(deeper.Length==2 && deeper.Any(p=>p.destination=="core") && deeper.Any(p=>p.destination=="stable:stage:2"),
                    "Выход к центру Стойла и спуск дальше");
                FactoryPreparation.CreateRegion(world,"core");
                var middle=Install("core");var behind=Install("core:back:1");
                Check(behind.Length==7 && behind.All(p=>TravelRules.MatchesInterior(middle.Single(m=>m.id==p.arrivalPoint),p)),"Пары дверей центра");
                Visit(CampaignSearch.SharpLevel,CampaignSearch.SharpArea);
                Finish(CampaignSearch.SharpDialogue);
                var afterTalk=StateJson.Copy(world);
                afterTalk.campaign.Validate();
                Check(!FactoryContentSources.EnterCampaignArea(afterTalk,actor,levelTime:5) &&
                    afterTalk.campaign.conversations.Contains(CampaignSearch.SharpDialogue) &&
                    !afterTalk.campaign.Done(CampaignSearch.Quest,3),"Повтор разговора в ядре или преждевременная выдача записки");
                CheckDelayedNotes(afterTalk,actor.id);
                CampaignUltraChecks.Run(world,middle.Single(p=>p.id==CampaignKeys.CatacombDoor));
                var barrier=world.FindDoor(CampaignProgress.CogitatorField);
                Check(barrier.Blocks && !barrier.CanInteract,"Поле у мейнфрейма");
                var corridor=Enumerable.Range(1,4).Select(n=>world.FindDoor("core:3,0:coreD"+n)).ToArray();
                Check(corridor.All(d=>d!=null && d.Locked && d.CanInteract && d.Blocks && d.skillLock.difficulty==3 &&
                    d.skillLock.kind==LockSkillRules.Panel && d.skillLock.lockHealth==10),"Замки полей Стойла 88");
                Visit("core",CampaignInteraction.CoreTerminal);
                Check(corridor.Take(3).All(d=>!d.Blocks && !d.Locked) && corridor[3].Blocks && corridor[3].Locked && barrier.Blocks,
                    "Терминал должен отключать только coreD1…3");
                Finish(FactoryPanel.CoreReport);
                var coreSave=StateJson.Copy(world);
                Check(corridor.All(d=>d.Blocks==coreSave.FindDoor(d.id).Blocks) &&
                    coreSave.campaign.conversations.Contains(FactoryPanel.CoreReport),"Сохранение полей Стойла 88");
                var safe=world.containers.Single(c=>c.id==CampaignProgress.CogitatorSafe);
                var item=safe.items.Single(i=>i.definition=="item:kogit");
                actor.level="core";
                actor.Position=FactoryContentSources.Require(world,actor.level).GetComponent<FactoryLevelRoot>().Objects.Single(p=>p.Id==safe.id).Position;
                Check(inventory.PrepareClaim("core-safe",safe.id,item.id,actor,out reason),"Получение когитатора "+reason);
                Check(barrier.Blocks && !state.Done("storyStable",3),"Преждевременная разблокировка");
                inventory.CommitGrant(world.pendingGrants.Single());
                Check(!barrier.Blocks && state.Done("storyStable",3),"Когитатор не отключил поле");
                Finish("stableDialKogit");
                Visit("core","mainframe2");Finish("storyDial3");
                Check(TravelRules.RegionOnMap(world,map,"garages"),"Недоступны гаражи");
                FactoryPreparation.CreateRegion(world,"garages");
                Install("garages");
                WalkGarages(world,actor,Visit,Finish);
                state.Validate();
                var saved=StateJson.Copy(world);
                Check(xp==64000 && saved.campaign.completed.Contains("storyMeet") && !saved.campaign.Done("storyMeet",2) &&
                    saved.campaign.objectives.ContainsKey("storyMane") && !saved.FindDoor(barrier.id).Blocks,"Итог встречи в гаражах");
                Debug.Log("CampaignChecks Stable PASS");
                actor.level="hub";
                Check(!TravelRules.RegionOnMap(world,map,"mane"),"Город открыт до разговора");
                Finish("vendor_bar_mane");
                Check(TravelRules.RegionOnMap(world,map,"mane"),"Город не открыт");
                var city=FactoryPreparation.CreateRegion(world,"mane");
                var high=Remains.RoomFormat.FactoryLayoutReader.Read(city.layout,"Проверка небоскрёбов");
                var entrance=high.Cells.Single(cell=>cell.Start);
                Check(entrance.X==0 && entrance.Y==4,"Точка входа на нижнем этаже");
                Install("mane");
                var roofs=high.Cells.Select(cell=>WorldFactories.ExitRoom(city.level,high,cell)).Where(id=>id!=null).ToArray();
                Check(roofs.Length==2,"Недоступны крыши");
                var towerExit=Install(roofs[0]).Single(p=>p.kind==TravelPointKind.Exit);
                Check(!towerExit.Available(world),"Башня доступна до осмотра");
                Visit(roofs[0],"maneStory0");Finish("maneNextLevel");
                Check(towerExit.Available(world),"Башня недоступна с крыши");
                FactoryPreparation.CreateRegion(world,"mtn");
                var tower=Install("mtn");
                AlicornFieldChecks.Run(world,"mtn");
                var hall=Install("mtn:back:1").Single();
                Check(TravelRules.MatchesInterior(tower.Single(t=>t.id==hall.arrivalPoint),hall),"Вход в зал аликорнов");
                var gateToHall=tower.Single(t=>t.id==hall.arrivalPoint);
                var super=world.Find(CampaignProgress.AlicornBoss);
                Check(super?.actorType=="bossalicorn" && super.factoryEnemy.baseHealth==4500,"Нет босса в зале "+string.Join(",",world.actors.Where(x=>x.level==hall.level).Select(x=>x.id)));
                Check(world.actors.Count(x=>x.level=="mtn" && x.actorType.StartsWith("alicorn",StringComparison.Ordinal))==22,"Состав охраны башни");
                Check(!gateToHall.Available(world),"Доступ в зал до разговора");
                Visit("mtn","maneStory1");Finish("dialAlicorn1");
                Check(gateToHall.Available(world) && !CampaignProgress.AlicornActive(state,super,null),"До второго разговора");
                Visit("mtn:back:1","maneStory2");Finish("dialAlicorn2");
                state.Validate();
                Check(CampaignProgress.AlicornActive(state,super,null),"После второго разговора");
                AlicornSpellChecks.Run(world,super);
                CampaignBossChecks.Defeat(world,actor,super,inventory,"key_gruz","amul_al",CampaignKeys.MoonSafe,CampaignKeys.CrystalSafe);
                Check(!state.Done("storyMane",5),"Амулет до подтверждения выдачи");
                var delivery=world.pendingGrants.Single();
                inventory.CommitGrant(delivery);
                Check(CampaignProgress.Pending(StateJson.Copy(world).campaign,hall.level)=="maneDialAmul","Амулет после загрузки");
                Finish("maneDialAmul");
                Check(state.completed.Contains("storyMane") && state.objectives.ContainsKey("storyCanter") && xp==114000,"Кантерлот и опыт "+xp);
                state.Validate();
                Debug.Log("CampaignChecks Mane PASS");
                actor.level="hub";
                Check(!TravelRules.RegionOnMap(world,map,"canter"),"Руины до указаний Каламити");
                Finish("dialCanter1");
                Check(TravelRules.RegionOnMap(world,map,"canter"),"Нет пути в Кантерлот");
                Check(ZebraEncounter.Destination(world,map,"canter")==ZebraEncounter.Road &&
                    !TravelRules.RegionOnMap(world,map,ZebraEncounter.Road) &&
                    !TravelRules.RegionOnMap(world,map,"covert"),"Первая поездка в Кантерлот");
                FactoryPreparation.CreateRegion(world,ZebraEncounter.Road);
                Check(Install(ZebraEncounter.Road).Any(p=>p.destination=="hub"),"Обратная дорога до встречи");
                var road=RoomLayout.Load(ZebraEncounter.Road,world);
                Check(TravelPoint.LandingRejection(road,Anatomy.Movement(actor),null)==null,"Вход на дорогу");
                TravelRules.Apply(actor,ZebraEncounter.Road,road);
                Check(!FactoryContentSources.EnterCampaignArea(world,actor),"Встреча запущена на входе");
                Visit(ZebraEncounter.Road,"zebraWay");
                var waiting=StateJson.Copy(world);
                Check(CampaignRoute.CanDepart(waiting.campaign,ZebraEncounter.Road,ZebraEncounter.Dialogue) &&
                    !CampaignRoute.CanDepart(waiting.campaign,"hub",ZebraEncounter.Dialogue) && catalog.Length(ZebraEncounter.Dialogue)==14,
                    "Сохранение на дороге");
                Finish(ZebraEncounter.Dialogue);
                Check(ZebraEncounter.Destination(world,map,"canter")=="canter" &&
                    TravelRules.RegionOnMap(world,map,"covert") && !state.Done("storyRanger",4),"Повторная поездка");
                FactoryPreparation.CreateRegion(world,"covert");Install("covert");
                var village=RoomLayout.Load("covert",world);
                Check(TravelPoint.LandingRejection(village,Anatomy.Movement(actor),null)==null,"Прибытие в Ковертсайн");
                TravelRules.Apply(actor,"covert",village);
                Visit("covert","covertStory");Finish("dialVelvet1");
                Check(state.Done("storyFind",4) && state.completed.Contains("storyFind") && xp==124000,"Встреча с Вельвет");
                actor.level="hub";
                var ruins=FactoryPreparation.CreateRegion(world,"canter");
                var legacy=StateJson.Copy(world);
                legacy.campaign.conversations.Remove(ZebraEncounter.Dialogue);
                Check(ZebraEncounter.Destination(legacy,map,"canter")=="canter","Повтор дороги в старом мире");
                Debug.Log("ZebraEncounter PASS "+world.worldId);
                var streets=Remains.RoomFormat.FactoryLayoutReader.Read(ruins.layout,"Кантерлот");
                Install("canter");
                PinkCloudChecks.Run(world,"canter");
                var passage=streets.Cells.Select(cell=>WorldFactories.ExitRoom("canter",streets,cell)).Single(x=>x!=null);
                var ministryExit=Install(passage).Single(t=>t.kind==TravelPointKind.Exit);
                Visit("canter","canterStory1");Finish("dialCanter3");
                Visit(Transmitter.IntroLevel,Transmitter.IntroZone);Finish(Transmitter.Intro);
                Check(!ministryExit.Available(world) && !TravelRules.RegionOnMap(world,map,"src"),"Встреча со СтилХувзом пропущена");
                var exitRoot=FactoryContentSources.Require(world,passage).GetComponent<FactoryLevelRoot>();
                var sentries=exitRoot.Objects.Where(p=>p.Source.Type=="remains:obj:ranger").OrderBy(p=>p.Position.x).ToArray();
                var creatures=CreatureCatalog.Load();
                Check(sentries.Length==3,"Число рейнджеров на выходе из Кантерлота");
                for(int i=0;i<sentries.Length;i++)
                {
                    var sentry=sentries[i];
                    var guard=world.Find(sentry.Id);
                    Check(guard is {health:>0,facing:-1} && NpcPost.Guard(guard) &&
                        creatures.Require(guard.actorType).sourceId==(i==1?"ranger2":"ranger1") &&
                        exitRoot.Prepared.Physics.stationaryWhenCalm?.Contains(guard.id)==true &&
                        Mathf.Abs(guard.Position.x-sentry.Position.x)<.01f,"Расстановка охраны Кантерлота "+sentry.Id);
                }
                Visit(passage,"canterRangers");Finish("dialCanter5");
                Install(passage);
                Check(world.actors.Count(a=>a.level==passage && NpcPost.Guard(a))==3,"Повтор встречи рейнджеров");
                Debug.Log("CanterRangers PASS "+passage);
                Check(ministryExit.Available(world) && TravelRules.RegionOnMap(world,map,"src"),"Вход в Министерство и лагерь");
                FactoryPreparation.CreateRegion(world,"minst");
                var ministry=Install("minst");
            PrisonerChecks.Verify(world,"minst");
                CanterZombieChecks.Run(world);
                NecrosChecks.Run(world);
                FishChecks.CheckLevel(world,"minst",7);
                PinkCloudChecks.Run(world,"minst");
                var chamber=Install(CampaignProgress.MinistryHall);
                var panels=world.mechanismButtons.Where(b=>b.level=="minst" && b.trial?.action=="open").ToArray();
                var locks=world.mechanismButtons.Where(b=>b.level=="minst" && b.trial?.action=="unlock").ToArray();
                Check(panels.Length==4 && locks.Length==4,"Кнопки Министерства "+panels.Length+"/"+locks.Length);
                var protection=world.doors.Where(d=>d.level=="minst" && d.definition=="door4").ToArray();
                var barriers=protection.Where(d=>!d.CanInteract).ToArray();
                CampaignBarrierChecks.CheckTerminal(world,protection,"ph7utKfSATmPTNAE",3);
                Check(barriers.Length==5 && barriers.All(d=>d.Blocks && !d.CanInteract),"Начальное состояние полей Министерства");
                foreach(var panel in panels)TrialSwitch.Press(world,panel,1);
                Check(barriers.All(d=>!d.Blocks),"Отключение полей Министерства");
                foreach(var control in locks)
                {
                    var door=world.FindDoor(control.doors.Single());
                    Check(door.Blocks && (door.switchLocked || door.Locked),"Замок до нажатия "+door.id);
                    TrialSwitch.Press(world,control,1);
                    Check(door.Blocks && !door.switchLocked && !door.Locked && door.CanInteract,"Разблокировка без открытия "+door.id);
                }
                Check(chamber.Length==2 && chamber.All(t=>TravelRules.MatchesInterior(ministry.Single(f=>f.id==t.arrivalPoint),t)),"Двери Мчави");
                Visit("minst","canterStory2");
                // Закрытый склад в room_3_0 не должен мешать пройти от нижней кнопки к залу.
                var lower=locks.Single(b=>b.id=="minst:4,2:R7O1vj12FUaSkOhk");
                var passageDoor=world.FindDoor(lower.doors.Single());
                var toBoss=ministry.Single(t=>t.id.EndsWith(":slpcRdKwQHo7isLk",StringComparison.Ordinal));
                using(var ministryWalk=CampaignWalk.Enter(world,actor,"minst"))
                {
                    actor.Position=new Vector2(lower.x,passageDoor.y);
                    ministryWalk.Move(Vector2.zero,3);
                    ministryWalk.Open(passageDoor.id);
                    ministryWalk.Move(Vector2.right,200,toBoss.Bounds.center.x);
                    ministryWalk.CrossInterior(toBoss.id);
                    ministryWalk.Check(actor.level==CampaignProgress.MinistryHall,"Переход в зал Мчави");
                }
                Visit(CampaignProgress.MinistryHall,"canterStory3");Finish("dialMinst1");
                var necromancer=world.Find(CampaignProgress.Mchavi);
                Check(necromancer?.factoryEnemy.baseHealth==3200,"Мчави "+string.Join(",",world.actors.Where(x=>x.level==actor.level).Select(x=>x.id)));
                NecromancerChecks.Run(world,necromancer);
                CampaignBossChecks.Defeat(world,actor,necromancer,inventory,"key_necr","blackbook",CampaignKeys.MinistrySafe,CampaignKeys.MinistryCase);
                Check(!state.Done("storyCanter",4),"Книга до подтверждения");
                inventory.CommitGrant(world.pendingGrants.Single());
                Finish("dialMinst2");
                Visit(CampaignProgress.MinistryHall,"minstComm");Finish("dialMinst3");
                FactoryPreparation.CreateRegion(world,"src");Install("src");
                RangerGuardChecks.Verify(world,FactoryContentSources.Require(world,"src").GetComponent<FactoryLevelRoot>());
                RangerShopChecks.Run(world);
                Visit("src","steel");Finish("dialRanger1");
                Check(xp==174000 && state.Done("storyRanger",1) && state.Done("storyHome",1),"Встреча на станции");
                StateJson.Copy(world).campaign.Validate();
                Debug.Log("CampaignChecks Canter PASS");
                Check(!TravelRules.RegionOnMap(world,map,"mbase"),"Военная база открылась до подготовки");
                actor.level="hub";Finish("vendor_armor_quest3");
                Visit("src","steel");Finish("dialReadyToGo");
                Check(TravelRules.RegionOnMap(world,map,"mbase"),"Нет военной базы после подготовки");
                FactoryPreparation.CreateRegion(world,"mbase");
                var baseDoors=Install("mbase");
            PrisonerChecks.Verify(world,"mbase");
                var baseLayout=RoomLayout.Load("mbase",world);
                baseLayout.BindLifts(world,"mbase");
                foreach(var shaft in baseLayout.lifts.Where(s=>s.SwitchId!=null))
                {
                    var first=world.mechanismButtons.Single(b=>b.id==shaft.SwitchId);
                    var switches=world.mechanismButtons.Where(b=>b.level=="mbase" && b.roomId==first.roomId &&
                        b.groupId==first.groupId && b.trial?.action=="lift").ToArray();
                    Check(switches.Length>=2,"Кнопки шахты "+first.id);
                    TrialSwitch.Press(world,switches[0],1);
                    Check(shaft.Active!=shaft.InitiallyOn,"Первая кнопка "+first.id);
                    var snapshot=StateJson.Copy(world);
                    var savedShaft=shaft.Copy();
                    savedShaft.Bind(snapshot,"mbase");
                    Check(savedShaft.Active==shaft.Active,"Сохранение шахты "+first.id);
                    TrialSwitch.Press(world,switches[1],2);
                    Check(shaft.Active==shaft.InitiallyOn,"Вторая кнопка "+first.id);
                }
                CampaignDroneChecks.Run(world,baseLayout);
                var commandDoor=baseDoors.Single(p=>p.destination==CampaignProgress.CommandPost);
                Check(!CampaignRoute.Available(world,commandDoor),"Доступ к командиру до прохода КПП");
                Visit("mbase","rangerStory1");Finish("dialRanger2");Visit("mbase","steel2");Finish("dialRanger3");
                Visit("mbase","rangerStory2");
                Check(CampaignRoute.Available(world,commandDoor),"Командный пост после КПП");
                var commandExit=Install(CampaignProgress.CommandPost).Single(p=>p.id==commandDoor.arrivalPoint);
                Check(world.containers.Single(c=>c.id==CampaignProgress.CommandPost+":0,0:16JljkHwKGYgKLiW").items
                    .Any(i=>i.definition==HubTrade.PulseBomb && i.count==1),"Бомба в ящике командного поста");
                Check(TravelRules.MatchesInterior(commandDoor,commandExit),"Обратный переход из командного поста");
                actor.level=CampaignProgress.CommandPost;actor.Position=commandExit.Arrival;
                CampaignMeetingChecks.ColdSight(world,actor);
                Finish("dialRanger4");
                var cold=world.Find(CampaignProgress.ColdSight);
                Check(cold?.actorType=="ranger3-lmg" && cold.factoryEnemy.baseHealth==500,"Колдсайт "+cold?.actorType+" "+cold?.factoryEnemy?.baseHealth);
                Check(!RaiderAlarm.HoldColdSight(state,cold),"Колдсайт остался в ожидании после диалога");
                CampaignBarrierChecks.CheckCommandPost(world);
                Check(!CampaignProgress.RecordDefeat(world,cold),"Победа до боя");
                cold.down=true;cold.health=0;
                Check(CampaignProgress.RecordDefeat(world,cold, true) && !CampaignProgress.RecordDefeat(world,cold,true) &&
                    !state.powerArmorSale,"Подтверждение победы без сданного заказа");
                Check(world.FindDoor(CampaignBarrierChecks.Armor).Blocks,"Состояние двери после победы над Колдсайтом");
                actor.Position=cold.Position;
                var rangerKey=cold.inventory.Single(i=>i.definition=="item:key_ranger");
                Check(ItemUseDetails.InfoKey(rangerKey.definition)=="item:key_ranger[0]/info[0]","Описание ключа Колдсайта");
                Check(inventory.PrepareClaim("cold-key",InventorySource.BodyId(cold.id),rangerKey.id,actor,out reason),
                    "Подбор ключа Колдсайта "+reason);
                CampArenaChecks.CheckAccess(world,actor,"bossdron1",false);
                inventory.CommitGrant(world.pendingGrants.Single());
                CampArenaChecks.CheckAccess(world,actor,"bossdron1",true);
                Visit("src","steel");Finish("dialRanger5");
                Check(!TravelRules.RegionOnMap(world,map,"bunker"),"Раннее открытие бункера");
                Visit("src","steel");Finish("dialRanger6");
                Check(TravelRules.RegionOnMap(world,map,"bunker"),"Нет бункера после рассказа СтилХувза");
                FactoryPreparation.CreateRegion(world,"bunker");
                Check(Install("bunker").Any(p=>p.destination=="hub"),"Обратный путь из бункера");
            PrisonerChecks.Verify(world,"bunker");
                CampaignBunkerChecks.Run(world);
                Check(TravelRules.RegionOnMap(world,map,"covert") && state.conversations.Contains("dialVelvet1"),
                    "Повторный вход в Ковертсайн после бункера");
                ZambeziChecks.Run(world);
                Check(state.Done("storyFind",4) && state.completed.Contains("storyFind"),"Встреча с Избранной-24");
                Visit("covert","askari2");Finish("dialRanger9");
                actor.level="hub";Finish("dialRanger7");Finish("dialRanger8");
                Check(xp==274000 && state.completed.Contains("storyRanger") && state.objectives.ContainsKey("storyHelpCamp") &&
                    state.objectives.ContainsKey("storyHelpCovert"),"Предупреждение союзников");
                StateJson.Copy(world).campaign.Validate();
                CampaignCacheChecks.Run(world);
                Debug.Log("CampaignChecks Ranger PASS");
                Finish("vendor_armor_help1");
                FactoryPreparation.CreateRegion(world,"workshop");
                var shop=Install("workshop");
                var floor=Install("workshop:back:1");
                GutsyChecks.CheckLevel(world,"workshop");
                CampaignWorkshopChecks.Run(world);
                var vents=floor.Where(p=>p.exitInPlace).ToArray();
                Check(floor.Length==16 && vents.Length==2 && floor.Where(p=>!p.exitInPlace).All(p=>
                    TravelRules.MatchesInterior(shop.Single(m=>m.id==p.arrivalPoint),p)),"Переходы между этажами цеха");
                var shopPhysics=TravelLanding.Preview(world,"workshop",RoomLayout.Load("workshop",world));
                foreach(var vent in vents)
                {
                    var landing=vent.LayerLanding();
                    var visitor=actor.Copy();
                    visitor.level=vent.level;
                    visitor.Position=vent.Arrival;
                    Check(vent.Rejection(visitor)==null && TravelRules.MatchesInterior(vent,landing) &&
                        landing.HasLanding(shopPhysics,Anatomy.Movement(visitor)) && !shop.Any(p=>p.id==landing.id),
                        "Односторонняя вентиляция "+vent.id);
                    TravelRules.Apply(visitor,vent.destination,shopPhysics,landing);
                    Check(visitor.Position==vent.Arrival && visitor.level=="workshop","Координаты выхода "+vent.id);
                }
                WorkshopLoadoutChecks.Prepare(world,actor,xp);
                CampaignWorkshopWalkChecks.Run(world,actor,Finish,()=>Visit("workshop","helpCampOk",onSite:true));
                Finish("vendor_armor_help2");
                // В штабе второй прыжок должен включить левитацию. Дожидаемся конца полёта в лагере.
                var effects=actor.progression.stimulants;
                var flightDose=effects.effects.Single(e=>e.id=="potion_fly");
                effects.Advance(flightDose.seconds,actor);
                Check(Stimulants.Add(actor.progression,"ableFly")==0,"Зелье полёта осталось после ожидания в лагере");
                Check(xp==324000 && !TravelRules.RegionOnMap(world,map,"hql"),"Донесение Оуку");
                Visit("covert","askari2");Finish(CouncilVisit.Invitation);
                Check(FactoryContentSources.EnterCampaignArea(world,actor,levelTime:2) &&
                    FactoryContentSources.EnterCampaignArea(world,actor,levelTime:4.1),"Переход в зал совета");
                Finish(CouncilVisit.Dialogue);
                Check(FactoryContentSources.EnterCampaignArea(world,actor,levelTime:7.2) && state.council==null,"Возврат с совета");
                Visit("src","steel");Finish("dialHelpCovert2");
                Check(TravelRules.RegionOnMap(world,map,"hql"),"Доступ в штаб Легиона");
                FactoryPreparation.CreateRegion(world,"hql");
                Install("hql");Install("hql:back:1");
                CampaignLegionWalkChecks.Run(world,actor,inventory);
                Visit("covert","askari2");Finish("dialHelpCovert3");
                Check(!ObserverDeparture.Offered(state),"Ранний разговор с Наблюдателем");
                Visit("covert","velvet");Finish("dialHelpCovert4");
                CampaignEnclaveChecks.OptionalFlight(world,actor,catalog);
                Check(xp==374000 && state.Done("storyHome",2) && state.objectives.ContainsKey("storyEncl"),"Начало задания Анклава");
                StateJson.Copy(world).campaign.Validate();
                Debug.Log("CampaignChecks Allies PASS");
                Check(TravelRules.RegionOnMap(world,map,"post") && !TravelRules.RegionOnMap(world,map,"comm"),"Охранный пост Анклава");
                FactoryPreparation.CreateRegion(world,"post");
                var border=Install("post").Single(p=>p.id=="post:onward");
                var scout=world.Find("post:1,0:postE2");
                Check(scout!=null && NpcPost.Guard(scout) && !border.Available(world),"Патруль до разговора");
                Visit("post","postStory1");
                var patrol=new EnclavePost(world,FactoryContentSources.Require(world,"post").GetComponent<FactoryLevelRoot>());
                Check(patrol.Step(world,2),"Вступление на посту");
                Finish("dialEncl1");
                patrol.Step(world,12);
                Check(!NpcPost.Guard(scout) && state.post?.alarm!=null,"Враждебность патруля");
                Visit("post","postStory3");Finish("dialEncl2");
                Check(border.Interactable(world,actor,FactoryContentSources.Require(world,"post").GetComponent<FactoryLevelRoot>().Prepared.Physics) && border.destination=="encl","Проход на базу");
                FactoryPreparation.CreateRegion(world,"encl");
                Install("encl");
                CampaignPowerChecks.Run(world,"encl");
                Check(world.actors.Any(n=>n.level=="encl" && n.actorType.StartsWith("encl",StringComparison.Ordinal)) &&
                    !world.actors.Any(n=>n.level=="encl" && n.actorType.StartsWith("raider",StringComparison.Ordinal)),"Гарнизон базы Анклава");
                var sky=Remains.RoomFormat.FactoryLayoutReader.Read(WorldFactories.Find(world,"encl").layout,"База Анклава");
                var upper=sky.Cells.Select(c=>WorldFactories.ExitRoom("encl",sky,c)).Where(id=>id!=null).ToArray();
                Check(upper.Length==2 && sky.Cell(0,7).Start && sky.Cells.Count(c=>c.Role==Remains.RoomFormat.FactoryCellRole.Checkpoint)==7,"Сетка Анклава");
                foreach(var path in upper)Check(Install(path).Any(p=>p.destination=="encl:stage:1" && p.Available(world)),"Командный пункт "+path);
                FactoryPreparation.CreateRegion(world,"comm");
                var centre=Install("comm");
                var hangar=Install("comm:back:1");
                CampaignWingChecks.Run(world);
                Check(hangar.Length==2 && hangar.All(p=>TravelRules.MatchesInterior(centre.Single(m=>m.id==p.arrivalPoint),p)),"Двери командного пункта");
                var windflow=world.Find(CampaignEnclave.Colonel);
                Check(windflow!=null && CampaignEnclave.Waiting(state,windflow.id),"Полковник");
                var supplyDoor=world.doors.Single(d=>d.campaignKey=="key_encl");
                int[] DepotLocks()=>CampaignKeys.EnclaveBoxes.Select(id=>world.containers.Single(c=>c.id==id).lockLevel).ToArray();
                var locksBefore=DepotLocks();
                CampaignKeys.UnlockDepot(world);
                Check(supplyDoor.switchLocked && DepotLocks().SequenceEqual(locksBefore),"Ключ или склад до допроса");
                Visit("comm","commStory0");Finish("dialEncl3");
                Check(ActorPresence.Hidden(windflow),"Полковник виден до сигнала");
                var arrivals=new Presentation.GuardArrivals();
                Check(!arrivals.Observe(windflow.id,windflow,"comm"),"Искры до появления полковника");
                Visit("comm",CampaignEnclave.Show);
                Check(!arrivals.Observe(windflow.id,windflow,"comm"),"Виндфлоу появился с искрами МТН");
                Check(!ActorPresence.Hidden(windflow) && !CampaignEnclave.Reveal(world) &&
                    !ActorPresence.Hidden(StateJson.Copy(world).Find(windflow.id)),"Появление Виндфлоу");
                CampArenaChecks.CheckAccess(world,actor,"bossencl",false);
                Visit("comm","commStory2");Finish("dialEncl4");
                CampArenaChecks.CheckAccess(world,actor,"bossencl",true);
                CampaignKeys.UnlockDepot(world);
                CampaignEnclaveChecks.Run(world);
                RangerShopChecks.CheckCaches(world);
                Check(supplyDoor.CanInteract && !supplyDoor.Locked && state.completed.Contains("storyEncl") && xp==474000,"Допрос и ключ Анклава");
                CampaignEnclaveChecks.AfterDeath(world,actor,catalog);
                Check(!ObserverDeparture.Offered(state) && ObserverDeparture.Visible(state),"Пропущенная первая встреча");
                Visit("covert","observer");Finish("dialEncl6");
                Visit("covert","velvet");Finish("dialVelvet5");
                Check(!CampaignEnclave.CanEnter(state,"dialVelvet6"),"Вторая реакция Велвет");
                Visit("covert","observer");Finish("dialWat2");
                CampaignEnclaveChecks.Flight(world,actor,true,0);
                Finish("dialWat3");
                Check(state.Done("storyHome",5) && !state.Done("storyHome",6),"Путь в Стойло Пи");
                StateJson.Copy(world).campaign.Validate();
                Debug.Log("CampaignChecks Enclave PASS");
                Check(TravelRules.RegionOnMap(world,map,"pi") && !TravelRules.RegionOnMap(world,map,"art"),"Возвращение в Стойло Пи");
                FactoryPreparation.CreateRegion(world,"pi");
                var residence=Install("pi");
                StableGuardChecks.Verify(world,"pi");
                StableResidentChecks.Run(world);
                Visit("pi","stablePi0");Finish("dialMen1");Finish("dialMen2");
                CampaignStorm.Apply(world,actor,"dialMen2");
                Check(state.completed.Contains("storyHome") && xp==574000 &&
                    !actor.inventory.Any(i=>i.definition is "item:kogit" or "item:amul_al" or "item:blackbook"),"Передача артефактов Наставнику");
                PiConversationChecks.Visit(world,actor);
                Check(residence.Count(p=>p.destination==CampaignStorm.PersonalRoom)==8,"Входы жилого сектора");
                Install(CampaignStorm.PersonalRoom);Visit(CampaignStorm.PersonalRoom,"stablePi1");Finish("roomLP");
                Visit("covert","velvet");Finish("dialStorm1");
                Visit("src","steel");Finish("dialStorm2");
                CampaignStorm.Apply(world,actor,"dialStorm2");
                TransformationChecks.CheckPartner(state,actor);
                Check(TravelRules.RegionOnMap(world,map,"art") && InventoryJournal.Count(actor,"item:potion_rat")==1,"План штурма");
                FactoryPreparation.CreateRegion(world,"art");
                Install("art");Install("art:back:1");
                GutsyChecks.CheckLevel(world,"art");
                FallsGarrisonChecks.CheckGuns(world,"art",13);
                FishChecks.CheckLevel(world,"art",10);
                CampaignFortChecks.Run(world);
                TransformationChecks.CheckFort(FactoryContentSources.Require(world,"art").GetComponent<FactoryLevelRoot>().Prepared.Physics);
                var shields=world.doors.Where(d=>d.level=="art" && d.campaignKey=="fortRocks2").ToArray();
                Check(shields.Length==3 && shields.All(d=>d.Blocks && !d.CanInteract),"Защита артиллерии");
                Visit("art","fortRocks1");
                Visit("art","fortRocks2");Finish("dialStorm3");
                CampaignStorm.Apply(world,actor,"dialStorm3");
                Check(shields.All(d=>!d.Blocks),"Отключение питания артиллерии");
                Visit("art","calam5");Finish("dialStorm4");
                Visit("src","steel");Finish("dialStorm5");Finish("dialStorm6");
                Check(xp==674000 && state.completed.Contains("storyStorm") && state.objectives.ContainsKey("storyFbattle"),"Оборона Стойла Пи");
                StateJson.Copy(world).campaign.Validate();
                Debug.Log("CampaignChecks Storm PASS");
                Check(TravelRules.RegionOnMap(world,map,"pi_atk") && !TravelRules.RegionOnMap(world,map,"pis") &&
                    !TravelRules.RegionOnMap(world,map,"pi"),"Оборона не заменила мирный вход");
                FactoryPreparation.CreateRegion(world,"pi_atk");
                var defense=Install("pi_atk").Single(p=>p.destination==CampaignFinal.Shelter);
                StableGuardChecks.Verify(world,"pi_atk");
                StableResidentChecks.CheckShelter(world);
                Check(!defense.Available(world),"Доступ в убежище до Наставника");
                Visit("pi_atk","stablePi2");Finish("dialFin1");
                CampaignFinal.OpenFields(world,"pi_atk","piF2");
                Check(!world.doors.Single(d=>d.campaignKey=="piF2").Blocks,"Поле перед Наставником");
                Visit("pi_atk","sc32");Finish("dialFin2");
                Visit("pi_atk","stablePi3");Finish("dialFin3");
                Check(defense.Available(world),"Заперт проход к учёным");
                var shelter=Install(CampaignFinal.Shelter).Single(p=>p.destination=="pis");
                Visit(CampaignFinal.Shelter,"stablePi4");Finish("dialFin4");Finish("dialFin5");Finish("alicornArmor");
                Check(shelter.Available(world),"Нет выхода на поверхность");
                FactoryPreparation.CreateRegion(world,"pis");
                var flight=Install("pis").Single(p=>p.destination=="thunder");
                PreplacedBodyChecks.Verify(world);
                Install("pis:back:1");
                Visit("pis","steel3");Finish("dialFB1");
                Visit("pis","askari4");Finish("dialFB2");
                foreach(var (npc,reply) in new[]{("steel3","dialFC1"),("askari4","dialFC2")})
                for(int repeat=0;repeat<2;repeat++)
                {
                    Visit("pis",npc);Finish(reply);
                    Check(!state.conversations.Contains(reply),"Фоновая реплика попала в журнал "+reply);
                }
                Visit("pis","calam6");Finish("dialFB3");
                Check(CampaignProgress.Pending(state,"pis")==null && !flight.Available(world),"Вылет без подтверждения");
                Visit("pis","calam6");Finish("dialFB4");
                Check(flight.Available(world),"Вылет к Тандерхеду");
                FactoryPreparation.CreateRegion(world,"thunder");
                var ship=Install("thunder").Single(p=>p.destination==CampaignFinal.Reactor);
                Check(!ship.Available(world),"Пропущен воздушный бой");
                void Defeat(string id,int hp,string dialogue)
                {
                    var target=world.Find(id);
                    Check(target!=null && target.health==hp && !CampaignProgress.RecordDefeat(world,target),"Живая цель "+id+" HP="+target?.health);
                    actor.level=target.level;
                    CampaignGunneryChecks.Run(world,CheckArmory(target.level),target.Copy());
                    Remains.Runtime.CharacterSelectionProbe.CheckStructureDamage(actor,target.Copy(),true);
                    Remains.Runtime.CharacterSelectionProbe.CheckStructureDamage(actor,target,false);
                    Check(CampaignProgress.RecordDefeat(world,target,levelTime:10) &&
                        !CampaignProgress.RecordDefeat(world,target,levelTime:10),"Поражение "+id);
                    if(id==CampaignFinal.ShipId)
                    {
                        var party=new[]{actor};
                        var scene=state.boarding;
                        StateJson.Copy(state).Validate();
                        Check(scene!=null && CampaignProgress.DialogueBusy(state,actor.level) &&
                            CampaignProgress.Pending(state,actor.level)==null &&
                            !CampaignProgress.Finish(state,actor.level,dialogue,catalog,out _,10.99) &&
                            !scene.Advance(world,party,10.99) && scene.Advance(world,party,11) &&
                            !scene.Advance(world,party,11) && CampaignProgress.Pending(state,actor.level)==dialogue,
                            "Секунда до разговора на борту");
                        var legacy=StateJson.Copy(state);
                        legacy.boarding=null;
                        Check(CampaignProgress.Finish(legacy,actor.level,dialogue,catalog,out _,11) &&
                            legacy.boarding?.phase==ThunderBoarding.Phase.Pulling,"Старое сохранение перед высадкой");
                    }
                    Finish(dialogue);
                }
                Defeat(CampaignFinal.ShipId,200000,"dialFB5");
                Check(!ship.Available(world),"Дверь в реактор до высадки");
                var reactorPanel=world.mechanismButtons.Single(b=>b.id==CampaignFinal.Control);
                Check(reactorPanel.doors.Count==4 && reactorPanel.trial.manual && reactorPanel.trial.action=="open","Кнопка ключа Анклава");
                CampaignBoardingChecks.Board(world,ship,reactorPanel);
                Check(ship.Available(world),"Дверь в реактор");
                Check(world.doors.Count(d=>reactorPanel.doors.Contains(d.id) && !d.Blocks)==4,"Открытие четырёх полей");

                var fall=Install(CampaignFinal.Reactor).Single(p=>p.destination=="grave");
                ExitLightChecks.CheckLevel(FactoryContentSources.Require(world,CampaignFinal.Reactor).GetComponent<FactoryLevelRoot>());
                Check(!fall.Available(world) && world.doors.Count(d=>d.level==CampaignFinal.Reactor && d.Blocks && d.campaignKey!=null)==2,"Защита реактора");
                Defeat(CampaignFinal.CoreId,5000,"dialFB6");
                Check(!world.doors.Any(d=>d.level==CampaignFinal.Reactor && d.Blocks && d.campaignKey!=null),"Два поля после разрушения реактора");
                CampaignBoardingChecks.Corridor(world,actor,fall);
                foreach(var line in new[]{"dialFB7","dialFB8"})
                {
                    Check(CampaignFinal.FallActive(state,actor.level) && !CampaignFinal.FallActive(state,"hub") &&
                        !CampaignFinal.FallActive(state,"thunder"),"Пауза только у реактора "+line);
                    Finish(line);
                }
                Check(!CampaignRoute.CanDepart(state,actor.level,CampaignFinal.LastLine) &&
                    !CampaignFinal.BeginDescent(state,"hub") && CampaignFinal.BeginDescent(state,actor.level) &&
                    !CampaignFinal.BeginDescent(state,actor.level),"Последняя сцена падения запущена вне очереди");
                var descending=StateJson.Copy(state);
                descending.Validate();
                Check(CampaignRoute.CanDepart(descending,actor.level,CampaignFinal.LastLine) &&
                    CampaignRoute.Departure(CampaignFinal.LastLine)=="grave","Спуск после загрузки");
                Finish(CampaignFinal.LastLine);
                Check(!state.descending && !CampaignFinal.FallActive(state,actor.level) && !CampaignFinal.BeginDescent(state,actor.level),"Повтор падения");
                Check(fall.Available(world),"Переход к эпилогу");
                FactoryPreparation.CreateRegion(world,"grave");Install("grave");
                // The endgame areas start below the surface and extend up through it.
                // Walk across the finished terrain instead of putting the player inside a solid cell.
                var grave=FactoryContentSources.Require(world,"grave").GetComponent<FactoryLevelRoot>().Prepared.Physics;
                TravelRules.Apply(actor,"grave",grave);
                var walk=new Remains.Gameplay.MovementController(grave);
                walk.PositionRecovered+=p=>throw new InvalidOperationException("Восстановление позиции на пути к эпилогу "+p.Position);
                foreach(string line in new[]{"dialEnd0","dial_endgame"})
                {
                    for(int step=0;step<1800;step++)
                    {
                        FactoryContentSources.EnterCampaignArea(world,actor,levelTime:step/60d);
                        if(CampaignProgress.Pending(state,"grave")!=null)break;
                        if(GraveOpening.Active(state,actor)!=null)
                        {
                            walk.Step(actor,Vector2.zero,false,1f/60);
                            continue;
                        }
                        walk.Step(actor,Vector2.left,false,1f/60);
                    }
                    Check(CampaignCheckpoints.Current(state,actor.id,"grave")=="dprtfHSNt9gOJFDV","Скрытая точка эпилога");
                    Check(CampaignProgress.Pending(state,"grave")==line,"Зона эпилога пешком "+line+" "+actor.Position);
                    if(line==GraveOpening.Dialogue)
                        Check(actor.facing==-1 && GraveOpeningChecks.InUniform(actor),"Поворот и форма у могилы");
                    Finish(line);
                    if(line==GraveOpening.Dialogue)
                    {
                        GraveOpening.Award(world,new[]{actor});
                        PiConversationChecks.Visit(world,actor);
                    }
                }
                Check(InventoryJournal.Count(actor,GraveOpening.Reward)==1,"Броня после эпилога");
                var finalSave=StateJson.Copy(world).campaign;finalSave.Validate();
                Check(xp==774000 && finalSave.completed.Contains("storyFbattle") && finalSave.conversations.Contains("dial_endgame") &&
                    finalSave.objectives["storyFbattle"].Count==5,"Эпилог, опыт "+xp);
                var omitted=CampaignCatalog.Load().MainQuests.Except(finalSave.completed).ToArray();
                Check(omitted.SequenceEqual(new[]{"toExit"}),"Не закрыты задания после пропуска обучения "+string.Join(", ",omitted));
                Debug.Log("CampaignChecks Final PASS");
            }
            finally{FactoryContentSources.Clear();}
        }

        // This checks the damage budget of confirmed contacts, without a test multiplier.
        // The spell run also debits both mana reserves and waits for recovery.
        // Pistol ammo, projectile travel, positioning and aim are outside this test.
        internal static ActorState CheckArmory(string level)
        {
            var actor=new ActorState {id="pilot",player=true,connected=true,health=100,mana=100,
                level="hub",weaponInventoryVersion=1,progression=new CharacterProgression()};
            foreach(string skill in new[]{"smallguns","energy","explosives","melee","magic"})
                actor.progression.skills[skill]=20;
            var personal=InventoryStacks.Add(actor,DebugItems.Create(OriginalWeaponIds.Runtime("a_fire",0),1));
            Check(WeaponInventory.Assign(actor,"1",personal.id,out _),"Личный слот");
            TravelRules.Apply(actor,"pis",new RoomLayout());
            Check(actor.inventory.Count==6 && ItemShortcuts.Get(actor,"1")==personal,"Личные ячейки при получении брони");
            foreach(var item in actor.inventory.Where(i=>CampaignArmory.Issued(i.id)))
            {
                Check(!ContainerAccess.VisibleTo(actor,item) && ModelParts.Yield(actor,item)==0 &&
                    WorkbenchRepair.Preview(actor,item)==null,"Передача или разбор оружия "+item.definition);
                Check(WeaponInventory.Select(actor,item.id,out string reason),"Выбор "+item.definition+" "+reason);
                var def=WeaponCatalog.Get(item.definition);
                Check(WeaponAmmunition.SpendHostShot(actor,def,out reason),"Выстрел "+item.definition+" "+reason);
                if(!def.UsesMagazine)continue;
                Check(def.unlimitedReserve && def.reloadSeconds>0 && string.IsNullOrEmpty(def.ammo) &&
                    WeaponAmmunition.CompleteReload(actor,def) && item.weaponState.rounds==def.magazineSize &&
                    actor.inventoryUses.Count==0,"Перезарядка костюма "+item.definition);
            }
            var gun=actor.inventory.Single(i=>CampaignArmory.Issued(i.id) && i.definition==personal.definition);
            Check(WeaponInventory.Select(actor,gun.id,out _),"Выбор пулемёта");
            gun.weaponState.rounds=12;
            var snapshot=actor.Copy();
            CampaignArmory.Reconcile(snapshot);
            TravelRules.Apply(snapshot,level,new RoomLayout());
            Check(snapshot.inventory.Count==6 && WeaponInventory.Selected(snapshot)?.id==gun.id &&
                WeaponInventory.Selected(snapshot).weaponState.rounds==12,"Потерян магазин при переходе");
            var exit=snapshot.Copy();
            TravelRules.Apply(exit,"grave",new RoomLayout());
            Check(exit.inventory.Single().id==personal.id && exit.weaponShortcuts.Single().item==personal.id &&
                exit.weapon==null && exit.equippedWeaponItem==null,"Оружие брони после финала");
            return snapshot;
        }

        public static void CheckAirspace()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            Vector2? deck=null;
            foreach(bool expanded in new[]{true,false})
            {
                var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                FactoryPreparation.CreateRegion(world,"thunder");
                var record=WorldFactories.Find(world,"thunder");
                Check(record.expandedSky,"Новый корабль без воздушной арены");
                if(!expanded)record.expandedSky=false;
                world=StateJson.Copy(world);
                try
                {
                    LevelTimeMigration.Prepare(world,new[]{"thunder"});
                    FactoryContentSources.Prepare(world,"thunder");
                    var root=FactoryContentSources.Require(world,"thunder");
                    var batch=RoomContentBatch.Read(root,"thunder");
                    var arrival=TravelLanding.Preview(world,"thunder",RoomLayout.Load("thunder",world),batch);
                    var pilotHull=Anatomy.Movement("pony");
                    Check(TravelPoint.LandingRejection(arrival,pilotHull,null)==null &&
                        arrival.IsOpenSkyAt(new Vector2(arrival.spawnX,arrival.spawnY)),"Хост отклонил прибытие в небо");
                    RoomContentInstaller.Apply(world,batch);
                    var layout=root.GetComponent<FactoryLevelRoot>().Prepared.Physics;
                    var spawn=new Vector2(layout.spawnX,layout.spawnY);
                    var sky=layout.BoundsAt(spawn);
                    var hull=Anatomy.Movement("pony");
                    var entry=FactoryArrival.BoardingPoint(world);
                    Check(layout.IsOpenSkyAt(spawn) && TravelPoint.LandingRejection(layout,hull,null)==null &&
                        entry.HasLanding(layout,hull) && entry.HasLanding(arrival,hull) &&
                        !arrival.IsOpenSkyAt(entry.Arrival) && !layout.IsOpenSkyAt(entry.Arrival) &&
                        !sky.Contains(entry.Arrival),"Небо и палуба "+sky+" "+entry.Arrival);
                    Check((sky.size-new Vector2(38.4f,20)*(expanded?3:1)).sqrMagnitude<.000001f &&
                        (deck==null || deck.Value==entry.Arrival),"Сместилась высадка "+entry.Arrival);
                    deck=entry.Arrival;
                    foreach(var door in root.GetComponentsInChildren<RoomTravelPointAuthoring>())
                        Check(door.StableId!="thunder:entrance:hub-exit","В небе появилась дверь в лагерь "+door.transform.position);
                    AirspaceCameraChecks.Run(layout,sky,spawn,entry.Arrival);
                    if(expanded)
                    {
                        Check(Mathf.Abs(sky.yMax-spawn.y-18.4f)<.001f,"Исходная высота "+spawn);
                        var pilot=CheckArmory("thunder");
                        pilot.Position=spawn;
                        world.actors.Add(pilot);
                        CampaignGunneryChecks.Run(world,pilot,world.Find(CampaignFinal.ShipId).Copy());
                    }
                    else
                    {
                        ThunderFlightChecks.Run(world.Find(CampaignFinal.ShipId).Copy(),layout);
                        ThunderBatteryChecks.Exercise(world.Find(CampaignFinal.ShipId).Copy(),layout);
                    }
                    Debug.Log($"Airspace PASS {sky}, вход {spawn}, палуба {deck}.");
                }
                finally{FactoryContentSources.Clear();}
            }
        }

        private static void CheckSuit()
        {
            var hero=new ActorState {id="test-suit",player=true,level="hub",health=60,radiation=10,
                progression=new CharacterProgression {manaHealthFraction=.5}};
            var rules=ProgressionCatalog.Original;
            float baseDamage=rules.ActorWeaponMultiplier(hero,"pistol");
            var room=new RoomLayout();
            TravelRules.Apply(hero,"pis",room);
            Check(CampaignSuit.Active(hero) && PlayerRadiation.FullHealth(hero)==500 && hero.health==300 &&
                hero.radiation==50 && Mathf.Approximately(rules.ActorWeaponMultiplier(hero,"pistol"),5*baseDamage),"Эффект брони в бою");
            var world=new WorldState {campaign=new CampaignState()};
            var pilot=Remains.Serialization.StateJson.Copy(hero);
            pilot.connected=true;
            pilot.organs=new OrganHealth {blood=90,legs=110,torso=80,head=120};
            pilot.organs.Sync(pilot.progression);
            pilot.poison=15;pilot.poisonElapsed=.5;
            pilot.progression.stimulants=new Stimulants();
            pilot.progression.stimulants.effects.Add(new Stimulants.Active{id="drunk",rank=1,seconds=60});
            pilot.progression.stimulants.dependence.Add("drug",100);
            Check(!CampaignSuit.Equip(world,pilot),"Лечение до получения брони");
            world.campaign.conversations.Add("alicornArmor");
            Check(CampaignSuit.Equip(world,pilot) && pilot.health==300 && pilot.radiation==0 &&
                pilot.poison==0 && pilot.poisonElapsed==0 && !pilot.organs.Injured &&
                pilot.progression.stimulants.effects.Count==0 && pilot.progression.stimulants.dependence.Count==0 &&
                !pilot.progression.perks.ContainsKey("trauma_legs") && pilot.progression.manaHealthFraction==1,
                "Первое надевание брони аликорна");
            pilot.radiation=37;
            world.campaign=Remains.Serialization.StateJson.Copy(world.campaign);
            Check(!CampaignSuit.Equip(world,pilot) && pilot.radiation==37,"Повторное лечение после загрузки");
            var guest=Remains.Serialization.StateJson.Copy(pilot);guest.id="guest-suit";
            Check(CampaignSuit.Equip(world,guest) && guest.radiation==0 && world.campaign.suitRecipients.Count==2,
                "Броня опоздавшего участника");
            Check(CampaignSuit.Regenerate(hero,1) && hero.health==315,"Восстановление брони");
            Check(ManaHealth.Regenerate(hero,1,1) && Mathf.Approximately(ManaHealth.Current(hero.progression),203),"Восстановление магии брони");
            TravelRules.Apply(hero,"thunder",room);
            Check(hero.health==315 && CampaignSuit.Bonus(hero,"alicornSkin")==10,"Повторное применение брони");
            hero.progression.skills["repair"]=20;
            hero.progression.skills["medic"]=20;
            Check(CampaignSuit.Bonus(hero,"alicornSkin")==20 && CampaignSuit.Regenerate(hero,1) &&
                hero.health==345,"Влияние ремонта и медицины на броню");
            var saved=StateJson.Copy(hero);
            TravelRules.Apply(saved,"grave",room);
            Check(!CampaignSuit.Active(saved) && saved.health==69 && saved.radiation==10 &&
                Mathf.Approximately(rules.ActorWeaponMultiplier(saved,"pistol"),baseDamage) &&
                !CampaignSuit.Regenerate(saved,1),"Броня не снята в эпилоге");
            TravelRules.Apply(hero,"hub",room);
            Check(hero.health==saved.health && hero.radiation==saved.radiation,"Выход в лагерь в броне");
            Debug.Log("CampaignChecks Suit PASS");
        }

        public static void CheckDecorLightZones()
        {
            ExitLightChecks.Run();
            var catalog=FactoryCatalogAsset.ForLand("thunder");
            var file=catalog.Templates["remains:thunder:room_2_2_1"];
            var deco=file.Decor.Single(d=>d.Type=="remains:decor:lcyan");
            var definition=catalog.Definitions.Require(deco.Type,file.Template);
            const int w=192,h=100;
            var room=new TemplateLevelRoom(2,2,file,default,new Vector2(3,2));
            var seeds=Presentation.DecorLightZones.Raster(room,deco,definition,.25f,w,h);
            var field=new Presentation.GridLightField(w,h,.25f,new float[w*h]);
            field.Solve(seeds);
            // x=18..30 and y=3..19 cells. The centre is at (22.2, 10.8) in this fixture.
            var mid=field.Pixels[43*w+88];
            Check(mid.g>.45f && mid.g<=.5f && mid.b>.4f && mid.r==0 && field.Pixels[0].g==0,
                $"Цвет, яркость или положение зоны реактора {mid}");
            var mirrored=new TemplateLevelRoom(2,2,file,default,Vector2.zero,true);
            var patch=new Remains.RoomFormat.RoomDecor {Id="mirror",Type=deco.Type,X=3,Y=6};
            patch.Params.Add("w","4");patch.Params.Add("h","2");patch.Params.Add("a","0.25");
            var mask=Presentation.DecorLightZones.Raster(mirrored,patch,definition,.25f,w,h);
            Check(mask.Length>0 && mask.All(s=>s.Index%w>=131 && s.Index%w<144 && s.Radiance.g<=.25f),
                "Зеркальная световая зона или яркость размещения");
            Debug.Log($"Цветная зона реактора PASS, ячеек {seeds.Length}, центр {mid}");
        }
        private static void CheckSky(Remains.RoomFormat.RoomLightingTable table)
        {
            foreach(var id in Presentation.SkyLight.Horizons)
                Check(table.WindowRadiance.ContainsKey(id) &&
                    GameAssets.Load<SpriteRenderer>("Presentation/CampaignSkies/"+id)?.sprite!=null,"Горизонт "+id);
            const int w=90,h=12;
            var walls=new float[w*h];
            for(int y=0;y<h;y++)walls[y*w+40]=1;
            var sky=new RectInt(0,0,41,h);
            var all=new RectInt(0,0,w,h);
            var light=new Color(.40f,.48f,.64f);
            var seeds=new System.Collections.Generic.List<Presentation.GridLightSeed>();
            Presentation.SkyLight.Emit(sky,all,light,w,walls,seeds);
            var field=new Presentation.GridLightField(w,h,.2f,walls);
            field.Solve(seeds);
            Check(field.Pixels[6*w+38].b>.5f && field.Pixels[6*w+41].b==0,"Небо освещает площадку до стены");
            var dirty=new RectInt(40,6,1,1);
            walls[6*w+40]=0;
            seeds.Clear();
            Presentation.SkyLight.Emit(sky,field.AffectedRegion(dirty),light,w,walls,seeds);
            field.Update(seeds,dirty);
            Check(field.Pixels[6*w+41].b>0,"Проём пропускает свет неба");
        }
        public static void Run()
        {
            var catalog=CampaignCatalog.Load();
            var portraits=DialoguePortraits.Load();
            int portraitLines=0;
            foreach(var pair in catalog.conversations)
                foreach(string who in pair.Value.speakers)
                {
                    if(string.IsNullOrEmpty(who))continue;
                    var rect=portraits.Resolve(who,false);
                    Check(rect.width>0 && rect.height>0 && portraits.Resolve(who,true)==
                        (who.StartsWith("lp",StringComparison.Ordinal)?portraits.Resolve("lpa",false):rect),
                        $"Портрет {pair.Key}, {who}");
                    portraitLines++;
                }
            Check(portraitLines>0 && portraits.Resolve("",false)==default &&
                portraits.Resolve("slaver1",false)!=portraits.Resolve("slaver3",false),"Разговор в Стойле 88, смена портрета");
            Debug.Log($"DialoguePortraits PASS, реплик с портретом {portraitLines}.");
            TransformationChecks.Run();
            CheckSuit();
            var inventoryArt=new Remains.Presentation.InventoryArtwork();
            foreach(var weapon in GameAssets.Load<WeaponAssetCatalog>("Content/WeaponCatalog").AllAssets())
            {
                if(!WeaponCatalog.Get(weapon.Id).CastFromHorn)continue;
                var icon=inventoryArt.Require(weapon.Id);
                Check(icon==weapon.ShotAnimation.LoadFrameNow(0) && icon!=weapon.Presentation.ResolveRestSprite(),
                    "Значок заклинания "+weapon.Id);
            }
            var rooms=FactoryCatalogAsset.ForLand("begin");
            var lighting=Remains.RoomFormat.RoomLightingTable.Read(rooms.Lighting.text,rooms.Lighting.name);
            CheckSky(lighting);
            CheckDecorLightZones();
            foreach(var definition in rooms.Definitions.Items.Values)
                if(definition.Kind==Remains.RoomFormat.RoomDefinitionKind.Object)
                {
                    double transmission=lighting.ObjectTransmittance(definition,2);
                    Check(transmission>=0 && transmission<=1,"Пропускание света "+definition.Id);
                }
            Check(catalog.quests.Count==57 && catalog.MainQuests.Count()==15 && catalog.conversations.Count==259,"Каталог Graphic Update");
            var free=NewGameWorld.Create(104);
            Check(!StateJson.ToJson(free).Contains("\"campaign\"") && CampaignProgress.Pending(free.campaign,"hub")==null,"Свободный мир");
            var intent=SessionStartupIntent.NewWorld(WorldMode.StorySkipIntro);
            var world=NewGameWorld.Create(104,intent.NewWorldMode);
            int total=0;
            foreach(string id in new[]{"storyDial1","rblDialM","vendor_bar_hi","vendor_bar_task"})
            {
                var state=world.campaign;
                Check(!CampaignProgress.Finish(state,"factory:1",id,catalog,out _),"Чужая локация");
                Check(!CampaignProgress.Finish(state,"hub","storyDial2",catalog,out _),"Пропуск этапа");
                string level="hub";
                if(CampRooms.SpeakerFor(id) is {} contact)
                {
                    Check(CampRooms.Ask(state,contact),id);
                    level=CampRooms.Bar;
                }
                Check(CampaignProgress.Finish(state,level,id,catalog,out int amount),id);
                total+=amount;
                Check(!CampaignProgress.Finish(state,level,id,catalog,out _),"Двойное подтверждение "+id);
                var copy=ValidatedStateCopy.Copy(world.campaign);
                Check(copy.Done("storyContact",1)==state.Done("storyContact",1) &&
                    !ReferenceEquals(state.conversations,copy.conversations) &&
                    !ReferenceEquals(state.objectives["storyMain"],copy.objectives["storyMain"]),"Копирование тика "+id);
                var snapshot=RecoverySnapshot.FromWorld(world);
                var received=RecoverySnapshot.FromReceived(snapshot.Json);
                Check(WorldSummary.From(received).campaign && snapshot.Id==received.Id,"Передача мира "+id);
                SessionStartupIntent.Continue(received).RequireLoad(received,false);
                world=StateJson.FromJson<WorldState>(received.Json);
                Check(world.campaign.conversations.Contains(id),"Продолжение "+id);
            }
            Check(total==1000 && world.campaign.completed.Count==1 && world.campaign.Done("storyMain",1)
                && world.campaign.objectives.Count==3 && free.campaign==null,"Итог визита в лагерь");
            var path=Path.GetTempFileName();
            try
            {
                File.WriteAllText(path,StateJson.ToJson(world));
                Check(WorldFileSummary.Read(path).campaign,"Режим в списке миров");
                File.WriteAllText(path,StateJson.ToJson(free));
                Check(!WorldFileSummary.Read(path).campaign,"Старая копия");
            }
            finally{File.Delete(path);}
            var originals=LocalizationEditorSettings.GetStringTableCollection("Remains.Original");
            var ui=LocalizationEditorSettings.GetStringTableCollection("Remains.UI");
            int labels=0;
            foreach(string code in new[]{"ru","en","uk","zh-Hans","zh-Hant","pl","de","es","ja"})
            {
                var table=(StringTable)originals.GetTable(code);
                foreach(var key in new[]{"title","story","free","storyHint","freeHint"})
                    Check(!string.IsNullOrWhiteSpace(((StringTable)ui.GetTable(code)).GetEntry("ui.mode."+key)?.LocalizedValue),code+" "+key);
                void Require(string key)
                {
                    Check(!string.IsNullOrWhiteSpace(table.GetEntry(key)?.LocalizedValue),code+" "+key);
                    labels++;
                }
                Require(Remains.Presentation.GraveOpeningView.Key);
                const string mentor=Remains.Presentation.MentorVisitView.Key;
                Require(mentor);
                var caption=table.GetEntry(mentor).LocalizedValue;
                Check(caption.Contains("@lp") && caption.IndexOf("@lp",StringComparison.Ordinal)==caption.LastIndexOf("@lp",StringComparison.Ordinal),
                    "Подстановка имени в рассказе Наставнику "+code);
                foreach(var key in new[]{"txt:perkLevit[0]/n[0]","txt:trLevit[0]/n[0]","txt:trExit[0]/n[0]"})
                {
                    Require(key);
                    var hint=Remains.Presentation.TunnelLessonHints.Format(table.GetEntry(key).LocalizedValue,"JumpKey");
                    Check(hint.Contains("JumpKey")==key.Contains("trLevit") && !hint.Contains("@1") && !hint.Contains("[br]"),
                        "Подстановка клавиши "+code+" "+key);
                }
                foreach(var key in new[]{"item:potion_rat[0]/info[0]","eff:potion_rat[0]/info[0]","eff:potion_rat[0]/n[0]"})Require(key);
                foreach(var key in new[]{"gui:end_norm[0]/n[0]","gui:end_good[0]/n[0]","gui:opt1[0]/n[0]","map:begin[0]/n[0]","map:surf[0]/n[0]","map:begin[0]/info[0]","map:surf[0]/info[0]","map:mtn[0]/n[0]",
                    "map:random_canter[0]/n[0]","map:random_canter[0]/info[0]","map:minst[0]/n[0]","map:minst[0]/info[0]",
                    "map:bunker[0]/n[0]","map:bunker[0]/info[0]","gui:required[0]/n[0]","map:src[0]/n[0]","map:src[0]/info[0]","unit:mchavi[0]/n[0]","unit:steel[0]/n[0]",
                    "map:stable_pi_atk[0]/n[0]","map:stable_pi_surf[0]/n[0]","map:thunder[0]/n[0]","map:grave[0]/n[0]",
                    "unit:sc1[0]/n[0]","unit:sc2[0]/n[0]","unit:sc3[0]/n[0]","unit:sc4[0]/n[0]",
                    "map:stable_pi[0]/n[0]","map:stable_pi[0]/info[0]","map:art[0]/n[0]","map:art[0]/info[0]",
                    "unit:vendor_cook[0]/n[0]","unit:vendor_maps[0]/n[0]",
                    "unit:mentor[0]/n[0]","unit:vendor_sr[0]/n[0]","unit:vendor_zebr[0]/n[0]",
                    "map:post[0]/n[0]","map:post[0]/info[0]","map:random_encl[0]/n[0]","map:random_encl[0]/info[0]",
                    "map:comm[0]/n[0]","map:comm[0]/info[0]","unit:encl2[0]/n[0]","unit:encl3[0]/n[0]","unit:colonel[0]/n[0]",
                    "map:workshop[0]/n[0]","map:workshop[0]/info[0]","map:hql[0]/n[0]","map:hql[0]/info[0]",
                    "unit:watcher[0]/n[0]","unit:velvet[0]/n[0]","unit:zeb1[0]/n[0]","unit:zeb2[0]/n[0]","unit:zeb3[0]/n[0]","unit:zeb4[0]/n[0]",
                    "map:random_mbase[0]/n[0]","map:random_mbase[0]/info[0]","map:covert[0]/n[0]","map:covert[0]/info[0]",
                    "armor:amul_expl[0]/n[0]","armor:amul_expl[0]/info[0]","armor:amul_fire[0]/n[0]","armor:amul_fire[0]/info[0]",
                    "unit:patient[0]/n[0]","unit:vendor_expl[0]/n[0]","unit:vendor_mech[0]/n[0]","unit:vendor_mage[0]/n[0]","unit:cold[0]/n[0]","unit:vendor_weapon[0]/n[0]","unit:vendor_armor[0]/n[0]","unit:askari[0]/n[0]",
                    "map:random_mane[0]/n[0]","map:random_mane[0]/info[0]","map:mtn[0]/info[0]",
                    "unit:alicorn1[0]/n[0]","unit:alicorn2[0]/n[0]","unit:alicorn3[0]/n[0]","unit:bossalicorn[0]/n[0]",
                    "map:raiders[0]/n[0]","map:raiders[0]/info[0]","map:core[0]/n[0]","map:core[0]/info[0]",
                    "map:garages[0]/n[0]","map:garages[0]/info[0]","unit:ranger[0]/n[0]",
                    "map:nio[0]/n[0]","map:nio[0]/info[0]","unit:mainframe[0]/n[0]","unit:vendor_medic[0]/n[0]",
                    "unit:calam2[0]/n[0]","obj:term[0]/n[0]","unit:raider2[0]/n[0]"})Require(key);
                foreach(var id in System.Linq.Enumerable.Concat(world.campaign.conversations,new[]{"begDial","begDialCP",
                    "begDialLevit","begDialExit",TunnelCharge.Dialogue,"begDialPodkradun","begDialWater","begDialBloat2","surfDialFirst",
                    "surfDialNora","surfDialSome","surfDialHello","surfDialKill","dialCalam1","dialCalam2",
                    FallsSprings.Warning,FallsSprings.Sewer,FallsSprings.Approach,FallsSprings.Butch,FallsSprings.Overseer,FallsSprings.Stable,
                    "dialCalam3","dialCalam4","dialCalam5","vendor_cook_hi","vendor_maps_key","dialEnd_vendor_bar",
                    "vendor_medic_hi","vendor_mech_hi","vendor_mage_hi","vendor_weap_hi","vendor_expl_hi","vendor_armor_hi",
                    "vendor_medic_new1","vendor_weap_new1","vendor_armor_new1","vendor_armor_new2","vendor_expl_new1","vendor_expl_new2",
                    "vendor_mech_autodoc_rep","vendor_expl_sapper","vendor_armor_chitin","vendor_armor_expl","vendor_armor_power",
                    "dialEnd_vendor_armor","dialEnd_vendor_mage",CampDialogue.ZebraIntro,CampDialogue.ZebraEnding,
                    "plantNextLevel","plantNio","nioDial1",
                    "storyDial2","velvetDial1","velvetDial2","velvetDial3","vendor_bar_stable","stableDialKogit","storyDial3","meetDial1","meetDial2",
                    "dialCanter6","dialCanter7","dialCanter8","maneMtn","canterNextLevel","vendor_bar_mane","maneNextLevel","dialAlicorn1","dialAlicorn2","maneDialAmul",
                    "dialCanter1","dialCanter3",Transmitter.Intro,"dialCanter5","dialMinst1","dialMinst2","dialMinst3","dialRanger1",
                    "vendor_weapon_quest1","vendor_weapon_quest2","vendor_armor_quest3","vendor_armor_quest4","dialReadyToGo","dialRanger2","dialRanger3","dialRanger4","dialRanger5","dialRanger6","termTextBunker","dialRanger9","dialRanger7","dialRanger8",
                    "vendor_armor_help1","dialHelpCamp1","dialHelpCamp2","dialHelpCamp3","vendor_armor_help2",
                    "dialHelpCovert1","dialSoviet","dialHelpCovert2","dialHelpCovert3","dialHelpCovert4",
                    "dialEncl1","dialEncl2","dialEncl3","dialEncl4","dialEncl5","dialEncl6","dialWat1","dialWat2","dialWat3","dialMen1","dialMen2","roomLP",
                    "dialStorm1","dialStorm2","dialStorm3","dialStorm4","dialStorm5","dialStorm6",
                    "velvetDial6","surfDialNote","slNote1",CampaignSearch.SharpDialogue,"stableDialNote2","slNote2",ZebraEncounter.Dialogue,ZebraEncounter.Welcome,"dialVelvet1",
                    "dialFin1","dialFin2","dialFin3","dialFin4","dialFin5","alicornArmor","dialFB1","dialFB2","dialFB3",
                    "dialFB4","dialFB5","dialFB6","dialFB7","dialFB8","dialFB9","dialEnd0","dial_endgame",CampaignOrders.BlasterReport,
                    RangerOrders.Offer,RangerOrders.Report,RangerOrders.Pickup,
                    CampaignPatient.Intro,CampaignPatient.Novice,CampaignPatient.Diagnosis,CampaignPatient.Doctor,CampaignPatient.Injection,
                    CampaignPatient.Report,CampaignPatient.Waiting,CampaignPatient.Missing,CampaignPatient.Awake,
                    AutoDocRepair.Offer,AutoDocRepair.Report,AutoDocRepair.Novice,AutoDocRepair.Inspect,AutoDocRepair.Missing,
                    AutoDocRepair.Repaired,AutoDocRepair.Expert,CampaignOrders.DataOffer,CampaignOrders.DataReport,
                    CampaignHunts.AntOffer,CampaignOrders.SapperOffer,CampaignOrders.SapperReport,
                    CampaignOrders.BooksOffer,CampaignOrders.BooksReport,CampaignOrders.ToolsOffer,CampaignOrders.DrinksOffer,CampaignCaptives.Intro,CryoTrial.Offer,CryoTrial.Report}).Concat(PiConversations.All.Select(t=>t.Dialogue)))
                {
                    var dialogue=catalog.conversations[id];
                    foreach(var who in dialogue.speakers.Distinct())
                        Remains.Presentation.CampaignText.Speaker(id,who,"Проверка",key=>{Require(key);return key;});
                    if(dialogue.title)Require($"txt:{id}[0]/n[0]/t[0]");
                    for(int i=0;i<dialogue.speakers.Length;i++)Require($"txt:{id}[0]/n[0]/r[{i}]");
                }
                var lines=catalog.conversations[CampaignSearch.SharpDialogue].speakers;
                Check(lines.Length==10 && GameLocalization.DialogueVariant("а|б")=="б",code+" варианты реплик");
                for(int i=0;i<lines.Length;i++)
                {
                    var raw=table.GetEntry($"txt:{CampaignSearch.SharpDialogue}[0]/n[0]/r[{i}]").LocalizedValue;
                    var text=GameLocalization.DialogueVariant(raw);
                    Check(!string.IsNullOrWhiteSpace(text) && !text.Contains("|"),code+" разговор у робота, реплика "+i);
                }
                foreach(var id in world.campaign.objectives.Keys.Concat(catalog.quests.Where(p=>p.Value.side).Select(p=>p.Key)).Concat(new[]{"toExit","storyStable","storyMeet","storyMane","storyCanter","storyHome","storyRanger","storyHelpCamp","storyHelpCovert","storyEncl","storyStorm","storyFbattle"}))
                {
                    Require($"txt:{id}[0]/n[0]");
                    if(id!=GearHunt.Id)Require($"txt:{id}[0]/info[0]");
                    foreach(var step in catalog.quests[id].steps)Require($"txt:{id}{step.number}[0]/n[0]");
                }
            }
            Debug.Log($"CampaignChecks PASS, строк лагеря {labels}, опыт {total}.");
        }
    }
}
