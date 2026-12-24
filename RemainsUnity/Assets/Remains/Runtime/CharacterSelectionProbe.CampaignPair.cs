using System.Collections;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    // Two standalone players, independent save roots. Only the readiness and test interruption
    // signals use files. Rejoin, story state and recovery use the game protocol.
    public sealed partial class CharacterSelectionProbe
    {
        IEnumerator ReadPairLines(string dialogue,string tag,System.Action<int> inspectPage=null)
        {
            var panel=runtime.Hud.Dialogue;
            yield return Until(()=>panel.Current==dialogue);
            int length=CampaignCatalog.Load().Length(dialogue);
            for(int page=0;page<length;page++)
            {
                yield return Until(()=>panel.Current==dialogue && panel.PageIndex==page && panel.Continue.interactable);
                inspectPage?.Invoke(page);
                yield return UiPointerProbe.Click(Rect(panel.Continue));
            }
            yield return Until(()=>runtime.Session.World.campaign.conversations.Contains(dialogue));
            Debug.Log($"{tag} PASS {dialogue} pages={length}");
        }

        private IEnumerator WaitForCampaignGuest()
        {
            evidence.stage="late-guest";
            var session=runtime.Session;
            evidence.worldId=session.World.worldId;
            File.WriteAllText(runtime.Options.Report+".world-ready",evidence.worldId);
            yield return Until(()=>session.ServerWorld.actors.Any(a=>a.player && a.connected && a.character=="pony-guest"));
            evidence.remoteJoinedSelected=true;
        }

        private bool InterruptWelcome=>Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory)
            && File.Exists(runtime.Options.Report+".interrupt-welcome");

        private void ReportInterruption(string stage,string detail)
        {
            evidence.stage=stage;
            evidence.detail=detail;
            string path=runtime.Options.Report+".drop-ready";
            File.WriteAllText(path+".tmp",JsonUtility.ToJson(evidence));
            File.Move(path+".tmp",path);
        }

        // Host capture to remote acknowledgement includes both disk writes and the return trip.
        // The age of the previous acknowledged snapshot just before replacement is an upper
        // bound for this sample, not the age of an unacknowledged copy already on the guest.
        private IEnumerator MeasureMovingRecovery()
        {
            evidence.stage="moving-backups";
            var session=runtime.Session;
            var input=runtime.CommandSource;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var captures=new System.Collections.Generic.List<(RecoverySnapshot snapshot,long ms,float x)>();
            float low=float.PositiveInfinity,high=float.NegativeInfinity;
            long previous=-1,slowest=0,oldest=0;
            int samples=0;
            void CapturePoint(RecoverySnapshot snapshot)
            {
                float x=session.ServerWorld.Find(session.LocalActor.id).x;
                captures.Add((snapshot,clock.ElapsedMilliseconds,x));
                low=Mathf.Min(low,x);high=Mathf.Max(high,x);
            }
            void Receipt(int peer,string hash,long revision)
            {
                if(peer==NetworkServer.localConnection.connectionId)return;
                long now=clock.ElapsedMilliseconds;
                int index=captures.FindIndex(c=>c.snapshot.Revision==revision && c.snapshot.Id==hash);
                if(index<0)return; // A receipt for an earlier capture, including the rejoin.
                var point=captures[index];
                // The hash alone cannot tell whether the canonical copy used an old pose.
                var saved=point.snapshot.CreateLiveWorld().Find(session.LocalActor.id);
                Require(saved!=null && Mathf.Abs(saved.x-point.x)<.001f,
                    $"В подтверждённой копии {hash} устарела позиция хозяина, ожидалось {point.x}, получено {saved?.x}.");
                captures.RemoveRange(0,index+1);
                if(previous>=0)oldest=System.Math.Max(oldest,now-previous);
                slowest=System.Math.Max(slowest,now-point.ms);
                previous=point.ms;
                samples++;
                evidence.selectedSnapshot=hash;
                Debug.Log($"Campaign backup {samples} {hash} x={point.x:F2} capturedMs={point.ms} ackMs={now}");
            }
            session.RecoveryCaptured+=CapturePoint;
            session.RecoveryAcknowledged+=Receipt;
            try
            {
                runtime.CommandSource=()=>new Remains.Gameplay.PlayerCommand {
                    movement=clock.ElapsedMilliseconds%3600<1800?Vector2.left:Vector2.right};
                yield return Until(()=>samples>=6 || clock.Elapsed.TotalSeconds>55);
                Require(samples>=6 && high-low>.5f,"Нет шести подтверждений разных позиций в лагере.");
                evidence.detail=$"Подтверждений {samples}, разброс X {high-low:F2} м, максимум до ответа {slowest} мс, наибольший возраст предыдущей подтверждённой копии {oldest} мс.";
                Debug.Log("Campaign moving backup PASS "+evidence.detail);
            }
            finally
            {
                runtime.CommandSource=input;
                session.RecoveryCaptured-=CapturePoint;
                session.RecoveryAcknowledged-=Receipt;
            }
        }

        private bool AutoHandoff=>Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory) &&
            File.Exists(runtime.Options.Report+".handoff");

        private bool GroupHandoff=>AutoHandoff && File.Exists(runtime.Options.Report+".group");

        private IEnumerator ConsentToHandoff(bool submit=false)
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            Require(!session.Handoff.Willing,"Согласие сохранилось от другого входа.");
            runtime.Hud.ToggleMenu();yield return null;
            var pause=hud.GetComponentInChildren<PauseMenuView>(true);
            var button=pause.FriendlyFire;
            if(HoundProbe)
            {
                Require(session.LocalActor.level==HuntLevel,"Согласие должно проверяться на заводе.");
                bool refreshed=false;
                void Observe()=>refreshed=true;
                session.Changed+=Observe;
                try
                {
                    session.LocalActor.revision++;
                    session.PublishActor(session.LocalActor);
                    yield return Until(()=>refreshed);
                }
                finally{session.Changed-=Observe;}
                Require(button.isActiveAndEnabled && !pause.FriendlyDecision.gameObject.activeSelf,
                    "После сетевого обновления изменился набор кнопок гостя.");
            }
            yield return Until(()=>button.isActiveAndEnabled && button.IsInteractable() && !hud.RoomPresentationPending);
            if(submit)
            {
                var events=UnityEngine.EventSystems.EventSystem.current;
                button.OnSubmit(new UnityEngine.EventSystems.BaseEventData(events));
                yield return null;
            }
            else yield return UiPointerProbe.Click(Rect(button));
            Require(session.Handoff.Willing,$"Нет согласия {session.CharacterId}, submit={submit}, кнопка={button.isActiveAndEnabled}, доступна={button.IsInteractable()}, сеть={NetworkClient.isConnected}, передача={session.Handoff.Frozen}.");
            runtime.Hud.ToggleMenu();
        }

        private static bool ReturnedGroup(WorldState world)=>world.actors.Count(a=>a.player && a.connected)==2 &&
            world.actors.Count(a=>a.player && a.character=="pony-guest")==1 &&
            world.actors.Count(a=>a.player && a.character=="pony-follower")==1 &&
            world.actors.Any(a=>a.player && a.connected && a.character=="pony-guest") &&
            world.actors.Any(a=>a.player && a.connected && a.character=="pony-follower");

        private IEnumerator CampaignFollower()
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            evidence.stage="third-join";
            session.StartClient();
            yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
            var original=session.World;
            evidence.worldId=original.worldId;
            Require(original.actors.Count(a=>a.player && a.connected)==3 &&
                session.LocalActor.character=="pony-follower","Третий игрок не попал в группу.");
            evidence.stage="third-backup";
            void Receipt(RecoverySnapshot copy)
            {
                if(session.World?.branchId==original.branchId)evidence.selectedSnapshot=copy.Id;
            }
            session.RecoveryPersisted+=Receipt;
            try
            {
                yield return Until(()=>!string.IsNullOrEmpty(evidence.selectedSnapshot));
                evidence.stage="third-consent";
                yield return ConsentToHandoff(submit:true);
                evidence.stage="third-return";
                yield return Until(()=>session.World!=null && session.World.branchId!=original.branchId &&
                    session.LocalActor!=null && !hud.RoomPresentationPending);
            }
            finally{session.RecoveryPersisted-=Receipt;}
            var world=session.World;
            Require(!NetworkServer.active && !session.Handoff.Willing && world.worldId==original.worldId &&
                world.ancestors.Last().branchId==original.branchId && session.LocalActor.character=="pony-follower" &&
                ReturnedGroup(world) && world.campaign.Done("storyMain",1) &&
                world.campaign.completed.Count(q=>q=="storyContact")==1 &&
                world.campaign.conversations.Contains("vendor_bar_task"),"Группа, ветка, персонаж или задание после перехода неверны.");
            evidence.savedVerified=true;
            Debug.Log($"HostFollow PASS: третий участник вернулся на ветку {world.branchId}, мир {world.worldId}.");
            yield return LeaveWorld();
            Finish(true,"Третий игрок вернулся к назначенному хосту автоматически.");
        }

        IEnumerator ObservePairStep(bool host,string step)
        {
            string report=runtime.Options.Report;
            string other=Path.Combine(Path.GetDirectoryName(report),host?"guest.json":"host.json");
            string tag=".step-"+step;
            File.WriteAllText(report+tag,step);
            yield return Until(()=>File.Exists(other+tag) || File.Exists(other));
            Require(File.Exists(other+tag),"Второй участник завершил проверку раньше срока "+step);
        }

        void PlacePairPlayer(Vector2 position)
        {
            var session=runtime.Session;
            var player=session.LocalActor;
            player.Position=position;player.Velocity=Vector2.zero;player.revision++;
            runtime.WorldCamera.transform.position=new Vector3(position.x,position.y+1,-10);
            session.PublishActor(player);
            session.PublishPose(player);
        }

        private IEnumerator CampaignHandoff()
        {
            var session=runtime.Session;
            if(RoadPairProbe)yield return BeginRoadMeeting();
            if(ObserverPairProbe)yield return PrepareObserver(true);
            if(PhoenixProbe)PreparePhoenixReward();
            evidence.stage="guest-leave";
            bool Connected()=>session.ServerWorld.actors.Any(a=>a.player && a.connected && a.character=="pony-guest");
            yield return Until(()=>!Connected());
            if(ObserverPairProbe)yield return ReadPairLines(ObserverDeparture.First,"ObserverFirst");
            evidence.stage="guest-rejoin";
            if(InterruptWelcome)
            {
                // In AdmitPreparedEntry this event runs inside PrepareRecovery, before SendFullWorld.
                // Only the disposable batch host waits here. No welcome or final flush can get out.
                void BeforeSend(RecoverySnapshot snapshot)
                {
                    if(!Connected())return;
                    evidence.selectedSnapshot=snapshot.Id;
                    ReportInterruption("before-welcome",$"Повторный вход, ревизия {snapshot.Revision} ещё не отправлена.");
                    System.Threading.Thread.Sleep(30000);
                    Require(false,"Стенд не прервал работу хоста до отправки снимка.");
                }
                session.RecoveryCaptured+=BeforeSend;
                try{yield return Until(Connected);}
                finally{session.RecoveryCaptured-=BeforeSend;}
                Require(false,"Вход завершился без перехвата снимка.");
                yield break;
            }
            yield return Until(Connected);
            Require(session.ServerWorld.actors.Count(a=>a.player && a.character=="pony-guest")==1,"При возврате создано второе тело.");
            if(PhoenixProbe)
            {
                evidence.stage="whistle-backup";
                yield return Until(()=>session.ServerWorld.campaign.phoenix.whistleRevision==2 && VisibleBirds()==1);
                yield return CheckPhoenixAttack();
            }
            if(GhoulPairProbe)yield return HostPull();
            if(HoundProbe)yield return HostHunt();
            if(FallsProbe)yield return HostFalls();
            if(MinePairProbe)yield return HeldMineTogether(true);
            if(PatrolPairProbe)yield return WithPatrolSimulation(PatrolTogether(true));
            if(TrapPairProbe)yield return HostTrapPair();
            if(LiftPairProbe)yield return HostLiftPair();
            if(BunkerPairProbe)yield return BunkerTogether(true);
            if(WorkshopPairProbe)yield return WorkshopTogether(true);
            if(LegionPairProbe)yield return LegionTogether(true);
            if(FortPairProbe)yield return HostFortPair();
            if(GaragePairProbe)yield return HostGaragePair();
            if(RescueProbe)yield return RescueTogether(true);
            if(UltraPairProbe)yield return UltraTogether(true);
            if(StartArenaProbe())yield return HostArenaPair();
            if(CellarPairProbe)yield return HostCellarPair();
            if(PiPairProbe)yield return PiTogether(true);
            if(RegionPairProbe)yield return CrossRegions(true);
            if(RoadPairProbe)yield return VisitVillage(true);
            if(ObserverPairProbe)yield return MeetObserverAgain(true);
            if(CouncilPairProbe)yield return AttendCouncil(true);
            if(DeparturePairProbe)yield return DepartTogether(true);
            evidence.stage="guest-backup";
            long revision=session.ServerWorld.revision;
            bool durable=false;
            void Acknowledged(int peer,string hash,long seen)
            {
                if(peer!=NetworkServer.localConnection.connectionId && seen>=revision)
                {
                    durable=true;
                    evidence.selectedSnapshot=hash;
                }
            }
            session.RecoveryAcknowledged+=Acknowledged;
            try{yield return Until(()=>durable);}
            finally{session.RecoveryAcknowledged-=Acknowledged;}
            if(boardingMode!=null)yield return BoardTogether(true);
            if(boardingMode=="finale")yield return FinishTogether(true);
            if(Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory) &&
                File.Exists(runtime.Options.Report+".drop-request"))
            {
                // A separate test runner cuts off this isolated host after the guest's receipt.
                // Keep serving normally. A graceful leave here would invalidate the test.
                bool motion=File.Exists(runtime.Options.Report+".measure-motion");
                if(motion)yield return MeasureMovingRecovery();
                ReportInterruption("drop-ready",motion?evidence.detail:"Гость подтвердил резервную копию перед обрывом.");
                yield return new WaitForSecondsRealtime(30);
                Require(false,"Стенд не прервал работу тестового хоста.");
                yield break;
            }
            evidence.stage="host-leave";
            if(AutoHandoff)
            {
                yield return Until(()=>session.Handoff.Ready);
                if(GroupHandoff)
                {
                    evidence.stage="third-ready";
                    File.WriteAllText(runtime.Options.Report+".follow-ready",evidence.worldId);
                    yield return Until(()=>NetworkServer.connections.Any(pair=>session.Handoff.ReadyGuest(pair.Key) &&
                        session.ConnectedActor(pair.Value)?.character=="pony-follower"));
                }
                evidence.selectedSnapshot=null;
                void FinalReceipt(int peer,string hash,long seen)
                {
                    if(session.Handoff.Closing && seen>revision && peer!=NetworkServer.localConnection.connectionId)
                        evidence.selectedSnapshot=hash;
                }
                session.RecoveryAcknowledged+=FinalReceipt;
                try{yield return LeaveWorld();}
                finally{session.RecoveryAcknowledged-=FinalReceipt;}
                Require(evidence.selectedSnapshot!=null,"Преемник не подтвердил запись последней версии.");
                if(flightDefeat)yield return RetryFlight(true);
                else if(boardingMode=="transfer")yield return ReturnToDeck();
            }
            else yield return LeaveWorld();
            Finish(true,"Вход в кампанию, повторное подключение и подтверждение копии вторым участником.");
        }

        // Batch-only receive fault. Let Mirror process the first KCP packet normally,
        // then discard further inbound data until the runner kills the isolated host.
        // Leave disconnect notifications and the real session cleanup intact.
        private IEnumerator InterruptedFirstTransfer()
        {
            var session=runtime.Session;
            evidence.stage="first-transfer";
            bool persisted=false;
            int received=0,total=0;
            void Saved(RecoverySnapshot _) => persisted=true;
            void Discard(System.ArraySegment<byte> _,int channel) {}
            void Observe(NetworkDiagnostics.MessageInfo info)
            {
                if(info.message is not Remains.Networking.WorldPartMessage part)return;
                if(received==0)
                {
                    Require(part.offset==0 && part.owner!=null && part.actor!=null,"Нет заголовка первого входа.");
                    total=part.total;
                    evidence.selectedSnapshot=part.snapshot;
                    Transport.active.OnClientDataReceived=Discard;
                }
                Require(part.snapshot==evidence.selectedSnapshot && part.offset==received,"Неожиданная часть первого мира.");
                received+=part.data.Length;
            }
            session.RecoveryPersisted+=Saved;
            NetworkDiagnostics.InMessageEvent+=Observe;
            try
            {
                session.StartClient();
                yield return Until(()=>received>0);
                Require(received<total && session.LocalActor==null,"Первый снимок получен целиком.");
                ReportInterruption("partial-welcome",$"Гость получил {received} из {total} байт первого снимка.");
                yield return Until(()=>!NetworkClient.active && runtime.Hud.WorldDescriptionReady);
                Require(received<total && !persisted && session.LocalActor==null && session.World==null &&
                    session.CharacterId=="pony-guest","Неполный мир опубликован, сохранён или изменился профиль.");
            }
            finally
            {
                session.RecoveryPersisted-=Saved;
                NetworkDiagnostics.InMessageEvent-=Observe;
                Transport.active.OnClientDataReceived-=Discard;
            }
            Finish(true,"После обрыва при первом входе гость вернулся в меню без неполной копии.");
        }

        private IEnumerator CampaignGuest()
        {
            if(StartArenaProbe())yield return ProtectArenaVisitor(CampaignGuestSteps());
            else if(CanterPlatformProbe)yield return WithFortHealing(CampaignGuestSteps());
            else yield return CampaignGuestSteps();
        }

        private IEnumerator CampaignGuestSteps()
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            session.networkAddress="127.0.0.1";
            yield return Until(()=>hud.WorldDescriptionReady);
            if(GroupHandoff && session.CharacterId=="pony-follower"){yield return CampaignFollower();yield break;}
            if(Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory) &&
                File.Exists(runtime.Options.Report+".interrupt-first"))
            {
                yield return InterruptedFirstTransfer();
                yield break;
            }
            bool early=InterruptWelcome;
            string report=runtime.Options.Report;
            bool duringWrite=Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory)
                && File.Exists(report+".interrupt-write");
            string staged=null;
            // Do not touch Unity or the session from the save thread. Wait only in the isolated
            // batch guest, once, while the actual transaction is between its durable writes.
            void PauseWriter(RecoverySnapshot snapshot)
            {
                if(System.Threading.Interlocked.CompareExchange(ref staged,snapshot.Id,null)!=null)return;
                File.WriteAllText(report+".write-tmp",snapshot.Id);
                File.Move(report+".write-tmp",report+".write-ready");
                var watch=System.Diagnostics.Stopwatch.StartNew();
                while(!File.Exists(report+".host-gone"))
                {
                    if(watch.Elapsed.TotalSeconds>=30)throw new IOException("Стенд не подтвердил обрыв хоста во время записи.");
                    System.Threading.Thread.Sleep(25);
                }
            }
            for(int attempt=0;attempt<2;attempt++)
            {
                evidence.stage="join-"+attempt;
                if(attempt==1 && duringWrite)session.Saves.GuestProfileFlushedProbe=PauseWriter;
                session.StartClient();
                if(early && attempt==1)
                {
                    Require(NetworkClient.active,"Гость не начал повторное подключение.");
                    break;
                }
                yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
                var world=session.World;
                Require(world!=null && session.LocalActor!=null,
                    $"При входе гостя {attempt+1} потеряно состояние сеанса. Подключение активно: {NetworkClient.isConnected}. Проверьте журнал хоста.");
                Require(world.campaign!=null && world.campaign.conversations.Contains("rblDialM") &&
                    session.LocalActor.character=="pony-guest" && session.LocalActor.level==(attempt==0?"hub":RoadPairProbe?ZebraEncounter.Road:ObserverPairProbe?VillageLevel:"hub"),
                    $"Гость не получил ожидаемый уровень или свой профиль при входе {attempt+1}, получен {session.LocalActor.level}.");
                if(attempt==0)evidence.worldId=world.worldId;
                Require(world.worldId==evidence.worldId && world.actors.Count(a=>a.player && a.connected)==2,
                    "После входа нет обоих участников в том же мире.");
                evidence.stage="dialogue-"+attempt;
                yield return Until(()=>session.World.campaign.conversations.Contains("vendor_bar_task"));
                Require(session.World.campaign.completed.Count(q=>q=="storyContact")==1 &&
                    session.World.campaign.Done("storyMain",1),"Гость не получил продвижение задания.");
                if(PhoenixProbe)yield return UseWhistle(attempt);
                if(attempt==1 && GhoulPairProbe)yield return GuestPull();
                if(attempt==1 && HoundProbe)yield return GuestHunt();
                if(attempt==1 && FallsProbe)yield return GuestFalls();
                if(attempt==1 && MinePairProbe)yield return HeldMineTogether(false);
                if(attempt==1 && PatrolPairProbe)yield return WithPatrolSimulation(PatrolTogether(false));
                if(attempt==1 && TrapPairProbe)yield return GuestTrapPair();
                if(attempt==1 && LiftPairProbe)yield return GuestLiftPair();
                if(attempt==1 && BunkerPairProbe)yield return BunkerTogether(false);
                if(attempt==1 && WorkshopPairProbe)yield return WorkshopTogether(false);
                if(attempt==1 && LegionPairProbe)yield return LegionTogether(false);
                if(attempt==1 && FortPairProbe)yield return GuestFortPair();
                if(attempt==1 && GaragePairProbe)yield return GuestGaragePair();
                if(attempt==1 && RescueProbe)yield return RescueTogether(false);
                if(attempt==1 && UltraPairProbe)yield return UltraTogether(false);
                if(attempt==1 && arenaLevel!=null)yield return GuestArenaPair();
                if(attempt==1 && CellarPairProbe)yield return GuestCellarPair();
                if(attempt==1 && PiPairProbe)yield return PiTogether(false);
                if(attempt==1 && RegionPairProbe)yield return CrossRegions(false);
                if(RoadPairProbe)
                {
                    if(attempt==0)yield return EnterRoadLate();
                    else yield return VisitVillage(false);
                }
                if(ObserverPairProbe)yield return attempt==0?PrepareObserver(false):MeetObserverAgain(false);
                if(attempt==1 && CouncilPairProbe)yield return AttendCouncil(false);
                if(attempt==1 && DeparturePairProbe)
                {
                    yield return DepartTogether(false);
                    if(boardingMode!=null)yield return BoardTogether(false);
                    if(boardingMode=="finale")yield return FinishTogether(false);
                }
                if(attempt==0)
                {
                    if(early || duringWrite)
                    {
                        evidence.stage="prior-copy";
                        void Saved(RecoverySnapshot snapshot)
                        {
                            if(snapshot.WorldId!=evidence.worldId)return;
                            var progress=snapshot.CreateLiveWorld().campaign;
                            if(progress.Done("storyMain",1) && progress.conversations.Contains("vendor_bar_task"))
                                evidence.selectedSnapshot=snapshot.Id;
                        }
                        evidence.selectedSnapshot=null;
                        session.RecoveryPersisted+=Saved;
                        try{yield return Until(()=>!string.IsNullOrEmpty(evidence.selectedSnapshot));}
                        finally{session.RecoveryPersisted-=Saved;}
                    }
                    session.StopClient();
                    yield return Until(()=>!NetworkClient.active && session.LocalActor==null && hud.WorldDescriptionReady);
                    yield return new WaitForSecondsRealtime(1.5f);
                }
            }
            evidence.stage="wait-for-host-exit";
            deadline=Time.unscaledTime+90;
            if(AutoHandoff)
            {
                if(!CouncilPairProbe && !DeparturePairProbe && !ObserverPairProbe)yield return ConsentToHandoff();
                yield return Until(()=>NetworkServer.active && session.LocalActor!=null && !hud.RoomPresentationPending);
                evidence.selectedSnapshot=session.Lobby.Startup.Selected?.Id;
                Require(!string.IsNullOrEmpty(evidence.selectedSnapshot),"Продолжение без назначенной копии.");
                Debug.Log($"HostHandoff PASS: гость запустил выбранный мир без кнопки продолжения, снимок {evidence.selectedSnapshot}.");
            }
            else
            {
                yield return Until(()=>
                {
                    if(early)Require(session.LocalActor==null,"Гость уже получил повторный вход до обрыва.");
                    return !NetworkClient.active && session.LocalActor==null && hud.WorldDescriptionReady;
                });
                if(duringWrite)
                {
                    session.Saves.GuestProfileFlushedProbe=null;
                    string hash=System.Threading.Volatile.Read(ref staged);
                    Require(hash!=null && hash!=evidence.selectedSnapshot && File.Exists(report+".host-gone") &&
                        !File.Exists(LocalRecoveryPair.PendingPath(session.Saves)),
                        "Проверка не пересекла запись новой пары или её публикация не закончилась.");
                    evidence.selectedSnapshot=hash;
                }
                evidence.stage="resume-copy";
                yield return UiPointerProbe.Click(Rect(menu.Host));
                yield return Until(()=>session.LocalActor!=null && !hud.RoomPresentationPending);
            }
            if(GroupHandoff)
            {
                evidence.stage="group-restored";
                yield return Until(()=>ReturnedGroup(session.ServerWorld));
                yield return Until(()=>session.ServerWorld.actors.Count(a=>a.player && a.connected)==1);
            }
            var restored=session.ServerWorld;
            Require(NetworkServer.active && restored?.worldId==evidence.worldId && session.LocalActor.character=="pony-guest" &&
                restored.campaign.Done("storyMain",1) && restored.campaign.completed.Count(q=>q=="storyContact")==1 &&
                restored.campaign.conversations.Contains("vendor_bar_task") &&
                restored.actors.Count(a=>a.player && a.character=="pony-guest")==1 &&
                restored.actors.Count(a=>a.player && a.connected)==1,"Копия кампании потеряла прогресс или сохранила фантомного хозяина.");
            if(GhoulPairProbe)CheckPullTransfer(restored);
            if(HoundProbe)
            {
                Require(BrokenByHound(restored.FindDoor(houndDoorId)) && restored.Find(HuntLevel+":"+Runner)!=null,
                    "После передачи потеряна гончая или разрушенная дверь "+houndDoorId);
                var bounds=restored.FindDoor(houndDoorId).Bounds;
                float x=restored.Find(HuntLevel+":"+Runner).x;
                Require(houndCrossedRight?x>bounds.xMax:x<bounds.xMin,
                    $"Откат гончей к двери {houndDoorId}, X={x}, проём {bounds.xMin}–{bounds.xMax}.");
                Debug.Log($"HoundRestorePair PASS {houndDoorId}, один удар после смены хоста, X={x}, проём {bounds.xMin}–{bounds.xMax}");
            }
            if(FallsProbe)yield return VerifyRestoredFalls();
            if(MinePairProbe)VerifyMineTransfer(restored);
            if(PatrolPairProbe)yield return WithPatrolSimulation(PatrolAfterTransfer());
            if(TrapPairProbe)yield return VerifyRestoredTrapPair();
            if(LiftPairProbe)yield return VerifyRestoredLift();
            if(BunkerPairProbe)VerifyRestoredBunker();
            if(WorkshopPairProbe)yield return FinishWorkshop();
            if(LegionPairProbe)yield return FinishLegion();
            if(FortPairProbe)yield return ResumeFortPair();
            if(GaragePairProbe)VerifyGaragePair();
            if(RescueProbe)VerifyRestoredRescue();
            if(UltraPairProbe)VerifyRestoredUltra();
            if(arenaLevel!=null)yield return ResumeArenaPair();
            if(CellarPairProbe)yield return ResumeCellarPair();
            if(PiPairProbe)ResumePi();
            if(CanterPlatformProbe)yield return ResumeCanterPlatform();
            else if(RegionPairProbe)VerifyRegionTransfer();
            if(RoadPairProbe)yield return ResumeVillage();
            if(ObserverPairProbe)yield return FinishObserver();
            if(CouncilPairProbe)yield return FinishTransferredCouncil();
            if(flightDefeat)
            {
                VerifyFlightDefeat(session.Lobby.Startup.Selected.CreateLiveWorld());
                VerifyFlightDefeat(session.ServerWorld);
                Debug.Log("FlightSuccessor PASS "+session.ServerWorld.worldId);
                yield return RetryFlight(false);
            }
            else if(boardingMode=="finale")
            {
                VerifyEnding(session.Lobby.Startup.Selected.CreateLiveWorld());
                VerifyEnding(session.ServerWorld);
                Debug.Log("EndingSuccessor PASS "+session.ServerWorld.worldId);
            }
            else
            {
                if(PostPairProbe)yield return SimulatePost(ResumePost());
                else if(DeparturePairProbe)VerifyResumedDeparture();
                if(boardingMode!=null)yield return VerifyTransferredDeck();
            }
            if(PhoenixProbe)yield return VerifyRestoredPhoenix();
            evidence.savedVerified=true;
            yield return LeaveWorld();
            Finish(true,AutoHandoff?"После штатного выхода хоста гость стал хозяином с подтверждённым снимком.":duringWrite?"После потери хоста между записями профиля и мира гость продолжил из меню.":
                early?"Обрыв до ответа на повторный вход. Гость продолжил из предыдущей копии через меню.":
                "Гость повторно подключился и после выхода хоста продолжил кампанию из своей копии через меню.");
        }
    }
}
