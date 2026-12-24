using System.Collections;
using System.Linq;
using Mirror;
using Remains.Content;
using Remains.Gameplay;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        private IEnumerator LeaveWorld()
        {
            if(!runtime.Hud.PauseMenu.IsOpen)runtime.Hud.ToggleMenu();
            yield return null;
            var pause=runtime.Hud.GetComponentInChildren<PauseMenuView>(true);
            if(HoundProbe && NetworkServer.active)
            {
                Require(pause.FriendlyFire.isActiveAndEnabled && pause.FriendlyDecision.isActiveAndEnabled,
                    "В меню хозяина пропали настройки дружественного огня.");
                Debug.Log($"HoundMenuPair PASS {runtime.Session.LocalActor.character}, доступны обе настройки хозяина");
            }
            yield return UiPointerProbe.Click(Rect(pause.Leave));
            yield return Until(()=>!NetworkClient.active && !NetworkServer.active && runtime.Session.LocalActor==null &&
                runtime.Hud.WorldDescriptionReady);
        }

        // A shot ledger with real damage and magazine costs. Time is virtual,
        // contacts are aimed at the hull. This does not test projectile flight.
        public static void CheckStructureDamage(ActorState shooter,ActorState target,bool magic)
        {
            string key=magic?OriginalWeaponIds.Runtime("mbul",0):"pistol";
            var definition=WeaponCatalog.Get(key);
            var recovery=new Gameplay.MagicRecovery();
            float acceleration=TelekinesisSettings.Load().recoveryAcceleration;
            if(magic)
            {
                shooter=new ActorState {id="caster",connected=true,player=true,health=100,
                    level=target.level,mana=100,weaponInventoryVersion=1,
                    progression=new CharacterProgression {experience=(int)CharacterProgression.ExperienceForNextLevel(1)}};
                var spell=DebugItems.Create(key,1);
                shooter.inventory.Add(spell);
                Require(WeaponInventory.Select(shooter,spell.id,out var reason),"Выбор заклинания "+reason);
            }
            var hull=Anatomy.Movement(target);
            var center=target.BodyPosition+Vector2.up*(hull.height*.5f);
            var hit=new AttackEvent
            {
                attacker=shooter.id,sourcePlayer=true,level=shooter.level,weapon=key,
                originX=center.x-hull.width,originY=center.y,endX=center.x,endY=center.y
            };
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            int count=0;
            double seconds=0;
            while(!target.down)
            {
                if(magic)
                {
                    for(int step=0;step<600;step++)
                    {
                        if(step/30f>=definition.cooldown && WeaponAmmunition.CanSpendShot(shooter,definition,out _))break;
                        seconds+=1d/30;
                        recovery.Step(shooter,false,acceleration,1f/30);
                        ManaHealth.Regenerate(shooter,1d/30,seconds);
                    }
                    Require(WeaponAmmunition.SpendHostShot(shooter,definition,out string error),"Расход магии "+error);
                }
                hit.progressionDamageMultiplier=ProgressionCatalog.Original.ActorWeaponMultiplier(shooter,key);
                hit.id="structure:"+count++;
                float before=target.health;
                bool contact=AttackScope.CanAffect(hit,target,false) && Anatomy.Contact(target,hit)!=null;
                Require(contact && receiver.Apply(target,hit,contact) && target.health<before &&
                    !receiver.Apply(target,hit,contact),"Урон по "+target.id+" на попадании "+count);
            }
            Require(target.health==0 && count>1,"Разрушение цели "+target.id);
            Debug.Log($"CampaignChecks Hits PASS {target.id}, weapon={key}, hits={count}, scale={hit.progressionDamageMultiplier}, recoveryTest={seconds:F1}s");
        }

        // An area's origin can be buried under the floor, e.g. exit_plant spans 23 cells vertically.
        // Prefer standing on the authored terrain. Some zones are crossed during flight or a fall.
        public static Vector2 Approach(FactoryLevelRoot source,FactoryPlacedObject point,ActorState actor)
        {
            var terrain=source.Prepared.Physics;
            var hull=Anatomy.Movement(actor);
            var origin=point.Position;
            var area=point.Source.Type=="remains:obj:area"?CampaignAreas.AreaBounds(point):
                new Rect(origin.x-.8f,origin.y,1.6f,1.6f);
            float step=(float)point.Room.Template.Cell/4;
            area.xMin-=CampaignAreas.HorizontalReach;
            area.xMax+=CampaignAreas.HorizontalReach;
            int below=Mathf.FloorToInt(CampaignAreas.VerticalReach/step);
            int across=Mathf.CeilToInt(Mathf.Max(origin.x-area.xMin,area.xMax-origin.x)/step);
            for(int pass=0;pass<2;pass++)
            for(int y=0;y<=Mathf.CeilToInt(area.height/step)+below;y++)
            for(int x=0;x<=across*2;x++)
            {
                var position=origin+new Vector2((x%2==0?1:-1)*((x+1)/2)*step,
                    y<=below?-y*step:(y-below)*step);
                if(position.x<area.xMin || position.x>area.xMax ||
                    !ActorTerrainMotion.IsClear(terrain,hull,position) ||
                    pass==0 && !ActorTerrainMotion.SupportedByStaticSurface(terrain,hull,position))continue;
                if(pass!=0)Debug.Log($"Проверка кампании в воздухе {point.Id} {position}");
                return position;
            }
            throw new System.InvalidOperationException($"Нет места для проверки {point.Id} около {origin}.");
        }

        private IEnumerator Campaign()
        {
            var hud=runtime.Hud;
            var session=runtime.Session;
            bool goodEnding=System.Environment.GetEnvironmentVariable("REMAINS_TEST_GOOD_ENDING")=="1";
            bool workshop=runtime.Options.Smoke=="characters-campaign" &&
                System.Environment.GetEnvironmentVariable("REMAINS_TEST_GUTSY")=="1";
            bool doorTrap=runtime.Options.Smoke=="characters-campaign" &&
                System.Environment.GetEnvironmentVariable("REMAINS_TEST_DOOR_TRAP")=="1";
            if(workshop || doorTrap || CheckSearch || CheckUltra || CheckDrone || CheckAlicorn || CheckMchavi || TrapPairProbe || LiftPairProbe || UltraPairProbe || LegionPairProbe || WorkshopPairProbe || BunkerPairProbe || FortPairProbe || GaragePairProbe || CellarPairProbe || RegionPairProbe || RoadPairProbe || CouncilPairProbe || DeparturePairProbe)session.BatchWorldSeed=104;
            if(CanterPlatformProbe)session.BatchWorldSeed=CanterPlatformSeed;
            if(FallsProbe || RescueProbe)session.BatchWorldSeed=FallsSeed;
            // Replay only the final admission on a copy of a completed smoke save.
            if(runtime.Options.Smoke=="characters-campaign" && !string.IsNullOrEmpty(evidence.worldId))
            {
                yield return Until(()=>hud.WorldDescriptionReady);
                yield return ReloadEpilogue(evidence.worldId,System.Environment.GetEnvironmentVariable("REMAINS_TEST_EPILOGUE_BOX"));
                Finish(true,"Повторный вход после эпилога и возвращение в Мэйнхэттен.");
                yield break;
            }
            evidence.stage="new";
            yield return Until(()=>hud.WorldDescriptionReady);
            yield return UiPointerProbe.Click(Rect(menu.NewGame));
            yield return Until(()=>hud.Modes.IsOpen);
            Capture("modes");
            yield return UiPointerProbe.Click(Rect(hud.Modes.SkipIntro));
            evidence.stage="arrival";
            yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
            Require(session.World.campaign!=null && session.LocalActor.level=="hub","Не создана кампания лагеря.");
            var id=session.World.worldId;
            yield return ReadAt("storyDial1");
            yield return ReadAt("rblDialM");
            if(doorTrap)
            {
                yield return ObserveDoorTrap(Place);
                yield return LeaveWorld();
                Finish(true,"Штаб Легиона, проверены дверь, очередь плазменных гранат, попадание и загрузка.");
                yield break;
            }
            if(workshop)
            {
                session.ServerWorld.campaign.objectives.Add(CampaignAllies.Camp,new(){1});
                session.CommitWorld();
                var map=session.Travel.Find("original:hub:worldMap","hub");
                Place(map.Arrival);
                yield return Until(()=>map.Rejection(session.LocalActor)==null);
                session.Travel.RequestRegion(map.id,"workshop");
                yield return Until(()=>session.LocalActor?.level=="workshop" && !hud.RoomPresentationPending && !session.Travel.Pending);
                yield return ReadAt("dialHelpCamp1","workshopIn");
                yield return ReadAt("dialHelpCamp2");
                yield return ObserveDefender(Place);
                yield return LeaveWorld();
                Finish(true,"Цех, подтверждены попадания плазмы и огнемёта одного Защитника.");
                yield break;
            }
            if(runtime.Options.Smoke=="characters-campaign-host")
                yield return WaitForCampaignGuest();
            hud.OpenPipPage(PipShortcut.Quests);yield return null;
            Capture("quests");
            if(hud.InventoryOpen)hud.ToggleInventory();
            yield return VisitBar("vendor_bar_hi","vendor_bar_task");
            if(runtime.Options.Smoke=="characters-campaign-host")
            {
                yield return CampaignHandoff();
                yield break;
            }
            evidence.stage="continue";
            yield return LeaveWorld();
            yield return UiPointerProbe.Click(Rect(menu.Host));
            yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
            Require(session.World.worldId==id && session.World.campaign.Done("storyMain",1)
                && session.World.campaign.completed.Contains("storyContact") && !hud.Dialogue.IsOpen,"Потерян сюжет при продолжении.");
            evidence.stage="free";
            yield return LeaveWorld();
            yield return UiPointerProbe.Click(Rect(menu.NewGame));
            yield return Until(()=>hud.Modes.IsOpen);
            yield return UiPointerProbe.Click(Rect(hud.Modes.Free));
            yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
            Require(session.World.worldId!=id && session.World.campaign==null && !hud.Dialogue.IsOpen,"Режимы не разделены.");
            yield return LeaveWorld();
            evidence.stage="training";
            yield return UiPointerProbe.Click(Rect(menu.NewGame));
            yield return Until(()=>hud.Modes.IsOpen);
            yield return UiPointerProbe.Click(Rect(hud.Modes.Story));
            yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending && hud.Opening.Page==-1);
            Require(session.LocalActor.level=="begin" && hud.Opening.Darkness==1 && hud.BlocksGameplayInput,
                "Начальное затемнение и управление в тоннелях.");
            Capture("begin-title");
            yield return Until(()=>hud.Opening.Page==0 && hud.Opening.Darkness==0);
            var pony=hud.LocalActorVisual() as PonyVisual;
            Require(pony && pony.DrawnClip=="down" && pony.DrawnFrame==39 &&
                pony.DrawnExpression==PonyFacialExpression.Closed && !session.LocalActor.down && hud.BlocksGameplayInput,
                $"Вступление, поза {pony?.DrawnClip}, кадр {pony?.DrawnFrame}, глаза {pony?.DrawnExpression}.");
            Capture("begin");
            yield return Until(()=>hud.Opening.Page==1 && pony.DrawnClip=="res" && pony.DrawnFrame>=30);
            Capture("begin-rise");
            yield return Until(()=>hud.Opening.Page==2 && pony.DrawnClip=="res" && pony.DrawnFrame==97);
            Capture("begin-awake");
            yield return Until(()=>session.World.campaign.conversations.Contains(TunnelOpening.Dialogue));
            Require(!hud.BlocksGameplayInput && !hud.Dialogue.IsOpen,"После вступления управление не вернулось.");
            Debug.Log("TunnelOpening Windows PASS, затемнение, тело, подъём до кадра 98, управление.");
            Capture("tunnels");
            // Only this isolated smoke world is repositioned. Exercise real areas, UI, travel and recovery.
            void Place(Vector2 position)
            {
                var actor=session.LocalActor;
                actor.Position=position;actor.vx=actor.vy=0;actor.revision++;
                // The fixture jumps across the whole surface after Update, before the sight mask in LateUpdate.
                runtime.WorldCamera.transform.position=new Vector3(position.x,position.y+1,-10);
                session.PublishActor(actor);
            }
            // Only defeat is simulated. The owning client publishes the transition, then
            // the host resolves loot, quest flags and rewards through the ordinary protocol.
            IEnumerator Defeat(string targetId)
            {
                evidence.stage="defeat-"+targetId;
                yield return Until(()=>session.World.Find(targetId)?.owner==session.LocalOwner);
                var target=session.World.Find(targetId);
                Require(target.level==session.LocalActor.level && target.health>0,"Нет живого противника "+targetId);
                if(CampaignBossLife.HasSecondPhase(target.actorType))
                {
                    var damage=new DamageReceiver(new PrototypeDamageRule());
                    if(target.creature?.secondPhase!=true)
                    {
                        bool queen=target.actorType=="bossalicorn";
                        if(queen)
                        {
                            Place(target.Position+Vector2.left*3);
                            yield return Until(()=>runtime.FindActorVisual(targetId) is AtlasActorVisual);
                            yield return null;
                            var field=runtime.FindActorVisual(targetId).GetComponentInChildren<ActorShield>(true);
                            Require(field && field.Surface.enabled && field.Surface.sprite==field.Clip[0],"Не показан щит МТН");
                            Capture("alicorn-shield");
                            target=session.World.Find(targetId);
                        }
                        Require(damage.SelfDestruct(target,"probe:shield:"+targetId) && target.health>0 && !target.down,"Первая фаза "+targetId);
                        session.PublishActor(target);
                        yield return Until(()=>session.ServerWorld.Find(targetId)?.creature?.secondPhase==true);
                        if(queen)
                        {
                            var field=runtime.FindActorVisual(targetId).GetComponentInChildren<ActorShield>(true);
                            yield return Until(()=>!field.Surface.enabled);
                            Capture("alicorn-unshielded");
                        }
                        else yield return AwaitMinistryRevival(targetId);
                        target=session.World.Find(targetId);
                    }
                    Require(damage.SelfDestruct(target,"probe:finish:"+targetId),"Вторая фаза "+targetId);
                }
                else if(MachineDestruction.Applies(target))
                    Require(new DamageReceiver(new PrototypeDamageRule()).SelfDestruct(target,"probe:finish:"+targetId),"Разрушение "+targetId);
                else {target.health=0;target.down=true;target.revision++;}
                session.PublishActor(target);
                yield return Until(()=>session.ServerWorld.Find(targetId) is {down:true,health:0});
            }
            IEnumerator Claim(string sourceId,string definition)
            {
                deadline=Time.unscaledTime+90;
                evidence.stage="claim-"+definition;
                var source=InventorySource.Resolve(session.World,sourceId);
                Require(source!=null && source.level==session.LocalActor.level,"Нет источника "+sourceId);
                string itemId=source.items.Single(i=>i.definition==definition).id;
                if(source.Body!=null || sourceId.StartsWith(CreatureDeathLootIds.DropPrefix,System.StringComparison.Ordinal))Place(source.Position);
                else
                {
                    var room=FactoryContentSources.Require(session.ServerWorld,source.level).GetComponent<FactoryLevelRoot>();
                    Place(Approach(room,room.Objects.Single(o=>o.Id==source.id),session.LocalActor));
                }
                yield return Until(()=>Vector2.Distance(session.ServerWorld.Find(session.LocalActor.id).Position,source.Position)<=2);
                source=InventorySource.Resolve(session.World,sourceId);
                if(source.Part is ContainerState {AlarmArmed:true})
                {
                    // Independent alarm roll. The alarm minigame is outside this pickup test.
                    FactoryPanel.AttachedTo(session.ServerWorld,source.level,source.id).ClearProtection(session.ServerWorld);
                    session.CommitWorld();
                    yield return Until(()=>InventorySource.Resolve(session.World,sourceId).Part is ContainerState {AlarmArmed:false});
                }
                // CommitWorld replaces the snapshot, including the container and its item instances.
                source=InventorySource.Resolve(session.World,sourceId);
                var item=source.Find(itemId);
                string failure=ContainerAccess.ClaimRejection(session.LocalActor,source,item);
                Require(failure==null,"Подбор "+definition+" из "+sourceId+" — "+failure);
                bool removeSource=source.IsLooseItem && source.items.Count==1;
                // A shared host debits the same stack instance when reserving loot from a body.
                int before=InventoryJournal.Count(session.LocalActor,definition);
                int expected=before+(definition=="item:secret_doc"?0:item.count);
                var transaction=session.RequestTrackedClaim(sourceId,itemId);
                Require(transaction!=null,"Не отправлен запрос "+sourceId);
                yield return Until(()=>session.World.completedTransactions.Contains(transaction));
                var remaining=InventorySource.Resolve(session.World,sourceId);
                bool pending=session.World.pendingGrants.Any(g=>g.transaction==transaction);
                bool cleared=removeSource ? remaining==null : remaining!=null && remaining.Find(itemId)==null;
                int actual=InventoryJournal.Count(session.LocalActor,definition);
                Require(!pending && cleared && actual==expected,
                    $"Ошибка подтверждения {definition} из {sourceId}, предмет {itemId}, операция {transaction}. "+
                    $"Было {before}, ожидалось {expected}, получено {actual}, резерв активен={pending}, источник очищен={cleared}.");
                Debug.Log($"CampaignChecks Claim PASS {sourceId} {definition} {transaction}");
            }
            IEnumerator ReadAt(string dialogue,string script=null)
            {
                // Keep a stall limit per dialogue as the end-to-end route grows.
                deadline=Time.unscaledTime+90;
                evidence.stage=dialogue;
                if(CampDialogue.Contact(script))
                {
                    Require(session.LocalActor.level=="hub" && CampaignProgress.Pending(session.World.campaign,"hub")==null,
                        "Разговор с жителем до подхода "+script);
                    var point=CampResidents.Load(session.ServerWorld).Panels.Single(p=>p.Dialogue==script);
                    Place(new Vector2(point.area.center.x,point.area.yMin));
                    yield return Until(()=>point.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                        session.CurrentServerInteractionRoom("hub")));
                    session.RequestPanel(point.id,0);
                }
                else if(script!=null)
                {
                    var room=FactoryContentSources.Require(session.ServerWorld,session.LocalActor.level);
                    var point=room.GetComponent<FactoryLevelRoot>().Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string key) && key==script ||
                        x.Source.Params.TryGetValue("npc",out string npc) && npc==script || x.Source.Id==script);
                    Place(Approach(room.GetComponent<FactoryLevelRoot>(),point,session.LocalActor));
                    if(CheckUltra && script==CampaignSearch.SharpArea)
                    {
                        var actor=session.LocalActor;
                        var lamp=actor.inventory.Single(i=>i.definition==LightTestItems.Flashlight);
                        var target=CampaignGunneryProbe.Aim(session.World.Find(CampaignSearch.Sharp));
                        Require(HeldItemSelection.Select(actor,lamp.id,out string reason),"Выбор фонаря "+reason);
                        Require(HeldItemPose.Aim(actor,target,room.GetComponent<FactoryLevelRoot>().Prepared.Physics),
                            "Не удалось направить фонарь из окна на Шарп Шутера");
                        session.PublishActor(actor);
                    }
                    var surface=CampaignFinal.SurfaceContact(session.LocalActor.level,script);
                    if(surface!=null || dialogue==ObserverDeparture.First || script is CraftingStation.Zambezi or ZebraEncounter.Guide || PiConversations.Dialogue(session.LocalActor.level,script)!=null ||
                        CampRooms.Contact(script) || script is "helpCampOk" or "fortRocks2" or "brspr" or CampaignInteraction.CoreTerminal)
                    {
                        var panel=FactoryContentSources.Security(session.ServerWorld,session.LocalActor.level).Panel(point.Id);
                        Require(panel?.Dialogue==(CampRooms.Contact(script) || script==CraftingStation.Zambezi?script:surface??dialogue),"Не подключён терминал "+script);
                        yield return Until(()=>panel.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                            session.CurrentServerInteractionRoom(session.LocalActor.level)));
                        if(panel.RequiresHold)yield return new WaitForSecondsRealtime((float)panel.HoldSeconds(session.LocalActor));
                        session.RequestPanel(point.Id,panel.HoldSeconds(session.LocalActor));
                    }
                }
                if(dialogue==GraveOpening.Dialogue)
                {
                    yield return Until(()=>hud.Grave.Darkness==1 && hud.Grave.Opacity==1);
                    Require(hud.BlocksGameplayInput && hud.Dialogue.Current==null &&
                        hud.Grave.Text==CampaignText.Read(GraveOpeningView.Key),"Затемнение перед встречей на кладбище");
                    Capture("graveMess");
                }
                if(dialogue=="dial_endgame")
                {
                    yield return Until(()=>hud.Dialogue.Ending && hud.Dialogue.Ending.Waiting);
                    var end=hud.Dialogue.Ending;
                    string key=goodEnding?"gui:end_good[0]/n[0]":"gui:end_norm[0]/n[0]";
                    Require(end.Story.text==CampaignText.Read(key).Replace("@lp",session.LocalActor.character) &&
                        runtime.Music.CurrentTrack==(goodEnding?"music_fall_2":"music_end"),"Вариант эпилога "+key);
                    Require(!end.Story.text.Contains("@lp") && end.Story.text.Contains(session.LocalActor.character) &&
                        end.Story.rectTransform.rect.height>0,"Текст эпилога");
                    Capture("ending");
                    yield return new WaitForSecondsRealtime(.2f);
                    yield return UiPointerProbe.Click(Rect(end.Continue));
                }
                yield return Until(()=>hud.Dialogue.Current==dialogue);
                if(dialogue is CampaignSearch.SharpDialogue or FallsSprings.Butch)
                {
                    yield return new WaitForSecondsRealtime(1);
                    var focus=CampaignMeeting.Focus(session.World.campaign,session.LocalActor,dialogue);
                    bool sharp=dialogue==CampaignSearch.SharpDialogue;
                    Require(focus.HasValue && (!sharp || focus==session.World.Find(CampaignSearch.Sharp)?.Position),
                        "Камера потеряла цель разговора "+dialogue);
                    var camera=runtime.WorldCamera;
                    var frame=new Rect(0,0,1,1);
                    var speaker=camera.WorldToViewportPoint(focus.Value+Vector2.up);
                    var hero=camera.WorldToViewportPoint(session.LocalActor.Position+Vector2.up);
                    if(sharp && CheckUltra)
                    {
                        var actor=session.LocalActor;
                        var lights=new System.Collections.Generic.List<WorldLightEmission>();
                        var level=FactoryContentSources.Require(session.ServerWorld,actor.level);
                        var geometry=level.GetComponent<FactoryLevelRoot>().Prepared.Physics;
                        new FlashlightLightSources().Append(actor,lights,room:geometry);
                        Require(lights.Count>0 && HeldItemSelection.Selected(actor)?.definition==LightTestItems.Flashlight,
                            "Из окна нет луча фонаря");
                        var target=CampaignGunneryProbe.Aim(session.World.Find(CampaignSearch.Sharp));
                        var mount=HeldItemPose.Mount(actor);
                        Debug.Log($"CampaignSearch flashlight mount={mount}, target={target}, distance={Vector2.Distance(mount,target):F2}, reach={FlashlightLightSources.Reach}, clear={RoomVisibility.Clear(geometry,mount,target)}");
                    }
                    if(sharp)Debug.Log($"CampaignSearch camera speaker={speaker}, hero={hero}");
                    Require(frame.Contains((Vector2)speaker) && frame.Contains((Vector2)hero),
                        $"Участник за пределами кадра, {dialogue} {speaker}, герой {hero}");
                    if(!sharp)Debug.Log($"ButchCamera PASS {focus.Value}, Буч {speaker}, герой {hero}, музыка {runtime.Music.CurrentTrack}");
                }
                Capture(dialogue);
                int start=0;
                if(dialogue==TutorialStation.Dialogue && CampaignMeeting.Find(session.World.campaign,"begin")!=null)
                {
                    yield return Until(()=>CampaignMeeting.Find(session.World.campaign,"begin")?.tick==TutorialStation.Third &&
                        hud.Dialogue.Continue.interactable);
                    yield return UiPointerProbe.Click(Rect(hud.Dialogue.Continue));
                    yield return Until(()=>CampaignMeeting.Find(session.World.campaign,"begin")?.tick==TutorialStation.Ready &&
                        hud.Dialogue.Continue.interactable);
                    start=3;
                }
                if(dialogue==TunnelLesson.Jump && session.World.campaign.lesson!=null)
                {
                    yield return Until(()=>hud.Dialogue.PageIndex==2 && hud.Dialogue.Continue.interactable);
                    start=2;
                }
                for(int line=start;line<CampaignCatalog.Load().Length(dialogue);line++)
                {
                    if(dialogue==Transmitter.Intro)
                    {
                        var actor=session.LocalActor;
                        var page=hud.Dialogue.PageIndex;
                        var target=CampaignMeeting.Focus(session.World.campaign,actor,dialogue,page);
                        Require(page==line && target.HasValue==(line==1),"Показ передатчика на реплике "+line);
                        if(target.HasValue)
                        {
                            var camera=runtime.WorldCamera;
                            var frame=new Rect(0,0,1,1);
                            yield return Until(()=>frame.Contains(camera.WorldToViewportPoint(target.Value)) &&
                                frame.Contains(camera.WorldToViewportPoint(actor.Position+Vector2.up)));
                            Capture("canterTransm1");
                        }
                    }
                    if(dialogue==TunnelLesson.Exit && line==3 && session.World.campaign.lesson!=null)
                    {
                        yield return Until(()=>hud.Dialogue.PageIndex==3 && hud.Dialogue.Continue.interactable);
                        Require(session.World.campaign.completed.Contains("toExit"),"На развилке нет награды");
                    }
                    yield return UiPointerProbe.Click(Rect(hud.Dialogue.Continue));
                }
                yield return Until(()=>session.World.campaign.conversations.Contains(dialogue));
            }
            IEnumerator VisitResidents(string level,string reward)
            {
                int before=InventoryJournal.Count(session.LocalActor,reward);
                foreach(var topic in PiConversations.All)
                    if(topic.Level==level)yield return ReadAt(topic.Dialogue,topic.Npc);
                Require(InventoryJournal.Count(session.LocalActor,reward)==before+1,"Награда за беседу в "+level);
            }
            IEnumerator TravelTo(string destination,string pointId=null)
            {
                evidence.stage="travel-"+destination;
                string source=session.LocalActor.level;
                if(FactoryContentSources.LevelAdvice(session.ServerWorld,session.LocalActor) is {} advice && advice.Destination==destination)
                {
                    var room=FactoryContentSources.Require(session.ServerWorld,source).GetComponent<FactoryLevelRoot>();
                    Place(Approach(room,advice.Marker,session.LocalActor));
                    yield return Until(()=>hud.Dialogue.AdviceDestination==destination && hud.Dialogue.Continue.interactable);
                    Capture("advice-"+destination);
                    yield return UiPointerProbe.Click(Rect(hud.Dialogue.Continue));
                    yield return Until(()=>!hud.Dialogue.IsOpen);
                }
                var point=session.Travel.Find(pointId??source+":onward",source);
                Require(point!=null && point.destination==destination,"Нет выхода из "+source);
                if(point.Rejection(session.LocalActor)!=null)
                    Place(point.kind==TravelPointKind.Exit && point.destination=="hub"?new Vector2(point.Bounds.center.x,point.Bounds.yMin):point.Arrival);
                Debug.Log($"Проверка перехода {point.id}, цель {point.Arrival}, игрок {session.LocalActor.Position}, сервер {session.ServerWorld.Find(session.LocalActor.id).Position}");
                yield return Until(()=>point.Rejection(session.LocalActor)==null && point.Rejection(session.ServerWorld.Find(session.LocalActor.id))==null);
                if(point.checkpointCode!=null)
                {
                    yield return Until(()=>CampaignCheckpoints.Status(session.World.campaign,session.LocalActor.id,point)!=CampaignCheckpoints.Phase.Closed);
                    if(!point.CanSelect(session.World,session.LocalActor))
                    {
                        var station=session.Travel.Points(source).Single(p=>p.kind==TravelPointKind.Checkpoint && p.checkpointCode==point.checkpointCode);
                        session.Travel.RequestVia(station.id);
                        yield return Until(()=>!session.Travel.Pending && point.CanSelect(session.World,session.LocalActor));
                    }
                }
                evidence.stage="request-"+destination;
                if(point.holdSeconds>0)yield return new WaitForSecondsRealtime((float)point.holdSeconds);
                session.Travel.RequestVia(point.id,point.holdSeconds);
                Require(session.Travel.Pending || session.LocalActor.level==destination,"Отклонён переход "+point.id);
                yield return Until(()=>session.LocalActor?.level==destination && !hud.RoomPresentationPending && !session.Travel.Pending);
                Capture(destination.Replace(':','-'));
            }
            Require(!session.World.FindDoor(CampaignProgress.TutorialDoor).CanInteract,"Дверь учебного поста доступна раньше времени");
            yield return ReadAt("begDialCP","beginMtn");
            Require(session.World.FindDoor(CampaignProgress.TutorialDoor).CanInteract,"Учебный пост не отпирает дверь");
            int unspent=session.LocalActor.progression?.perkPoints??0;
            yield return ReadAt(TunnelLesson.Jump,"beginLevit");
            yield return null;
            Capture("begin-perk");
            yield return Until(()=>session.World.campaign.lesson==null);
            yield return null;
            Capture("begin-jump");
            Require(session.LocalActor.progression?.perkPoints==unspent &&
                ProgressionCatalog.Original.AirJumpBaseImpulse(session.LocalActor.progression)>0,"Не получен двойной прыжок");
            yield return ReadAt(TunnelLesson.Exit,"beginUp");
            yield return Until(()=>hud.InventoryOpen);
            yield return null;
            Capture("begin-skills");
            hud.ToggleInventory();
            yield return null;
            Capture("begin-crossroad");
            yield return ReadAt("storyDial1","beginStory");
            bool onlyTunnels=runtime.Options.Smoke=="characters-campaign" &&
                System.Environment.GetEnvironmentVariable("REMAINS_TEST_TUNNELS")=="1";
            if(onlyTunnels)
            {
                evidence.stage="exit-light";
                var level=FactoryContentSources.Require(session.World,"begin").GetComponent<FactoryLevelRoot>();
                var exitRoom=level.Prepared.Grid.Rooms.Single(r=>r.Template.Template=="remains:begin:room_3_2");
                var corner=level.Offset(exitRoom)+new Vector2(exitRoom.Cell.Mirror?0:38,5)*(float)exitRoom.Template.Cell;
                Place(corner+Vector2.right*3);
                yield return new WaitForSecondsRealtime(.6f);
                var fill=runtime.ActiveFactoryLighting.Light.Fill;
                var field=fill.Field;
                int CellAt(float x)=>Mathf.FloorToInt((corner.y+4.5f)/field.CellSize)*field.Width+
                    Mathf.FloorToInt((corner.x+x)/field.CellSize);
                // Последние 0,8 м маски приходятся на стену соседней комнаты.
                int wall=CellAt(7.7f);
                float peak=field.Pixels[CellAt(7.1f)].g,edge=field.Pixels[CellAt(.3f)].g;
                float blocked=field.Pixels[wall].g;
                Capture("begin-exit-light");
                string readings=$"зон {fill.ZoneCount}, у выхода {peak}, в коридоре {edge}, в стене {blocked}, поглощение {fill.Absorption[wall]}.";
                Require(fill.ZoneCount>0 && fill.Absorption[wall]>=GridLightField.OpaqueThreshold &&
                    blocked==0 && peak>.65f && peak>edge+.2f,"Свет выхода, "+readings);
                Debug.Log("ExitLight Windows PASS, "+readings);
            }
            yield return TravelTo("surf");
            evidence.stage="reload-surf";
            string introWorld=session.World.worldId;
            yield return LeaveWorld();
            yield return UiPointerProbe.Click(Rect(menu.Host));
            yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
            Require(session.World.worldId==introWorld && session.LocalActor.level=="surf" &&
                session.World.campaign.completed.Contains("toExit"),"Потерян выход из тоннелей после загрузки.");
            Require(ProgressionCatalog.Original.AirJumpBaseImpulse(session.LocalActor.progression)>0,"После загрузки потерян двойной прыжок");
            if(onlyTunnels)
            {
                yield return LeaveWorld();
                Finish(true,"Тоннели, активация станции, двойной прыжок, задание на развилке и загрузка поверхности.");
                yield break;
            }
            yield return ReadAt("dialCalam1","surfStory");
            evidence.stage="surfRescue";
            deadline=Time.unscaledTime+120;
            yield return Until(()=>session.World.campaign.rescue?.landed==true);
            var rescue=FactoryContentSources.Rescue(session.ServerWorld);
            Require(session.World.campaign.rescue.shots>0,"Каламити не сделал ни одного выстрела.");
            Place(rescue.Ground);
            yield return null;
            session.RequestPanel(rescue.Id,0);
            yield return ReadAt("dialCalam2");
            yield return TravelTo("hub");
            yield return ReadAt("rblDialM");
            Require(session.World.campaign.Done("storyContact",1),"В лагере не получено задание.");
            yield return VisitBar("vendor_bar_hi","vendor_bar_task");

            IEnumerator VisitBar(params string[] conversations)
            {
                deadline=Time.unscaledTime+90;
                yield return TravelTo(CampRooms.Bar,CampRooms.Upper);
                foreach(var line in conversations)yield return ReadAt(line,CampRooms.SpeakerFor(line));
                yield return TravelTo("hub",CampRooms.Lower+":return");
            }
            IEnumerator ChooseDestination(string target,string arrival=null)
            {
                evidence.stage="map-"+target;
                var map=session.Travel.Find("original:hub:worldMap","hub");
                Place(map.Arrival);
                yield return Until(()=>map.Rejection(session.LocalActor)==null);
                hud.WorldMap.Open(map);
                yield return Until(()=>hud.WorldMap.IsOpen);
                Require(hud.WorldMap.CampaignRect("nio").gameObject.activeSelf==(target!="factory:0"),"Условие открытия отдела");
                yield return UiPointerProbe.Click(target=="factory:0"?hud.WorldMap.FactoryRect:hud.WorldMap.CampaignRect(target));
                yield return Until(()=>hud.WorldMap.CanTravel);
                Capture("map-"+target.Replace(':','-'));
                yield return UiPointerProbe.Click(hud.WorldMap.TravelRect);
                yield return Until(()=>session.LocalActor?.level==(arrival??target) && !hud.RoomPresentationPending && !session.Travel.Pending);
            }
            yield return ChooseDestination("factory:0");
            var exit=session.Travel.Points("factory:0").First(p=>WorldFactories.IsPlantExit(p.destination) && p.Available(session.World));
            yield return TravelTo(exit.destination,exit.id);
            yield return ReadAt("plantNextLevel","plantStory1");
            var next=session.Travel.Points(exit.destination).Single(p=>p.destination==WorldFactories.ResearchExit(exit.destination));
            yield return TravelTo(next.destination,next.id);
            yield return ReadAt("plantNio","trig_plantNio");
            yield return TravelTo("nio",session.Travel.Points(next.destination).Single(p=>p.destination=="nio").id);
            var battle=session.Travel.Points("nio").Single(p=>p.destination=="nio:back:1" && p.id.EndsWith("XIujc4Qft4XAdxrt",System.StringComparison.Ordinal));
            yield return TravelTo(battle.destination,battle.id);
            Require(new[]{CheckChief,CheckButch,CheckSearch,CheckUltra,CheckDrone,CheckAlicorn,CheckMchavi}.Count(x=>x)<=1,"Для одного мира выберите только одну пробу главаря.");
            if(CheckChief || CheckSearch)yield return FightWithRifle(Place,CampaignKeys.Chief,ReadAt);
            else yield return Defeat(CampaignKeys.Chief);
            yield return Claim(InventorySource.BodyId(CampaignKeys.Chief),"item:key_sewer");
            Require(session.World.campaign.Done("storyMain",3) && session.World.doors.All(d=>
                d.campaignKey!="key_sewer" || !d.switchLocked),"Не открылись двери отдела");
            if(CheckChief)
            {
                Require(session.ServerWorld.containers.Single(c=>c.id==CampaignKeys.ChiefSafe).lockLevel==0,
                    "После подбора ключа сейф главаря остался закрыт.");
                yield return LeaveWorld();
                Finish(true,"Отдел исследований. Стрельба по главарю, вызов рейдеров, получение ключа с тела, двери и сейф. Восстановление здоровья игрока включено.");
                yield break;
            }
            yield return TravelTo("nio",battle.arrivalPoint);
            yield return ReadAt("nioDial1","plantStory2");
            var inner=session.Travel.Points("nio").First(p=>p.destination==battle.destination && p.id.Contains(":5,0:"));
            yield return TravelTo(inner.destination,inner.id);
            yield return ReadAt("storyDial2","mainframe");yield return ReadAt("velvetDial1");
            yield return TravelTo("nio",inner.arrivalPoint);
            yield return TravelTo("hub","nio:entrance:hub-exit");
            yield return VisitBar("velvetDial2");yield return ReadAt(CampDialogue.Clue,CampDialogue.Doctor);
            yield return VisitBar("vendor_bar_stable");
            yield return ChooseDestination("raiders");
            if(CheckButch)
            {
                yield return ReadAt(FallsSprings.Warning,"surfAR1");
                evidence.stage="falls-alarm";
                var fallsGate=FactoryContentSources.Require(session.ServerWorld,CampaignCaptives.Level).GetComponent<FactoryLevelRoot>();
                var trigger=fallsGate.Objects.Single(p=>p.Source.Id==FallsAlarm.Trigger);
                Place(CampaignAreas.AreaBounds(trigger).center);
                yield return Until(()=>session.ServerWorld.campaign.fallsAlarm!=null);
                yield return ReadAt(FallsSprings.Sewer,"cjIaQlTFlEOJVr34");
                int capacity=session.Mechanisms.Trials.Falls.Capacity;
                yield return Until(()=>session.ServerWorld.contentPatches.Count(id=>id.StartsWith(trigger.Id+":alarm-v1:",System.StringComparison.Ordinal))==capacity);
                Debug.Log("FallsAlarm Windows PASS. Подкрепление: "+capacity);
            }
            yield return ReadAt(CampaignCaptives.Intro,"raidersCapt");
            if(CheckSearch)yield return FightWithRifle(Place,CampaignCaptives.Overseer,ReadAt);
            else yield return Defeat(CampaignCaptives.Overseer);
            yield return Claim(InventorySource.BodyId(CampaignCaptives.Overseer),"item:key_raiders");
            yield return Until(()=>session.World.campaign.raiderKey);
            if(CheckButch)
            {
                yield return Claim(CampaignKeys.RaidersCase,OriginalWeaponIds.Runtime("revo",1));
                yield return Claim(CampaignKeys.RaidersCase,"item:p44");
                evidence.stage="falls-nest";
                const string level=CampaignCaptives.Level;
                var nest=session.ServerWorld.actors.Single(a=>a.level==level && a.actorType=="eant");
                Place(nest.Position+Vector2.right*2);
                // Campaign fixtures normally skip NPC perception between fights.
                // Resume the normal simulation until this nest has acquired the player.
                deadline=Time.unscaledTime+20;
                var nestInput=runtime.CommandSource;
                try
                {
                    runtime.CommandSource=()=>new PlayerCommand();
                    yield return Until(()=>session.ServerWorld.factoryNests[level][nest.id].children.Count>0);
                }
                finally{runtime.CommandSource=nestInput;}
                int initial=session.ServerWorld.factoryNests[level][nest.id].serial;
                yield return Defeat(nest.id);
                yield return Until(()=>session.ServerWorld.factoryNests[level][nest.id].burst);
                int total=session.ServerWorld.factoryNests[level][nest.id].serial;
                Require(total==initial+5,"Последние муравьи "+nest.id+" "+initial+" -> "+total);
                Debug.Log($"FallsNest Windows PASS. {nest.id} {initial} -> {total}");
            }
            var prison=FactoryContentSources.Require(session.ServerWorld,CampaignCaptives.Level).GetComponent<FactoryLevelRoot>();
            var security=FactoryContentSources.Security(session.ServerWorld,CampaignCaptives.Level);
            // A captive is inside the warning zone. Finish the warning before interacting with that cage.
            yield return ReadAt(FallsSprings.Approach,"CQCEktKvkxeibeea");
            int freed=0;
            foreach(var point in prison.Objects.Where(p=>p.Source.Type=="remains:obj:captive"))
            {
                evidence.stage="captive-"+point.Id;
                deadline=Time.unscaledTime+30;
                var panel=security.Panel(point.Id).ForWorld(session.ServerWorld);
                Place(Approach(prison,point,session.LocalActor));
                yield return Until(()=>panel.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                    session.CurrentServerInteractionRoom(CampaignCaptives.Level)));
                if(freed==0)Capture("cage");
                session.RequestPanel(point.Id,0);
                yield return Until(()=>session.World.campaign.freedCaptives?.Contains(point.Id)==true);
                if(++freed==1)
                {
                    yield return new WaitForSecondsRealtime(1.5f);
                    Capture("rescued");
                }
            }
            Require(freed==CampaignCaptives.Required && session.World.campaign.completed.Contains(CampaignCaptives.Id),"Не спасены все пленники");
            if(CheckButch || CheckSearch)
            {
                yield return ReadAt(FallsSprings.Butch,"Y4p4ABcKPMFxeftl");
                yield return FightWithRifle(Place,CampaignSearch.Butch,ReadAt);
            }
            else yield return Defeat(CampaignSearch.Butch);
            yield return Claim(InventorySource.BodyId(CampaignSearch.Butch),"item:sl_note1");
            int beforeNote=session.ServerWorld.Find(session.LocalActor.id).progression.experience;
            yield return ReadAt("slNote1");
            if(CheckButch || CheckSearch)
            {
                yield return Until(()=>session.ServerWorld.Find(session.LocalActor.id).progression.experience==beforeNote+5000);
                Require(!session.World.campaign.Done(CampaignSearch.Quest,3),"Записка Буча досрочно закрыла поиск.");
                yield return ReadAt(FallsSprings.Stable,"BxTYqo4iLDj3cAnv");
            }
            yield return TravelTo("stable",CampaignRoute.Terminal);
            if(CheckButch)
            {
                Require(session.World.campaign.conversations.Contains("slNote1") &&
                    InventoryJournal.Count(session.LocalActor,"item:sl_note1")==1,"После перехода потеряна записка Буча.");
                yield return LeaveWorld();
                Finish(true,"Фолс Спрингс. Предупреждения, Буч, вертушки, записка, 5000 опыта и переход в Стойло. Восстановление стрелка включено.");
                yield break;
            }
            var stableExit=session.Travel.Points("stable").First(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(stableExit.destination,stableExit.id);
            yield return ReadAt("stableNextLevel","trig_stableNextLevel");
            var descent=session.Travel.Points(stableExit.destination).Single(p=>p.destination=="stable:stage:1");
            yield return TravelTo(descent.destination,descent.id);
            var secondExit=session.Travel.Points(descent.destination).First(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(secondExit.destination,secondExit.id);
            yield return ReadAt("stableNextLevel2","trig_stableNextLevel2");
            var lower=FactoryContentSources.Require(session.ServerWorld,secondExit.destination).GetComponent<FactoryLevelRoot>();
            var console=lower.Objects.Single(FactorySecurity.DirectFieldTerminal);
            var stableField=FactorySecurity.DirectField(lower,console);
            var lockPanel=FactoryContentSources.Security(session.ServerWorld,secondExit.destination).Panel(console.Id);
            Place(Approach(lower,console,session.LocalActor));
            yield return Until(()=>lockPanel.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                session.CurrentServerInteractionRoom(secondExit.destination)));
            session.RequestPanel(console.Id,0);
            yield return Until(()=>session.World.FindDoor(stableField.Id)?.open==true);
            var core=session.Travel.Points(secondExit.destination).Single(p=>p.destination=="core" && p.Available(session.World));
            yield return TravelTo("core",core.id);
            yield return ReadAt(CampaignSearch.SharpDialogue,CampaignSearch.SharpArea);
            Require(!session.World.campaign.Done(CampaignSearch.Quest,3),"Разговор выдал этап записки.");
            if(CheckSearch)yield return FightWithRifle(Place,CampaignSearch.Sharp,ReadAt);
            else yield return Defeat(CampaignSearch.Sharp);
            yield return Claim(InventorySource.BodyId(CampaignSearch.Sharp),"item:sl_note2");
            int beforeSharp=session.ServerWorld.Find(session.LocalActor.id).progression.experience;
            yield return ReadAt("slNote2");
            Require(session.World.campaign.Done("storyFind",3),"Нет записи о Шарп Шутере");
            if(CheckSearch)
            {
                yield return Until(()=>session.ServerWorld.Find(session.LocalActor.id).progression.experience==beforeSharp+5000);
                Require(InventoryJournal.Count(session.LocalActor,"item:sl_note1")==1 &&
                    InventoryJournal.Count(session.LocalActor,"item:sl_note2")==1,"Не сохранились обе записки.");
                Debug.Log("CampaignSearch PASS — два ключа, две записки, по 5000 опыта за чтение.");
                yield return LeaveWorld();
                Finish(true,"Четыре боя за ключи и записки, освобождение пленников и встреча в ядре Стойла. Стрелок с автолечением.");
                yield break;
            }
            yield return ReadAt(FactoryPanel.CoreReport,CampaignInteraction.CoreTerminal);
            Require(Enumerable.Range(1,4).All(i=>session.World.FindDoor("core:3,0:coreD"+i).Blocks==(i==4)) &&
                session.World.FindDoor(CampaignProgress.CogitatorField).Blocks,"Поля ядра Стойла 88");
            yield return Claim(CampaignProgress.CogitatorSafe,"item:kogit");
            yield return ReadAt("stableDialKogit");
            yield return ReadAt("storyDial3","mainframe2");
            var rear=session.Travel.Points("core").First(p=>p.destination==UltraOrdnance.Level && p.Available(session.World));
            yield return TravelTo(UltraOrdnance.Level,rear.id);
            var catacombs=session.Travel.Points("core").Single(p=>p.id==CampaignKeys.CatacombDoor);
            Require(!catacombs.Available(session.World),"Катакомбы доступны до ключа");
            Place(session.World.Find(CampaignKeys.Ultra).Position+Vector2.left*3);
            deadline=Time.unscaledTime+60;
            if(CheckUltra)yield return FightWithRifle(Place,CampaignKeys.Ultra,ReadAt);
            else yield return Defeat(CampaignKeys.Ultra);
            deadline=Time.unscaledTime+60;
            var ultraInput=runtime.CommandSource;
            try
            {
                runtime.CommandSource=()=>new PlayerCommand();
                evidence.stage="ultra-breakup";
                yield return Until(()=>session.World.Find(CampaignKeys.Ultra).creature.breakup<80);
                Require(MachineDestruction.Pending(session.World.Find(CampaignKeys.Ultra)) &&
                    InventorySource.Resolve(session.World,CampaignKeys.CatacombDrop)==null,"Ранний ключ Ультра-стража");
                if(CheckUltra)
                {
                    Require(!catacombs.Available(session.World) &&
                        InventorySource.Resolve(session.World,CampaignKeys.Drop(CampaignKeys.Ultra,"tmed"))==null,
                        "Ранний талисман или доступ к катакомбам");
                    Capture("ultra-breakup");
                }
                yield return Until(()=>InventorySource.Resolve(session.World,CampaignKeys.CatacombDrop)!=null);
                if(CheckUltra)Require(ActorPresence.Hidden(session.World.Find(CampaignKeys.Ultra)) &&
                    !catacombs.Available(session.World),"Выход открылся до подбора ключа или страж ещё виден");
            }
            finally{runtime.CommandSource=ultraInput;}
            yield return Claim(CampaignKeys.CatacombDrop,"item:key_cat");
            yield return Claim(CampaignKeys.Drop(CampaignKeys.Ultra,"tmed"),"item:tmed");
            Require(catacombs.Available(session.World) && session.World.containers.Count(c=>
                (c.id==CampaignKeys.UltraSafe || c.id==CampaignKeys.UltraCase) && c.lockLevel==0)==2,
                "Ключ Ультра-стража не открыл дверь, сейф и ящик");
            yield return TravelTo("core",rear.arrivalPoint);
            if(CheckUltra)
            {
                Require(session.Travel.Points("core").Single(p=>p.id==CampaignKeys.CatacombDoor).Available(session.World),
                    "После выхода с арены не пройти в катакомбы");
                Debug.Log("CampaignUltra PASS — ключ, талисман, два тайника, выход в катакомбы.");
                yield return LeaveWorld();
                Finish(true,"Бой с Ультра-стражем с автолечением, щит, разрушение и добыча.");
                yield break;
            }
            yield return TravelTo("hub","core:entrance:hub-exit");
            yield return ChooseDestination("garages");
            yield return Until(()=>session.World.campaign.Done("storyMeet",1));
            yield return ReadAt("meetDial1","oJXjkTXc03nGRcG0");
            yield return ReadAt("meetDial2","brspr");
            Require(session.World.campaign.objectives.ContainsKey("storyMane"),"Нет задания на Мэйнхэттен");
            yield return TravelTo("hub","garages:entrance:hub-exit");
            yield return VisitBar("vendor_bar_mane");
            yield return ChooseDestination("mane");
            var roof=session.Travel.Points("mane").First(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(roof.destination,roof.id);
            yield return ReadAt("maneNextLevel","maneStory0");
            var maneStage=session.Travel.Points(roof.destination).Single(p=>p.destination=="mane:stage:1");
            yield return TravelTo(maneStage.destination,maneStage.id);
            var maneFork=session.Travel.Points(maneStage.destination).First(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(maneFork.destination,maneFork.id);
            yield return ReadAt("maneMtn","trig_maneMtn");
            var tower=session.Travel.Points(maneFork.destination).Single(p=>p.destination=="mtn");
            yield return TravelTo("mtn",tower.id);
            yield return ReadAt("dialAlicorn1","maneStory1");
            var hall=session.Travel.Points("mtn").Single(p=>p.destination==CampaignProgress.AlicornHall);
            yield return TravelTo(hall.destination,hall.id);
            yield return ReadAt("dialAlicorn2","maneStory2");
            Require(session.ServerWorld.Find(CampaignProgress.AlicornBoss)?.actorType=="bossalicorn","Нет аликорна в зале");
            if(CheckAlicorn)yield return FightWithRifle(Place,CampaignProgress.AlicornBoss,ReadAt);
            else yield return Defeat(CampaignProgress.AlicornBoss);
            yield return Claim(CampaignKeys.Drop(CampaignProgress.AlicornBoss,"key_gruz"),"item:key_gruz");
            yield return Claim(CampaignKeys.Drop(CampaignProgress.AlicornBoss,"amul_al"),"item:amul_al");
            yield return ReadAt("maneDialAmul");
            Require(session.World.campaign.objectives.ContainsKey("storyCanter"),"Нет задания на Кантерлот");
            yield return TravelTo("mtn",hall.arrivalPoint);
            yield return TravelTo("hub","mtn:entrance:hub-exit");
            if(CheckAlicorn)
            {
                Require(session.World.campaign.completed.Contains("storyMane") && session.LocalActor.level=="hub",
                    "Нет завершения Мэйнхэттена или возврата с МТН");
                Debug.Log("CampaignAlicorn return PASS");
                yield return LeaveWorld();
                Finish(true,"Бой в зале МТН, ключ, амулет и возврат в лагерь с заданием на Кантерлот.");
                yield break;
            }
            yield return VisitBar("dialCanter1");
            yield return ChooseDestination("canter",ZebraEncounter.Road);
            yield return ReadAt(ZebraEncounter.Dialogue,"zebraWay");
            yield return Until(()=>session.LocalActor?.level==ZebraEncounter.Village && !hud.RoomPresentationPending);
            yield return ReadAt(ZebraEncounter.Welcome,ZebraEncounter.Guide);
            yield return ReadAt("dialVelvet1","covertStory");
            yield return TravelTo("hub","covert:entrance:hub-exit");
            yield return ChooseDestination("canter");
            yield return ReadAt("dialCanter3","canterStory1");
            yield return ReadAt(Transmitter.Intro,Transmitter.IntroZone);
            var ruinsExit=session.Travel.Points("canter").Single(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(ruinsExit.destination,ruinsExit.id);
            yield return ReadAt("dialCanter5","canterRangers");
            var canterStage=session.Travel.Points(ruinsExit.destination).Single(p=>p.destination=="canter:stage:1");
            yield return TravelTo(canterStage.destination,canterStage.id);
            var canterFork=session.Travel.Points(canterStage.destination).First(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(canterFork.destination,canterFork.id);
            yield return ReadAt("canterNextLevel","trig_canterNextLevel");
            var ministry=session.Travel.Points(canterFork.destination).Single(p=>p.destination=="minst");
            yield return TravelTo("minst",ministry.id);
            var arrival=FactoryContentSources.Require(session.ServerWorld,"minst").GetComponent<FactoryLevelRoot>();
            Place(Approach(arrival,arrival.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string key) && key=="canterStory2"),session.LocalActor));
            yield return Until(()=>session.World.campaign.Done("storyCanter",3));
            var chamber=session.Travel.Points("minst").Single(p=>p.destination==CampaignProgress.MinistryHall && p.id.EndsWith("slpcRdKwQHo7isLk",System.StringComparison.Ordinal));
            yield return TravelTo(chamber.destination,chamber.id);
            yield return ReadAt("dialMinst1","canterStory3");
            Require(session.ServerWorld.Find(CampaignProgress.Mchavi)?.actorType=="bossnecr","Нет Мчави в зале");
            if(CheckMchavi)
            {
                var store=session.ServerWorld.doors.Single(d=>d.level=="minst" && d.campaignKey=="key_necr");
                Require(store.switchLocked && store.Blocks && !store.CanInteract,"Склад доступен до получения ключа Мчави");
                yield return FightWithRifle(Place,CampaignProgress.Mchavi,ReadAt);
                Require(session.ServerWorld.FindDoor(store.id) is {switchLocked:true,CanInteract:false},"Склад доступен после боя до подбора ключа");
            }
            else yield return Defeat(CampaignProgress.Mchavi);
            yield return Claim(CampaignKeys.Drop(CampaignProgress.Mchavi,"key_necr"),"item:key_necr");
            if(CheckMchavi)Require(session.ServerWorld.doors.Single(d=>d.level=="minst" && d.campaignKey=="key_necr")
                is {CanInteract:true,Blocks:true,Locked:false},"Ключ Мчави не снял замок склада");
            yield return Claim(CampaignKeys.Drop(CampaignProgress.Mchavi,"blackbook"),"item:blackbook");
            yield return ReadAt("dialMinst2");
            yield return ReadAt("dialMinst3","minstComm");
            yield return TravelTo("minst",chamber.arrivalPoint);
            yield return TravelTo("hub","minst:entrance:hub-exit");
            if(CheckMchavi)
            {
                Require(session.World.campaign.completed.Contains("storyCanter") && session.World.campaign.Done("storyHome",1)
                    && session.World.campaign.objectives.ContainsKey("storyRanger") && session.LocalActor.level=="hub",
                    "Нет возврата из Министерства с заданием рейнджеров");
                Debug.Log("CampaignMchavi return PASS");
                yield return LeaveWorld();
                Finish(true,"Бой с Мчави, ключ, Чёрная книга и возврат из Министерства.");
                yield break;
            }
            yield return ChooseDestination("src");
            yield return ReadAt("dialRanger1","steel");
            Require(session.World.campaign.Done("storyRanger",1),"Нет задания СтилХувза");
            yield return TravelTo("hub","src:entrance:hub-exit");
            yield return ReadAt("vendor_armor_quest3",CampDialogue.Armourer);
            yield return ChooseDestination("src");
            yield return ReadAt(CampaignRoute.MilitaryDeparture,"steel");
            yield return Until(()=>session.LocalActor?.level=="mbase" && !hud.RoomPresentationPending);
            yield return ReadAt("dialRanger2","rangerStory1");
            yield return ReadAt("dialRanger3","steel2");
            var military=FactoryContentSources.Require(session.ServerWorld,"mbase").GetComponent<FactoryLevelRoot>();
            Place(Approach(military,military.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string key) && key=="rangerStory2"),session.LocalActor));
            yield return Until(()=>session.World.campaign.Done("storyRanger",2));
            var fields=DroneEncounter.Fields(military,out var drone);
            Require(fields.Count==3 && fields.All(f=>!session.ServerWorld.FindDoor(f.Id).open),"Нет защиты перед командным постом");
            Place(session.ServerWorld.Find(drone.Id).Position+Vector2.left*3);
            deadline=Time.unscaledTime+60;
            if(CheckDrone)yield return FightWithRifle(Place,drone.Id,ReadAt,true);
            else yield return Defeat(drone.Id);
            var droneInput=runtime.CommandSource;
            int finalBursts=0;
            void ObserveFinalBurst(ExplosionVisual visual)
            {
                if(visual.TryGetFlash(out var light) && light.Id.StartsWith("explosion:breakup:",System.StringComparison.Ordinal)
                    && light.Id.EndsWith(":0",System.StringComparison.Ordinal))finalBursts++;
            }
            runtime.Explosions.Created+=ObserveFinalBurst;
            try
            {
                // Keep the normal owner simulation running for the whole destruction sequence.
                runtime.CommandSource=()=>new PlayerCommand();
                evidence.stage="drone-breakup";
                yield return Until(()=>session.World.Find(drone.Id).creature.breakup<80);
                Require(MachineDestruction.Pending(session.World.Find(drone.Id)) && fields.All(f=>!session.ServerWorld.FindDoor(f.Id).open),
                    "Раннее открытие полей Мега-Дрона");
                // The observer drops to the bottom of the shaft while simulation runs.
                // Reposition only the test observer for each shot, leaving the boss and its timer untouched.
                Place(session.World.Find(drone.Id).Position+Vector2.left*3);
                yield return null;
                Capture("drone-breakup");
                yield return Until(()=>session.World.Find(drone.Id).creature.breakup<6);
                Place(session.World.Find(drone.Id).Position+Vector2.left*3);
                evidence.stage="drone-fields";
                yield return Until(()=>fields.All(f=>session.ServerWorld.FindDoor(f.Id).open));
                Require(!MachineDestruction.Pending(session.World.Find(drone.Id)),"Защита снята до разрушения Мега-Дрона.");
                evidence.stage="drone-flash";
                yield return Until(()=>finalBursts>0);
                Capture("drone-blast");
                Require(finalBursts==1,"Повтор вспышки Мега-Дрона");
            }
            finally
            {
                runtime.Explosions.Created-=ObserveFinalBurst;
                runtime.CommandSource=droneInput;
            }
            if(CheckDrone)
            {
                Require(ActorPresence.Hidden(session.World.Find(drone.Id)) &&
                    fields.All(f=>session.World.FindDoor(f.Id).open),"После разрушения на клиенте осталась защита");
                Debug.Log($"CampaignDrone fields PASS {string.Join(",",fields.Select(f=>f.Id))}, bursts={finalBursts}");
            }
            var command=session.Travel.Points("mbase").Single(p=>p.destination==CampaignProgress.CommandPost);
            yield return TravelTo(command.destination,command.id);
            var cold=session.ServerWorld.Find(CampaignProgress.ColdSight);
            Require(cold?.actorType=="ranger3-lmg" && cold.weapon==OriginalWeaponIds.Runtime("lmg",1),"Нет командира базы с улучшенным пулемётом");
            // Campaign probes suspend NPC simulation between scripted inputs. Stand in
            // sight until the server observes recognition, without forcing a target.
            evidence.stage="cold-sight-recognition";
            var postInput=runtime.CommandSource;
            try
            {
                Place(cold.Position+Vector2.right*1.6f);
                runtime.CommandSource=()=>new PlayerCommand();
                yield return Until(()=>CampaignMeeting.Find(session.World.campaign,CampaignProgress.CommandPost)!=null ||
                    hud.Dialogue.Current=="dialRanger4");
                var speaker=session.ServerWorld.Find(CampaignProgress.ColdSight);
                Require(RaiderAlarm.Recognized(speaker) && speaker.target==session.LocalActor.id,
                    $"Колдсайт начал разговор без распознавания игрока, цель {speaker?.target}.");
                Debug.Log($"Campaign recognition PASS {speaker.id} -> {speaker.target}");
            }
            finally{runtime.CommandSource=postInput;}
            yield return ReadAt("dialRanger4");
            if(CheckDrone)
            {
                Require(session.LocalActor.level==CampaignProgress.CommandPost && cold.health>0 &&
                    session.World.campaign.conversations.Contains("dialRanger4"),"Нет разговора в командном посту");
                Debug.Log("CampaignDrone PASS — пройдены поля и вход на командный пост.");
                yield return LeaveWorld();
                Finish(true,"Бой с Мега-Дроном с автолечением, снятие трёх полей и встреча с Колдсайтом.");
                yield break;
            }
            yield return Defeat(CampaignProgress.ColdSight);
            yield return Until(()=>session.World.campaign.Done("storyRanger",3));
            yield return TravelTo("mbase",command.arrivalPoint);
            yield return TravelTo("hub","mbase:entrance:hub-exit");
            yield return ChooseDestination("src");
            yield return ReadAt("dialRanger5","steel");
            yield return ReadAt("dialRanger6","steel");
            yield return TravelTo("hub","src:entrance:hub-exit");
            yield return ChooseDestination("covert");
            yield return ReadAt(CampDialogue.ZebraIntro,CraftingStation.Zambezi);
            yield return ReadAt("dialRanger9","askari2");
            yield return TravelTo("hub","covert:entrance:hub-exit");
            yield return VisitBar("dialRanger7");
            yield return ReadAt("dialRanger8",CampDialogue.Armourer);
            Require(session.World.campaign.completed.Contains("storyRanger"),"Нет завершения истории рейнджеров");
            yield return ReadAt("vendor_armor_help1",CampDialogue.Armourer);
            yield return ChooseDestination("workshop");
            yield return ReadAt("dialHelpCamp1","workshopIn");
            yield return ReadAt("dialHelpCamp2");
            foreach(string ventId in new[]{"zrR80cPE3Y16JWAp","hnFzfG3rGBwoTa8H"})
            {
                var inDoor=session.Travel.Points("workshop").First(p=>p.destination=="workshop:back:1");
                yield return TravelTo(inDoor.destination,inDoor.id);
                var vent=session.Travel.Points(inDoor.destination).Single(p=>p.exitInPlace && p.id.EndsWith(ventId,System.StringComparison.Ordinal));
                yield return TravelTo("workshop",vent.id);
                Require(Mathf.Abs(session.LocalActor.x-vent.Arrival.x)<.2f,"Выход в другом месте "+vent.id);
            }
            yield return ReadAt("dialHelpCamp3","helpCampOk");
            string ClosestReturn(string level)=>session.Travel.Points(level)
                .Where(p=>p.requiresOverlap && p.destination=="hub")
                .OrderBy(p=>p.Distance(session.LocalActor)).First().id;
            yield return TravelTo("hub",ClosestReturn("workshop"));
            int Caps()=>session.LocalActor.inventory.Where(i=>i.definition=="item:money").Sum(i=>i.count);
            int beforeCampReward=Caps();
            yield return ReadAt("vendor_armor_help2",CampDialogue.Armourer);
            Require(Caps()==beforeCampReward+10000,"Награда за восстановление цеха");
            yield return ChooseDestination("covert");
            yield return ReadAt(CouncilVisit.Invitation,"askari2");
            yield return ReadAt(CouncilVisit.Dialogue);
            yield return Until(()=>session.World.campaign.council==null);
            yield return TravelTo("hub","covert:entrance:hub-exit");
            yield return ChooseDestination("src");
            yield return ReadAt("dialHelpCovert2","steel");
            yield return TravelTo("hub","src:entrance:hub-exit");
            yield return ChooseDestination("hql");
            var legion=FactoryContentSources.Require(session.ServerWorld,"hql").GetComponent<FactoryLevelRoot>();
            Place(Approach(legion,legion.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string key) && key=="hqlIn"),session.LocalActor));
            yield return Until(()=>session.World.campaign.Done(CampaignAllies.Community,4));
            var commander=session.ServerWorld.Find(CampaignProgress.Centurion);
            Require(commander?.actorType=="zebra5-zebr" && commander.weapon==OriginalWeaponIds.Runtime("zebr",1),"Нет Центуриона с улучшенной винтовкой");
            yield return Defeat(CampaignProgress.Centurion);
            yield return Claim(InventorySource.BodyId(CampaignProgress.Centurion),"item:key_zebra");
            Require(session.World.doors.Count(d=>d.campaignKey=="key_zebra" && !d.switchLocked)==2,"Двери штаба заперты");
            yield return Claim(CampaignProgress.DocumentsSafe,"item:secret_doc");
            Require(CampaignAllies.CanReport(session.World.campaign),"Нет документов");
            yield return TravelTo("hub",ClosestReturn("hql"));
            yield return ChooseDestination("covert");
            yield return ReadAt("dialHelpCovert3","askari2");
            yield return ReadAt("dialHelpCovert4","velvet");
            yield return ReadAt(ObserverDeparture.First,ObserverDeparture.Npc);
            yield return Until(()=>session.World.campaign.departure==null);
            Require(session.World.campaign.objectives.ContainsKey("storyEncl"),"Нет задания Анклава");
            yield return TravelTo("hub","covert:entrance:hub-exit");
            yield return ChooseDestination("post");
            yield return ReadAt("dialEncl1","postStory1");
            yield return ReadAt(CampaignRoute.EnclaveDeparture,"postStory3");
            yield return Until(()=>session.LocalActor?.level=="encl" && !hud.RoomPresentationPending);
            var highExit=session.Travel.Points("encl").First(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(highExit.destination,highExit.id);
            var enclStage=session.Travel.Points(highExit.destination).Single(p=>p.destination=="encl:stage:1");
            yield return TravelTo(enclStage.destination,enclStage.id);
            var enclFork=session.Travel.Points(enclStage.destination).First(p=>WorldFactories.IsExitRoom(p.destination));
            yield return TravelTo(enclFork.destination,enclFork.id);
            var enclaveExit=session.Travel.Points(enclFork.destination).Single(p=>p.destination=="comm");
            yield return TravelTo("comm",enclaveExit.id);
            yield return ReadAt("dialEncl3","commStory0");
            var headquarters=FactoryContentSources.Require(session.ServerWorld,"comm").GetComponent<FactoryLevelRoot>();
            var reveal=headquarters.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out var key) && key==CampaignEnclave.Show);
            Place(Approach(headquarters,reveal,session.LocalActor));
            yield return Until(()=>!ActorPresence.Hidden(session.ServerWorld.Find(CampaignEnclave.Colonel)));
            yield return ReadAt("dialEncl4","commStory2");
            Require(session.ServerWorld.doors.Single(d=>d.campaignKey=="key_encl").CanInteract,"Дверь штаба заперта");
            yield return TravelTo("hub","comm:entrance:hub-exit");
            yield return ChooseDestination("covert");
            yield return ReadAt("dialEncl6",ObserverDeparture.Npc);
            yield return ReadAt("dialVelvet5","velvet");
            yield return ReadAt("dialWat2","observer");
            yield return ReadAt("dialWat3");
            Require(session.World.campaign.Done("storyHome",5),"Нет пути домой");
            yield return TravelTo("hub","covert:entrance:hub-exit");
            yield return ChooseDestination("pi");
            yield return ReadAt("dialMen1","stablePi0");
            yield return Until(()=>hud.Mentor.Darkness==1 && hud.Mentor.Opacity==1);
            Require(hud.BlocksGameplayInput && hud.Dialogue.Current==null &&
                hud.Mentor.Text==CampaignText.Read(MentorVisitView.Key).Replace("@lp",session.LocalActor.character),
                "Рассказ Наставнику между беседами в Стойле Пи");
            Capture("mentorMess");
            var artifacts=new[]{"item:kogit","item:amul_al","item:blackbook"};
            Require(artifacts.All(id=>InventoryJournal.Count(session.LocalActor,id)==1),"Не собраны артефакты");
            yield return ReadAt("dialMen2");
            Require(artifacts.All(id=>InventoryJournal.Count(session.LocalActor,id)==0),"Артефакты остались у игрока");
            yield return VisitResidents("pi","item:mod_trans");
            var quarters=session.Travel.Points("pi").First(p=>p.destination==CampaignStorm.PersonalRoom);
            yield return TravelTo(quarters.destination,quarters.id);
            yield return ReadAt("roomLP","stablePi1");
            yield return TravelTo("pi",quarters.arrivalPoint);
            yield return TravelTo("hub","pi:entrance:hub-exit");
            yield return ChooseDestination("covert");
            yield return ReadAt("dialStorm1","velvet");
            yield return TravelTo("hub","covert:entrance:hub-exit");
            yield return ChooseDestination("src");
            yield return ReadAt("dialStorm2","steel");
            evidence.stage="transformation";
            var potion=session.LocalActor.inventory.Single(i=>i.definition==RatForm.Item);
            session.RequestSkillBook(potion.id);
            yield return Until(()=>RatForm.Active(session.LocalActor));
            yield return new WaitForSecondsRealtime(.35f);
            Require(runtime.FindActorVisual(session.LocalActor.id) is AtlasActorVisual {SmallForm:true},"Не сменился облик");
            Capture("rat");
            session.RequestReturnToPony();
            yield return Until(()=>!RatForm.Active(session.LocalActor));
            if(InventoryJournal.Count(session.LocalActor,RatForm.Item)!=1)
                throw new System.InvalidOperationException("Потеряно зелье превращения");
            yield return TravelTo("hub","src:entrance:hub-exit");
            yield return ChooseDestination("art");
            evidence.stage="fort-tunnel";
            deadline=Time.unscaledTime+90;
            session.RequestSkillBook(potion.id);
            yield return Until(()=>RatForm.Active(session.LocalActor));
            Place(new Vector2(50.8f,45.2f));
            yield return Until(()=>RatForm.Dose(session.LocalActor)?.seconds<=1);
            yield return new WaitForSecondsRealtime(2);
            Require(RatForm.Active(session.LocalActor) && RatForm.Active(session.ServerWorld.Find(session.LocalActor.id)),
                "Таймер вернул пони внутри стены");
            Capture("fort-tunnel");
            Place(new Vector2(54,44.8f));
            yield return Until(()=>!RatForm.Active(session.LocalActor));
            yield return Until(()=>runtime.FindActorVisual(session.LocalActor.id) is PonyVisual);
            Require(InventoryJournal.Count(session.LocalActor,RatForm.Item)==1,"Повторное использование зелья");
            var fort=FactoryContentSources.Require(session.ServerWorld,"art").GetComponent<FactoryLevelRoot>();
            Place(Approach(fort,fort.Objects.Single(x=>x.Source.Params.TryGetValue("scr",out string key) && key=="fortRocks1"),session.LocalActor));
            yield return Until(()=>session.World.campaign.Done(CampaignStorm.Quest,3));
            yield return ReadAt("dialStorm3","fortRocks2");
            Require(session.ServerWorld.doors.Count(d=>d.campaignKey=="fortRocks2" && !d.Blocks)==3,"Не открылись поля в форте");
            yield return ReadAt("dialStorm4","calam5");
            yield return TravelTo("hub","art:entrance:hub-exit");
            yield return ChooseDestination("src");
            yield return ReadAt("dialStorm5","steel");
            yield return ReadAt("dialStorm6");
            Require(session.World.campaign.objectives.ContainsKey(CampaignStorm.Battle),"Нет задания обороны");
            yield return TravelTo("hub","src:entrance:hub-exit");
            yield return ChooseDestination("pi_atk");
            yield return ReadAt("dialFin1","stablePi2");
            yield return ReadAt("dialFin2","sc32");
            yield return ReadAt("dialFin3","stablePi3");
            yield return TravelTo(CampaignFinal.Shelter);
            yield return ReadAt("dialFin4","stablePi4");
            yield return ReadAt("dialFin5");
            yield return ReadAt("alicornArmor");
            yield return TravelTo("pis");
            var issued=session.LocalActor.inventory.Where(i=>CampaignArmory.Issued(i.id)).Select(i=>i.id).ToArray();
            Require(issued.Length==5,"Не получено оружие брони");
            evidence.stage="armament";
            // Spend only the points earned so far, through the regular allocation command.
            var profile=session.LocalActor.progression;
            var build=new[]{("smallguns",20),("tele",14),("medic",14),("barter",14),("science",9)};
            int budget=profile.skillPoints;
            var changes=new System.Collections.Generic.List<SkillAllocation>();
            foreach(var (skillId,goal) in build)
            {
                int current=profile.SkillPointsIn(skillId),amount=Mathf.Min(budget,goal-current);
                if(amount<=0)continue;
                changes.Add(new SkillAllocation {id=skillId,expected=current,amount=amount});
                budget-=amount;
            }
            if(changes.Count>0)session.RequestSkillAllocation(changes.ToArray());
            yield return Until(()=>changes.All(c=>session.LocalActor.progression.SkillPointsIn(c.id)==c.expected+c.amount));
            Require(session.LocalActor.progression.SkillPointsIn("smallguns")==20,"Недостаточно очков за кампанию");
            string gun=session.LocalActor.inventory.Single(item=>CampaignArmory.Issued(item.id) &&
                item.definition==OriginalWeaponIds.Runtime("a_fire",0)).id;
            hud.EquipWeaponItem(gun);
            yield return Until(()=>session.ServerWorld.Find(session.LocalActor.id).equippedWeaponItem==gun);
            yield return ReadAt("dialFB1","steel3");
            yield return ReadAt("dialFB2","askari4");
            evidence.stage="reload-suit";
            yield return LeaveWorld();
            yield return UiPointerProbe.Click(Rect(menu.Host));
            yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
            Require(session.World.worldId==introWorld && session.LocalActor.level=="pis" &&
                session.LocalActor.equippedWeaponItem==gun &&
                session.LocalActor.inventory.Count(i=>CampaignArmory.Issued(i.id))==issued.Length &&
                issued.All(id=>InventoryStacks.Find(session.LocalActor,id)!=null),"Не восстановлена экипировка при загрузке");
            evidence.stage="suit-recovery";
            // Isolated solo story probe only. Leave weapons, incoming hits, shield, mana and enemy AI intact.
            Require(runtime.Options.Smoke=="characters-campaign" && session.LocalActor.owner==session.LocalOwner,
                "Тестовое восстановление пилота допустимо только в одиночной проверке кампании.");
            float restored=0;
            void RestorePilot(ActorState pilot,bool publish=false)
            {
                if(pilot.down || !CampaignSuit.Active(pilot))return;
                float limit=PlayerRadiation.HealthLimit(pilot);
                if(pilot.health>=limit)return;
                restored+=limit-pilot.health;
                pilot.health=limit;
                if(publish){pilot.revision++;session.PublishActor(pilot);}
            }
            RestorePilot(session.LocalActor,true);
            Debug.Log($"Campaign assisted flight, HP restored before takeoff={restored:F0}");
            restored=0;
            Debug.Log($"Campaign ready hp={session.LocalActor.health}, mana={session.LocalActor.mana}, skills="+
                string.Join(",",build.Select(s=>s.Item1+"="+session.LocalActor.progression.SkillPointsIn(s.Item1))));
            yield return ReadAt("dialFB3","calam6");
            yield return ReadAt(CampaignRoute.Flight,"calam6");
            yield return Until(()=>session.LocalActor?.level=="thunder" && !hud.RoomPresentationPending);
            IEnumerator DefeatStructure(string targetId,string picture)
            {
                deadline=Time.unscaledTime+90;
                evidence.stage="fire-"+picture;
                yield return Until(()=>runtime.LevelPresentationReady && !hud.RoomPresentationPending &&
                    session.World.Find(targetId)?.owner==session.LocalOwner);
                var target=session.World.Find(targetId);
                Require(target.health>0 && CampaignSuit.Active(session.LocalActor) && session.LocalActor.equippedWeaponItem==gun,
                    "Нет цели или выданного оружия "+targetId);
                var room=runtime.Geometry.Get(target.level);
                var station=CampaignGunneryProbe.Station(room,session.LocalActor,target,session.World.actors);
                bool flight=targetId==CampaignFinal.ShipId;
                Vector2 Aim()=>flight?CampaignGunneryProbe.Aim(session.World.Find(targetId)):station.aim;
                if(flight)
                {
                    var takeoff=session.LocalActor.Position;
                    Require(room.IsOpenSkyAt(takeoff),"Вход в бой вне воздушной комнаты "+takeoff);
                    var saved=runtime.CommandSource;
                    try
                    {
                        runtime.CommandSource=()=>new PlayerCommand {
                            movement=CampaignGunneryProbe.Steer(session.LocalActor,station.position),hasAim=true,aim=Aim()};
                        deadline=Time.unscaledTime+20;
                        yield return Until(()=>Vector2.Distance(session.LocalActor.Position,station.position)<.06f &&
                            session.LocalActor.Velocity.magnitude<.1f);
                        Debug.Log($"Campaign sky PASS {takeoff} → {session.LocalActor.Position}");
                    }
                    finally{runtime.CommandSource=saved;}
                }
                else Debug.Log($"Campaign reactor entrance {session.LocalActor.Position}");
                float last=session.ServerWorld.Find(targetId).health;
                int fired=0,reloads=0,commands=0;
                var sounds=runtime.Audio;
                int localShots=sounds.LocalShots,remoteShots=sounds.RemoteShots;
                int skipped=sounds.RejectedVoices,tails=sounds.ReclaimedTails;
                float nextLog=Time.unscaledTime;
                float start=Time.unscaledTime;
                int rounds=WeaponAmmunition.Magazine(session.LocalActor,session.LocalActor.weapon).rounds;
                deadline=Time.unscaledTime+90;
                var input=runtime.CommandSource;
                float takeoffTime=Time.time;
                float health=session.LocalActor.health,shield=0;

                Debug.Log($"Campaign live fire {targetId} from {station.position}, aim {station.aim}, hp={last}, fly={flight}");
                // Multiple confirmed hits can arrive between two rendered frames. Restore after each
                // one, before the receiver publishes its own result, without sending a second message.
                void RecoverHit(DamageResult result)
                {
                    if(session.LocalActor is {} local && local.id==result.actor && local.level==room.id)
                        RestorePilot(local);
                }
                if(flight)runtime.Combat.DamageApplied+=RecoverHit;
                try
                {
                    runtime.CommandSource=()=>
                    {
                        commands++;
                        bool ready=Time.unscaledTime-start>.5f && !runtime.Combat.Reload.Active;
                        var aim=Aim();
                        var move=flight?CampaignGunneryProbe.Steer(session.LocalActor,station.position):default;
                        return new PlayerCommand {hasAim=true,aim=aim,fire=ready && rounds>0,reload=ready && rounds==0,
                            sprint=flight && session.LocalActor.mana>12 && move.sqrMagnitude>.8f,
                            defend=flight && session.LocalActor.shieldCooldown<=0 && session.LocalActor.shieldHealth<=0,
                            movement=move};
                    };
                    yield return new WaitForSecondsRealtime(.35f);
                    var panel=hud.GetComponentInChildren<CombatHudView>(true);
                    Require(panel!=null && panel.BossFrame.isActiveAndEnabled && panel.BossFill.isActiveAndEnabled &&
                        Mathf.Approximately(panel.BossFill.rectTransform.localScale.x,1),"Нет полной шкалы перед боем с "+targetId);
                    Require(runtime.FindActorVisual(session.LocalActor.id) is PonyVisual pony &&
                        pony.CurrentDrawPlan.VisualIds.Contains("pony.armor.ali"),"Нет сюжетной брони перед боем с "+targetId);
                    if(flight)
                    {
                        var field=runtime.FindActorVisual(session.LocalActor.id).GetComponentInChildren<ActorShield>(true);
                        Require(field && field.Surface.enabled && session.LocalActor.shieldHealth>0 &&
                            session.LocalActor.shieldCooldown>0,"Не поднят щит пилота");
                        Debug.Log($"Campaign shield PASS {session.LocalActor.shieldHealth}, manaHP={ManaHealth.Current(session.LocalActor.progression)}");
                    }
                    Debug.Log("Campaign boss HUD PASS "+targetId);
                    Capture(picture);
                    bool approaching=flight,above=flight;
                    while(!session.ServerWorld.Find(targetId).down)
                    {
                        yield return null;
                        var pilot=session.LocalActor;
                        if((approaching || above) && ThunderFlight.Of(session.World.Find(targetId)) is {phase:>0} motion)
                        {
                            if(approaching){Capture("ship-east");approaching=false;}
                            if(above && motion.angle>=170 && motion.angle<190){Capture("ship-north");above=false;}
                        }
                        if(commands==0 && Time.unscaledTime>start+5)
                            throw new System.InvalidOperationException("Нет ввода в бою с "+targetId);
                        Require(pilot!=null && !pilot.down && pilot.level==room.id &&
                            pilot.equippedWeaponItem==gun,$"Прерван бой с {targetId}, пилот {pilot?.Position}, HP {pilot?.health}, нокдаун {pilot?.down}, уровень {pilot?.level}, оружие {pilot?.weapon}, цель {last}, выстрелов {fired}.");
                        if(pilot.health<health || pilot.shieldHealth<shield-1)
                            Debug.Log($"Campaign pilot hit t={Time.time-takeoffTime:F1} p={pilot.Position} v={pilot.Velocity} hp={pilot.health:F0} (-{health-pilot.health:F0}), shield={pilot.shieldHealth:F0}, mana={pilot.mana:F1}");
                        if(flight)RestorePilot(pilot,true);
                        health=pilot.health;shield=pilot.shieldHealth;
                        int left=WeaponAmmunition.Magazine(pilot,pilot.weapon).rounds;
                        if(left>rounds)reloads++;
                        else fired+=rounds-left;
                        rounds=left;
                        var serverTarget=session.ServerWorld.Find(targetId);
                        if(serverTarget.health<last)
                        {
                            last=serverTarget.health;
                            if(last==0 || Time.unscaledTime>=nextLog)
                            {
                                Debug.Log($"Campaign fire progress {targetId} {pilot.Position} hp={last}, shots={fired}, commands={commands}, pilot={pilot.health}, damage={pilot.damageSequence}");
                                nextLog=Time.unscaledTime+20;
                            }
                            deadline=Time.unscaledTime+30;
                        }
                        if(fired>8000 || Time.unscaledTime>deadline-1 || fired==0 && Time.unscaledTime>start+10)
                            throw new System.InvalidOperationException($"Нет прогресса боя {targetId}, позиция {pilot.Position}, цель {station.aim}, HP {last}, выстрелов {fired}, перезарядок {reloads}.");
                    }
                }
                finally
                {
                    if(flight)runtime.Combat.DamageApplied-=RecoverHit;
                    runtime.CommandSource=input;
                }
                if(flight)Debug.Log($"Campaign assisted flight complete, restored HP={restored:F0}");
                Require(last==0 && fired>1,"Нет подтверждённого разрушения "+targetId);
                Debug.Log($"Campaign audio {targetId}, local={sounds.LocalShots-localShots}, remote={sounds.RemoteShots-remoteShots}, tails={sounds.ReclaimedTails-tails}, rejected={sounds.RejectedVoices-skipped}");
                Debug.Log($"Campaign live fire PASS {targetId}, shots={fired}, reloads={reloads}, seconds={Time.unscaledTime-start:F1}");
                deadline=Time.unscaledTime+90;
            }
            yield return DefeatStructure(CampaignFinal.ShipId,"ship");
            yield return ReadAt(ThunderBoarding.Dialogue);
            yield return Until(()=>session.World.campaign.boarding is {phase:ThunderBoarding.Phase.Pulling});
            var airship=session.World.Find(CampaignFinal.ShipId);
            var wreckPosition=airship.Position;
            int beforeBoarding=session.LocalActor.lifecycleSequence;
            Require(airship.down && airship.vy==0 && hud.BlocksGameplayInput &&
                runtime.Geometry.Get(ThunderBoarding.Level).IsOpenSkyAt(session.LocalActor.Position),
                "После разговора пилот должен остаться в небе у подбитого корабля.");
            yield return Until(()=>session.World.campaign.boarding==null);
            Require((wreckPosition-session.World.Find(CampaignFinal.ShipId).Position).sqrMagnitude<.0001f &&
                session.LocalActor.lifecycleSequence==beforeBoarding+1,
                "Корабль упал или высадка не подтверждена.");
            Debug.Log($"Campaign boarding PASS {wreckPosition} => {session.LocalActor.Position}");
            var deckInput=runtime.CommandSource;
            try
            {
                var layout=runtime.Geometry.Get("thunder");
                var panel=session.World.mechanismButtons.Single(b=>b.id==CampaignFinal.Control);
                var door=session.Travel.Find("thunder:onward","thunder");
                IEnumerator WalkTo(Vector2 goal)
                {
                    evidence.stage="deck-"+goal;
                    deadline=Time.unscaledTime+45;
                    runtime.CommandSource=()=>CampaignGunneryProbe.Walk(session.LocalActor,layout,goal);
                    yield return Until(()=>CampaignGunneryProbe.Reached(session.LocalActor,goal));
                    Debug.Log($"Campaign deck PASS {session.LocalActor.Position}, HP {session.LocalActor.health}");
                }
                yield return Until(()=>!layout.IsOpenSkyAt(session.LocalActor.Position));
                foreach(var goal in CampaignGunneryProbe.Deck(panel.x))yield return WalkTo(goal);
                Require(session.Mechanisms.RequestActivation(panel.id),"Не отправлена команда пульта палубы");
                yield return Until(()=>panel.doors.All(key=>session.World.FindDoor(key)?.Blocks==false));
                yield return WalkTo(door.Arrival);
                Require(door.Rejection(session.LocalActor)==null,"Дверь реактора вне досягаемости");
            }
            finally {runtime.CommandSource=deckInput;}
            yield return TravelTo(CampaignFinal.Reactor);
            Require(issued.All(id=>InventoryStacks.Find(session.LocalActor,id)!=null),"Смена комплекта при абордаже");
            yield return DefeatStructure(CampaignFinal.CoreId,"reactor");
            yield return ReadAt("dialFB6");
            try
            {
                evidence.stage="core-corridor";
                deadline=Time.unscaledTime+40;
                runtime.CommandSource=()=>new PlayerCommand{movement=hud.Dialogue.IsOpen?Vector2.zero:Vector2.right};
                yield return Until(()=>hud.Dialogue.Current=="dialFB7");
                Require(hud.Dialogue.FallClipsPlayed==1 && runtime.Music.CurrentTrack=="music_fall_1","Нет начала сцены падения");
                var frame=hud.Dialogue.FallFrame;
                Require(frame.height>0 && Mathf.Abs(frame.width/frame.height-1.92f)<.002f,"Пропорции кадра падения "+frame);
                Debug.Log($"Campaign corridor PASS {session.LocalActor.Position}, frame={frame}");
            }
            finally {runtime.CommandSource=deckInput;}
            yield return ReadAt("dialFB7");
            yield return ReadAt("dialFB8");
            yield return Until(()=>hud.Dialogue.Current=="dialFB9" && hud.Dialogue.FallClipsPlayed==3);
            Require(runtime.Music.CurrentTrack=="music_fall_2","Нет второй части музыки падения");
            yield return ReadAt("dialFB9");
            Require(hud.Dialogue.FallClipsPlayed==4,"Пропущен фрагмент падения");
            yield return Until(()=>session.LocalActor.level=="grave" && !hud.RoomPresentationPending);
            Capture("grave");
            Require(runtime.Music.CurrentTrack=="music_end","Нет музыки эпилога");
            Require(!session.LocalActor.inventory.Any(i=>CampaignArmory.Issued(i.id)) &&
                !session.LocalActor.weaponShortcuts.Any(s=>CampaignArmory.Issued(s.item)),"Оружие брони после финала");
            int armorBefore=InventoryJournal.Count(session.LocalActor,GraveOpening.Reward);
            yield return ReadAt("dialEnd0","vse");
            yield return Until(()=>InventoryJournal.Count(session.LocalActor,GraveOpening.Reward)==armorBefore+1);
            yield return new WaitForSecondsRealtime(.35f);
            Capture("gathering");
            yield return VisitResidents("grave","item:blackbook");
            // The route omits most optional jobs. Isolate the threshold test to this smoke save.
            if(goodEnding)
            {
                Debug.Log($"Проверка эпилога. В тесте репутация {session.ServerWorld.campaign.reputation} → 70.");
                session.ServerWorld.campaign.reputation=70;
                session.CommitWorld();
                yield return Until(()=>session.World.campaign.reputation==70);
            }
            var grave=FactoryContentSources.Require(session.ServerWorld,"grave").GetComponent<FactoryLevelRoot>();
            var zones=grave.Objects.Where(CampaignAreas.EndingMusicZone).OrderBy(p=>p.Position.x).ToArray();
            Require(zones.Length==2,"Зоны музыки эпилога");
            var gate=zones[goodEnding?1:0];
            var exitMarker=grave.Objects.Single(p=>p.Room==gate.Room &&
                p.Source.Params.TryGetValue("scr",out string action) && action=="endgame");
            Place(Approach(grave,gate,session.LocalActor));
            yield return Until(()=>FactoryContentSources.InEndingMusicZone(session.World,session.LocalActor));
            Require(runtime.Music.CurrentTrack==(goodEnding?"music_fall_2":"music_end"),"Музыка на подходе к "+gate.Id);
            Debug.Log($"Campaign music_rep {gate.Id} {runtime.Music.CurrentTrack}");
            yield return ReadAt("dial_endgame",exitMarker.Source.Id);
            Require(session.World.campaign.completed.Contains(CampaignStorm.Battle),"Нет записи о финале");
            yield return Until(()=>session.LocalActor.level=="hub" && !hud.RoomPresentationPending);
            Capture("hub");
            evidence.stage="continue-after-epilogue";
            // Reproduce a saved box in free fall on a map without active players.
            // Admission must not load that room just to compute a historical speed limit.
            var dormant=WorldProps.All(session.ServerWorld).First(p=>p.level=="mane" && PropImpactRules.IsBox(p));
            string fallingId=dormant.id;
            dormant.vy=-10.415806f;
            WorldChanges.Mark(session.ServerWorld,dormant);
            session.CommitWorld();
            string finishedWorld=session.World.worldId;
            yield return LeaveWorld();
            yield return ReloadEpilogue(finishedWorld,fallingId);

            IEnumerator ReloadEpilogue(string expectedWorld,string expectedBox)
            {
                evidence.stage="continue-after-epilogue";
                deadline=Time.unscaledTime+120;
                yield return UiPointerProbe.Click(Rect(menu.Host));
                if(!string.IsNullOrEmpty(evidence.worldId))
                {
                    // Only the isolated copy may cross a content revision in this probe.
                    yield return Until(()=>session.LocalActor!=null || hud.CharacterContent.ConfirmRect!=null ||
                        hud.NetworkLobby.ContentConfirmRect!=null);
                    if(hud.CharacterContent.ConfirmRect!=null)
                    {
                        Capture("epilogue-character-content");
                        yield return UiPointerProbe.Click(hud.CharacterContent.ConfirmRect);
                        evidence.characterConsent=true;
                        yield return Until(()=>session.LocalActor!=null || hud.NetworkLobby.ContentConfirmRect!=null);
                    }
                    if(hud.NetworkLobby.ContentConfirmRect!=null)
                    {
                        Capture("epilogue-world-content");
                        yield return UiPointerProbe.Click(hud.NetworkLobby.ContentConfirmRect);
                        evidence.worldConsent=true;
                    }
                }
                yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
                Require(CampaignFinal.GoodEnding(session.World.campaign.reputation)==goodEnding,"Репутация после эпилога");
                Require(session.World.worldId==expectedWorld && session.World.campaign.conversations.Contains("dial_endgame") &&
                    !hud.Dialogue.IsOpen,"После продолжения потерян эпилог");
                Require(session.World.campaign.fortPotionRecipients?.Contains(session.LocalActor.id)==true &&
                    InventoryJournal.Count(session.LocalActor,RatForm.Item)==1,"После продолжения изменена выдача зелья");
                var missing=CampaignCatalog.Load().MainQuests.Except(session.World.campaign.completed).ToArray();
                Require(missing.Length==0,"После продолжения остались задания "+string.Join(", ",missing));
                var frozen=WorldProps.Find(session.ServerWorld,expectedBox);
                Require(session.StartupRooms.Deferred("mane") && frozen!=null &&
                    PropImpactRules.Dangerous(new Vector2(frozen.vx,frozen.vy)),"После загрузки потеряно движение ящика "+expectedBox);
                Capture("epilogue-reloaded");
                yield return ChooseDestination("mane");
                Require(!session.StartupRooms.Deferred("mane"),"Не восстановлен Мэйнхэттен");
                yield return LeaveWorld();
            }
            Finish(true,"Тоннели, поверхность, лагерь, планы завода, оба слоя отдела исследований, Фолс Спрингс, Стойло, когитатор, гаражи, крыша, башня МТН, амулет, Кантерлот, Чёрная Книга, водоочистная станция, военная база, Ковертсайн, цех, штаб Легиона, Анклав, Наблюдатель, Стойло Пи, форт Рокс, оборона, Тандерхед, реактор, эпилог и возврат, пропуск обучения, диалоги лагеря, журнал, продолжение и отдельная свободная игра.");
        }
    }
}
