using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Networking;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Runtime
{
    public struct GridDoorProbePlayer {public string id,owner,door;public int generation,lifecycle;public Vector2 position;}
    public struct GridDoorProbeFixture : NetworkMessage {public string world,door;public string[] doors;public bool batch;public GridDoorProbePlayer[] players;public Vector2 origin;public bool diagnosticJump;public int coldFields,affectedSources,compositionSources;}
    public struct GridDoorProbeBarrier : NetworkMessage {public string world,door,driver;public int phase;public bool open;}
    public struct GridDoorProbeRequest : NetworkMessage {public int phase;}
    public struct GridDoorProbeWitness : NetworkMessage
    {
        public string world,door,actor,owner;public int phase,kind,generation,lifecycle;
        public long expectedDoorRevision;
        public int stateFrame,collisionFrame,lightFrame,artworkFrame,soundFrame,detailColdFields;
        public double receivedAt,requestAt,lightAt;public bool requested,warmPending;
    }
    public struct GridDoorProbeFinish : NetworkMessage {public bool success;public string detail;}
    public struct GridDoorProbeExit : NetworkMessage { }

    // Explicit isolated full-grid fixture. Ordinary worlds never call Prepare.
    [DefaultExecutionOrder(10000)]
    public sealed class GridDoorLatencyProbe : MonoBehaviour
    {
        [Serializable] public struct DetailCacheSample
        {
            public bool valid;public int builds,draws,epoch,transientBuilds;
            public long hits,misses,evictions,invalidations,bytes,revision;
        }
        private static DetailCacheSample DetailCache(PolarDirectLight light)=>light==null?default:new DetailCacheSample
        {valid=true,builds=light.DetailMapBuilds,draws=light.DetailDraws,epoch=light.DetailEpoch,transientBuilds=light.TransientBuilds,
            hits=light.DetailMapHits,misses=light.DetailMapMisses,evictions=light.DetailMapEvictions,
            invalidations=light.DetailMapInvalidations,bytes=light.DetailMapBytes,revision=light.DetailRevision};
        [Serializable] public sealed class Sample
        {
            public bool open,synchronized,initiator,requested;
            public bool cleanupAtBarrier,cleanupAtMarker,cleanupAtState,cleanupDuringPhase;
            public double barrierToMarkerMs=-1,markerToStateMs=-1,requestCallMs=-1;
            // Same-process monotonic counters: separate cold work before marker from publication.
            public DetailCacheSample detailAtBarrier,detailAtMarker,detailAtPublication;
            public string driver,door;public int phase,stateDispatch=-1;
            public int inputFrame=-1,stateFrame=-1,collisionFrame=-1,lightFrame=-1,artworkFrame=-1,soundFrame=-1;
            public double inputAt=-1,receivedAt=-1,lightAt=-1,lightMs=-1,artworkMs=-1,receiptToLightMs=-1,receiptToArtworkMs=-1,barrierAt,requestMarkerAt=-1,markerToLightMs=-1;
            public long expectedDoorRevision;
            public double fastCpuMs;
            public string fastResult;
            public long geometry;
            public int buildsBefore,buildsAtPublication,cachedBefore,warmQueued;
            public bool warmPending;
            public int detailColdAtBarrier,detailColdAtMarker;
            public bool coarsePendingAtLight,fillPendingAtLight;
            public long detailRevisionAtLight;
            public double publicationFrameMs,nextFrameMs=-1;
        }
        [Serializable] public sealed class Report
        {
            public bool success,publicationSynchronized,explicitGridFixture=true,batchMode;
            public bool waitsForEntryCleanup;public double entryCleanupWaitMs;
            public bool exitMarkerReceived;public int exitWitnesses;
            public bool presentationOnly;public string earlyCriterion="detail-affected-at-marker";
            public string[] doors;public int sharedStateDispatches,overlappingPendingObservations;
            public string batchLimitation="Параллельные штатные запросы включают локальное предсказание; единый канонический тик или пакет SyncDoors не гарантируется. Группировка событий измеряется отдельно.";
            public string receiptClock="ChangedDispatchStarted after live state application, before presentation; not raw packet arrival",detail,door,backend,stage,world,actor,role,transport="loopback KCP; не физический LAN";
            public int peers,generation,lifecycle,selectedColdFields,selectedAffectedSources,selectedCompositionSources;public bool earlyRequest,diagnosticFixtureJump;public Vector2 fixtureOrigin;
            public Vector2 actorPosition;
            public bool pendingPublication,pendingPresentation,lightWork;
            public int containers,sources;
            public List<Sample> samples;
        }
        private PrototypeRuntime runtime;
        private DoorState door;
        private Sample current;
        private readonly List<Sample> active=new();
        private readonly List<Sample> samples=new();
        private GridDoorProbeFixture fixture;
        private GridDoorProbePlayer baseline;
        private readonly HashSet<string> ready=new(),armed=new(),witnesses=new(),acknowledged=new(),exitAcknowledged=new();
        private bool fixtureReceived,reported;
        private bool exitMarkerReceived;
        private int serverPhase;
        private string serverDriver;
        private bool Host=>runtime.Options.Role=="host";
        private bool Early=>runtime.Options.Smoke.Contains("-early");
        private bool Batch=>runtime.Options.Smoke.EndsWith("-batch",StringComparison.Ordinal);
        private int dispatch,sharedDispatches,overlapObservations;
        private int SampleCount=>Batch?8:4;
        private int PhaseWitnesses=>Batch?Peers*2:Peers;
        private ActorState Actor=>runtime.Session.LocalActor;
        private int Peers=>runtime.Options.ProbePeers;
        private int armedCold;
        private float deadline;
        private bool done;
        private string stage="startup";
        private double entryCleanupWaitMs;
        public static void Prepare(PrototypeRuntime runtime)
            =>FactoryProbeWorld.Prepare(runtime);
        public void Initialize(PrototypeRuntime value)
        {
            runtime=value;deadline=Time.unscaledTime+240;value.CommandSource=()=>default;
            Require((Peers==1 || Peers==2) && !string.IsNullOrEmpty(value.Options.SaveDirectory),"Трасса требует 1/2 игроков и отдельные профили.");
            Require(!Batch || Peers==2 && !Early,"Concurrent doors требует двух игроков без early.");
            value.Session.ClientReady+=ClientHandlers;value.Session.ServerReady+=ServerHandlers;
            value.Session.ChangedDispatchStarted+=ObserveState;value.DoorVisuals.SoundPlayed+=OnDoorSound;
            value.Session.Doors.Finished+=reply=>{if(current?.initiator==true && !reply.accepted)Fail("Штатная дверь отклонена: "+reply.reason);};
            StartCoroutine(Guarded());
        }
        private void ClientHandlers()
        {
            NetworkClient.RegisterHandler<GridDoorProbeFixture>(m=>Guard(()=>
            {
                Require(!fixtureReceived && m.world==runtime.Session.World.worldId && m.players?.Length==Peers,"Чужая/повторная fixture.");
                Require(m.batch==Batch && (!Batch || m.doors?.Length==2 && m.doors.Distinct().Count()==2 && m.players.Select(p=>p.door).OrderBy(id=>id).SequenceEqual(m.doors.OrderBy(id=>id))),"Неверные привязки concurrent fixture.");
                fixture=m;fixtureReceived=true;baseline=m.players.Single(p=>p.id==Actor.id);
            }));
            NetworkClient.RegisterHandler<GridDoorProbeBarrier>(m=>Guard(()=>
            {
                stage="phase-"+m.phase;
                Require(fixtureReceived && active.Count==0 && m.phase==samples.Count/(Batch?2:1)+1 && m.world==fixture.world && m.door==fixture.door,"Пропущен фазовый барьер.");
                ValidateLocal();door=runtime.Session.World.doors.Single(d=>d.id==fixture.door);
                foreach(string id in Batch?fixture.doors:new[]{fixture.door})
                {
                    var state=runtime.Session.World.doors.Single(d=>d.id==id);Require(state.open!=m.open,"Барьер не меняет состояние двери.");
                    string driver=Batch?fixture.players.Single(p=>p.door==id).id:m.driver;
                    var sample=new Sample {door=id,phase=m.phase,open=m.open,driver=driver,initiator=driver==Actor.id,barrierAt=Time.realtimeSinceStartupAsDouble,expectedDoorRevision=state.revision+1};
                    sample.cleanupAtBarrier=runtime.ReleasingUnusedAssets;
                    sample.detailColdAtBarrier=ColdDetailFields(id);
                    active.Add(sample);samples.Add(sample);
                    if(runtime.ActiveFactoryLighting.Light.Direct is PolarDirectLight polar)
                    {sample.buildsBefore=polar.Builds;sample.cachedBefore=polar.CachedFields;sample.warmQueued=polar.WarmQueued;sample.warmPending=polar.HasWarmWork;sample.detailAtBarrier=DetailCache(polar);}
                }
                current=active.Single(s=>!Batch || s.initiator);
                SendWitness(1);
            }));
            NetworkClient.RegisterHandler<GridDoorProbeRequest>(m=>Guard(()=>
            {
                Require(current!=null && current.phase==m.phase,"Запрос вне барьера.");
                foreach(var sample in active)
                {
                    sample.requestMarkerAt=Time.realtimeSinceStartupAsDouble;
                    sample.barrierToMarkerMs=(sample.requestMarkerAt-sample.barrierAt)*1000;
                    sample.cleanupAtMarker=runtime.ReleasingUnusedAssets;
                    sample.detailColdAtMarker=ColdDetailFields(sample.door);
                    sample.detailAtMarker=DetailCache(runtime.ActiveFactoryLighting.Light.Direct as PolarDirectLight);
                }
                Require(Early || !runtime.ReleasingUnusedAssets,"Обычный дверной замер пересёк незавершённую очистку ресурсов входа.");
                if(runtime.ActiveFactoryLighting.Light.Direct is PolarDirectLight polar){current.warmPending=polar.HasWarmWork;current.warmQueued=polar.WarmQueued;}
                if(!current.initiator)return;
                Require(!Early || current.phase!=1 || current.detailColdAtMarker>0,"Ранний запрос не воспроизведён: карты затронутых источников уже подготовлены.");
                current.inputFrame=Time.frameCount;current.inputAt=Time.realtimeSinceStartupAsDouble;current.requested=true;
                Require(runtime.Session.Doors.Request(current.door,current.open),"Штатный Doors.Request отклонён до отправки.");
                current.requestCallMs=(Time.realtimeSinceStartupAsDouble-current.inputAt)*1000;
            }));
            NetworkClient.RegisterHandler<GridDoorProbeFinish>(m=>Guard(()=>
            {
                Require(m.success && samples.Count==SampleCount && samples.All(s=>s.synchronized),"Нет согласованных переходов: "+m.detail);
                WriteReport(true,m.detail);SendWitness(3);
            }));
            NetworkClient.RegisterHandler<GridDoorProbeExit>(_=>Guard(()=>
            {
                Require(!exitMarkerReceived,"Повторный маркер завершения проверки.");
                exitMarkerReceived=true;SendWitness(4);StartCoroutine(ExitAfterFlush());
            }));
        }
        private void ServerHandlers()
        {
            NetworkServer.RegisterHandler<GridDoorProbeWitness>((connection,m)=>Guard(()=>
            {
                var actor=runtime.Session.ConnectedActor(connection);
                Require(fixture.players!=null && actor!=null && actor.connected && actor.player && actor.id==m.actor && actor.owner==m.owner && actor.generation==m.generation && actor.lifecycleSequence==m.lifecycle &&
                    actor.level=="factory:0" && m.world==fixture.world && (Batch?fixture.doors.Contains(m.door):m.door==fixture.door) &&
                    fixture.players.Any(p=>p.id==actor.id && p.owner==actor.owner && p.generation==actor.generation && p.lifecycle==actor.lifecycleSequence),"Witness чужого connection/world/actor epoch.");
                Require(m.phase==serverPhase,"Witness другой фазы.");
                switch(m.kind)
                {
                    case 0:Require(serverPhase==0 && ready.Add(m.actor),"Повтор ready/неверная фаза.");break;
                    case 1:Require(serverPhase>0 && armed.Add(m.actor),"Повтор armed/неверная фаза.");if(m.detailColdFields>0)armedCold++;break;
                    case 2:
                        Require(armed.Count==Peers && m.stateFrame>=0 && m.lightFrame==m.collisionFrame && m.lightFrame==m.artworkFrame && m.lightFrame==m.soundFrame &&
                            m.lightFrame>=m.stateFrame && m.receivedAt>=0 && m.lightAt>=m.receivedAt && !double.IsInfinity(m.lightAt) &&
                            m.requested==(Batch?fixture.players.Single(p=>p.id==m.actor).door==m.door:m.actor==serverDriver) && (!m.requested || (m.requestAt>=0 && m.lightAt>=m.requestAt)),"Неполный/несогласованный actual witness.");
                        var confirmed=runtime.Session.ServerWorld.doors.Single(d=>d.id==m.door);
                        Require(confirmed.open==((serverPhase%2)==1) && confirmed.revision==m.expectedDoorRevision,"Canonical дверь не подтвердила версию запроса.");
                        Require(witnesses.Add(m.actor+":"+m.door),"Повтор publication witness.");break;
                    case 3:Require(serverPhase==4 && witnesses.Count==PhaseWitnesses && acknowledged.Add(m.actor),"Повтор/ранний finish ACK.");break;
                    case 4:Require(serverPhase==4 && acknowledged.Count==Peers && exitAcknowledged.Add(m.actor),"Повтор/ранний exit ACK.");break;
                    default:throw new InvalidOperationException("Неизвестный witness kind="+m.kind);
                }
            }));
        }
        private IEnumerator Guarded()
        {
            var routine=Run();
            while(!done)
            {
                object next=null;bool more=false;Exception failure=null;
                try {if(Time.unscaledTime>deadline)throw new InvalidOperationException("Таймаут трассы сеточной двери.");more=routine.MoveNext();if(more)next=routine.Current;}
                catch(Exception error){failure=error;}
                if(failure!=null){Finish(false,failure.Message);yield break;}
                if(!more)yield break;
                yield return next;
            }
        }
        private IEnumerator Run()
        {
            while(Actor==null || !runtime.LevelPresentationReady)yield return null;
            stage="travel";runtime.Session.Travel.RequestFactory();
            while(Actor?.level!="factory:0" || !runtime.LevelPresentationReady || runtime.IsLevelPreparing)yield return null;
            Require(runtime.ActiveFactoryLighting?.Light!=null && runtime.Session.World.seed==104 && runtime.Session.World.containers.Count>1000,"Нет полного сеточного factory seed104.");
            if(Host)
            {
                stage="await-peers";
                while(runtime.Session.ServerWorld.actors.Count(a=>a.player && a.connected && a.level=="factory:0")!=Peers)yield return null;
                InstallFixture();NetworkServer.SendToAll(fixture);
            }
            while(!fixtureReceived)yield return null;
            stage="fixture-replica";
            while(Actor.generation!=baseline.generation || Vector2.Distance(Actor.Position,baseline.position)>.02f || !runtime.LevelPresentationReady || runtime.IsLevelPreparing)yield return null;
            ValidateLocal();
            if(!Early)
            {
                stage="settle";float until=Time.unscaledTime+1;
                while(Time.unscaledTime<until || runtime.IsLevelPreparing || runtime.ReleasingUnusedAssets)
                {
                    bool cleaning=runtime.ReleasingUnusedAssets;double before=Time.realtimeSinceStartupAsDouble;
                    yield return null;
                    if(cleaning)entryCleanupWaitMs+=(Time.realtimeSinceStartupAsDouble-before)*1000;
                }
            }
            else
            {
                // A diagnostic jump into an unprepared area. Do not force camera focus, clear
                // caches or manufacture obsolete coarse-prefetch work just to satisfy the test.
                stage="cold-detailed-sources";
                Require(ColdDetailFields(fixture.door)>0,"Ранний участок уже подготовлен: нет холодных карт затронутых источников.");
            }
            SendWitness(0);
            if(!Host){while(!done)yield return null;yield break;}
            while(ready.Count!=Peers)yield return null;
            // Both players open AND close the same door with their own ordinary request.
            for(int phase=1;phase<=4;phase++)
            {
                serverPhase=phase;serverDriver=fixture.players[(phase-1)/2%Peers].id;
                stage="phase-"+phase;armed.Clear();witnesses.Clear();armedCold=0;
                NetworkServer.SendToAll(new GridDoorProbeBarrier {world=fixture.world,door=fixture.door,driver=serverDriver,phase=phase,open=phase%2==1});
                while(armed.Count!=Peers)yield return null;
                Require(!Early || phase!=1 || armedCold>0,"Ранний режим не подтверждён: до первого запроса нет холодных подробных карт.");
                NetworkServer.SendToAll(new GridDoorProbeRequest {phase=phase});
                while(witnesses.Count!=PhaseWitnesses)yield return null;
                if(!Early){float until=Time.unscaledTime+.4f;while(Time.unscaledTime<until)yield return null;}
            }
            stage="finish-ack";
            NetworkServer.SendToAll(new GridDoorProbeFinish {success=true,detail=Batch?"Полный seed104: два игрока одновременно запрашивают разные двери; четыре фазы, оба подтвердили state/collision/light/art/sound каждой двери; это concurrent requests, не принудительный SyncDoors batch, loopback, не физический LAN.":"Полный seed104: четыре штатных Doors.Request; оба игрока подтвердили state/collision/light/art/sound; loopback, не физический LAN."});
            while(acknowledged.Count!=Peers)yield return null;
            stage="exit-ack";NetworkServer.SendToAll(new GridDoorProbeExit());while(!done)yield return null;
        }
        private void InstallFixture()
        {
            if(Batch){InstallBatchFixture();return;}
            var world=runtime.Session.ServerWorld;var actor=world.Find(Actor.id);var room=runtime.Geometry.Get(actor.level);var hull=Anatomy.Movement(actor);
            Vector2 position=default;Vector2 origin=actor.Position;stage="select-fixture";
            int bestCold=-1,bestAffected=0,bestComposition=0;
            var light=runtime.ActiveFactoryLighting.Light;
            var polar=light.Direct as PolarDirectLight;
            var affected=new List<int>();var contributors=new List<int>();
            foreach(var candidate in world.doors.Where(d=>d.level==actor.level && d.CanInteract && !d.open).OrderBy(d=>Early?-Vector2.Distance(d.Bounds.center,actor.Position):Vector2.Distance(d.Bounds.center,actor.Position)))
            {
                var p=new Vector2(candidate.Bounds.xMin-hull.width*.5f-.06f,candidate.Bounds.yMin);
                if(Early && runtime.ActiveFactoryLighting.WindowFor(p)==runtime.ActiveFactoryLighting.RoomWindow)continue;
                if(!ActorTerrainMotion.IsClear(room,hull,p) || !ActorTerrainMotion.Supported(room,hull,p))continue;
                if(!Early){door=candidate;position=p;break;}
                Require(polar!=null,"Ранний сценарий требует PolarDirectLight.");
                // One canonical composition closure A(door) -> union(enabled reach) -> C.
                // ReadyOrNone is a read-only cache query: selection must not warm/touch fields.
                light.Sources.Overlapping(light.Scene.Texels(candidate.Bounds),affected);
                bool any=false;RectInt union=default;int activeAffected=0;
                foreach(int index in affected)
                {
                    var source=light.Sources.All[index];if(!source.Enabled)continue;
                    activeAffected++;
                    if(!any){union=source.Texels;any=true;}
                    else
                    {
                        int x=Math.Min(union.xMin,source.Texels.xMin),y=Math.Min(union.yMin,source.Texels.yMin);
                        union=new RectInt(x,y,Math.Max(union.xMax,source.Texels.xMax)-x,Math.Max(union.yMax,source.Texels.yMax)-y);
                    }
                }
                if(!any)continue;
                light.Sources.Overlapping(union,contributors);int cold=0,activeComposition=0;
                foreach(int index in affected)
                    if(light.Sources.All[index].Enabled && !polar.DetailMapReady(index))cold++;
                foreach(int index in contributors)
                {
                    var source=light.Sources.All[index];if(!source.Enabled)continue;
                    activeComposition++;
                }
                if(cold<bestCold || cold==bestCold && activeComposition<=bestComposition)continue;
                bestCold=cold;bestAffected=activeAffected;bestComposition=activeComposition;
                door=candidate;position=p;
            }
            Require(door!=null,"Нет настоящей двери с безопасной левой опорой.");
            Require(!Early || bestCold>0,"Нет двери вне начального окна с холодными подробными картами затронутых источников.");
            var players=world.actors.Where(a=>a.player && a.connected && a.level=="factory:0").OrderBy(a=>a.id==Actor.id?0:1).ToArray();
            var records=new List<GridDoorProbePlayer>();
            foreach(var player in players)
            {
                var playerHull=Anatomy.Movement(player);
                Require(ActorTerrainMotion.IsClear(room,playerHull,position) && ActorTerrainMotion.Supported(room,playerHull,position),"Небезопасная позиция fixture: "+player.id);
                player.Position=position;player.vx=player.vy=0;player.health=100000;player.revision++;player.generation++;
                WorldChanges.Mark(world,player);
                records.Add(new GridDoorProbePlayer {id=player.id,owner=player.owner,generation=player.generation,lifecycle=player.lifecycleSequence,position=position});
            }
            runtime.Session.CommitWorld();fixture=new GridDoorProbeFixture {world=world.worldId,door=door.id,players=records.ToArray(),origin=origin,diagnosticJump=Early,coldFields=Math.Max(0,bestCold),affectedSources=bestAffected,compositionSources=bestComposition};
        }
        private void InstallBatchFixture()
        {
            var world=runtime.Session.ServerWorld;var players=world.actors.Where(a=>a.player && a.connected && a.level=="factory:0").OrderBy(a=>a.id==Actor.id?0:1).ToArray();
            Require(players.Length==2,"Concurrent fixture требует двух живых игроков.");
            var room=runtime.Geometry.Get("factory:0");var light=runtime.ActiveFactoryLighting.Light;
            var candidates=world.doors.Where(d=>d.level=="factory:0" && d.CanInteract && !d.open && !DoorOccupancy.IsOccupied(world,d)).OrderBy(d=>Vector2.Distance(d.Bounds.center,players[0].Position)).ToArray();
            DoorState first=null,second=null;Vector2 a=default,b=default;var leftSources=new List<int>();var rightSources=new List<int>();
            foreach(var one in candidates)
            {
                var h0=Anatomy.Movement(players[0]);var p0=new Vector2(one.Bounds.xMin-h0.width*.5f-.08f,one.Bounds.yMin);
                if(!ActorTerrainMotion.IsClear(room,h0,p0) || !ActorTerrainMotion.Supported(room,h0,p0))continue;
                light.Sources.Overlapping(light.Scene.Texels(one.Bounds),leftSources);
                foreach(var two in candidates)
                {
                    if(two.id==one.id || Vector2.Distance(one.Bounds.center,two.Bounds.center)>12)continue;
                    var h1=Anatomy.Movement(players[1]);var p1=new Vector2(two.Bounds.xMin-h1.width*.5f-.08f,two.Bounds.yMin);
                    if(!ActorTerrainMotion.IsClear(room,h1,p1) || !ActorTerrainMotion.Supported(room,h1,p1))continue;
                    if(two.Bounds.Overlaps(new Rect(p0.x-h0.width*.5f,p0.y,h0.width,h0.height)) || one.Bounds.Overlaps(new Rect(p1.x-h1.width*.5f,p1.y,h1.width,h1.height)))continue;
                    light.Sources.Overlapping(light.Scene.Texels(two.Bounds),rightSources);
                    if(!leftSources.Intersect(rightSources).Any(index=>light.Sources.All[index].Enabled))continue;
                    first=one;second=two;a=p0;b=p1;break;
                }
                if(first!=null)break;
            }
            Require(first!=null,"Нет двух близких дверей с общей лампой и безопасными позициями.");
            var selected=new[]{first,second};var positions=new[]{a,b};var records=new List<GridDoorProbePlayer>();
            for(int i=0;i<players.Length;i++)
            {
                var player=players[i];player.Position=positions[i];player.vx=player.vy=0;player.health=100000;player.revision++;player.generation++;
                Require(runtime.Session.Rules.DoorAccess.Rejection(player,selected[i])==null,"Fixture вне штатного радиуса двери.");
                WorldChanges.Mark(world,player);records.Add(new GridDoorProbePlayer {id=player.id,owner=player.owner,door=selected[i].id,generation=player.generation,lifecycle=player.lifecycleSequence,position=player.Position});
            }
            door=first;runtime.Session.CommitWorld();fixture=new GridDoorProbeFixture {world=world.worldId,door=first.id,doors=selected.Select(d=>d.id).ToArray(),batch=true,players=records.ToArray(),origin=a};
        }
        private void ValidateLocal()
        {
            Require(Actor!=null && Actor.id==baseline.id && Actor.owner==baseline.owner && Actor.generation==baseline.generation && Actor.lifecycleSequence==baseline.lifecycle &&
                Actor.level=="factory:0" && runtime.Session.World.worldId==fixture.world,"Локальная эпоха fixture изменилась.");
        }
        private int ColdDetailFields(string doorId)
        {
            var light=runtime.ActiveFactoryLighting?.Light;
            if(light?.Direct is not PolarDirectLight polar)return 0;
            var state=runtime.Session.World.doors.Single(d=>d.id==doorId);
            var affected=new List<int>();light.Sources.Overlapping(light.Scene.Texels(state.Bounds),affected);
            int count=0;foreach(int index in affected)
                if(light.Sources.All[index].Enabled && !polar.DetailMapReady(index))count++;
            return count;
        }
        private void SendWitness(int kind,Sample sample=null)
        {
            sample??=current;
            ValidateLocal();NetworkClient.Send(new GridDoorProbeWitness {world=fixture.world,door=sample?.door??fixture.door,actor=Actor.id,owner=Actor.owner,generation=Actor.generation,lifecycle=Actor.lifecycleSequence,
                phase=sample?.phase??(kind==0?0:samples.Count/(Batch?2:1)),kind=kind,stateFrame=sample?.stateFrame??-1,collisionFrame=sample?.collisionFrame??-1,
                lightFrame=sample?.lightFrame??-1,artworkFrame=sample?.artworkFrame??-1,soundFrame=sample?.soundFrame??-1,
                receivedAt=sample?.receivedAt??-1,requestAt=sample?.inputAt??-1,lightAt=sample?.lightAt??-1,requested=sample?.requested??false,warmPending=sample?.warmPending??false,expectedDoorRevision=sample?.expectedDoorRevision??-1,
                detailColdFields=sample?.detailColdAtBarrier??0});
        }
        private void ObserveState()
        {
            if(done || active.Count==0)return;
            int group=++dispatch,changed=0;bool pendingOnEntry=Batch && runtime.ActiveFactoryLighting.Light.HasPendingPresentation;
            foreach(var sample in active)
            {
                if(sample.stateFrame>=0)continue;
                var actual=runtime.Session.World?.doors.Find(d=>d.id==sample.door);
                if(actual==null || actual.open!=sample.open || actual.revision!=sample.expectedDoorRevision)continue;
                sample.stateFrame=Time.frameCount;sample.receivedAt=Time.realtimeSinceStartupAsDouble;sample.stateDispatch=group;changed++;
                sample.cleanupAtState=runtime.ReleasingUnusedAssets;
                sample.markerToStateMs=(sample.receivedAt-sample.requestMarkerAt)*1000;
            }
            if(changed>0 && pendingOnEntry)overlapObservations++;
            if(changed==2)sharedDispatches++;
        }
        private void LateUpdate()
        {
            foreach(var sample in samples)
                if(sample.lightFrame>=0 && Time.frameCount==sample.lightFrame+1)sample.nextFrameMs=Time.unscaledDeltaTime*1000;
            if(runtime!=null && runtime.ReleasingUnusedAssets)foreach(var sample in active)sample.cleanupDuringPhase=true;
            if(done || active.Count==0)return;
            Guard(()=>
            {
                foreach(var sample in active.ToArray())
                {
                    if(sample.stateFrame<0)continue;
                    ValidateLocal();var actual=runtime.Session.World.doors.Single(d=>d.id==sample.door);var light=runtime.ActiveFactoryLighting.Light;
                    sample.geometry=runtime.Geometry.OcclusionRevision(actual.level);
                    if(light.LastDoorId==sample.door){sample.fastCpuMs=light.LastDoorCpuMilliseconds;sample.fastResult=light.LastDoorResult;}
                    if(sample.collisionFrame<0 && runtime.Geometry.Get(actual.level).platforms.Any(s=>s.sourceDoorId==sample.door)==actual.Blocks)sample.collisionFrame=Time.frameCount;
                    var view=runtime.DoorVisuals.Find(sample.door);
                    if(sample.artworkFrame<0 && view!=null && view.Artwork.enabled && view.Artwork.sprite==(sample.open?view.Definition.Opened:view.Definition.Closed))
                    {sample.artworkFrame=Time.frameCount;sample.receiptToArtworkMs=(Time.realtimeSinceStartupAsDouble-sample.receivedAt)*1000;if(sample.initiator)sample.artworkMs=(Time.realtimeSinceStartupAsDouble-sample.inputAt)*1000;}
                    if(sample.lightFrame<0 && runtime.ActiveFactoryLighting.PresentedDoorRevision>=sample.geometry)
                    {
                        sample.lightFrame=Time.frameCount;sample.lightAt=Time.realtimeSinceStartupAsDouble;
                        sample.receiptToLightMs=(sample.lightAt-sample.receivedAt)*1000;sample.markerToLightMs=(sample.lightAt-sample.requestMarkerAt)*1000;
                        if(sample.initiator)sample.lightMs=(sample.lightAt-sample.inputAt)*1000;
                        sample.buildsAtPublication=light.Direct.Builds;sample.coarsePendingAtLight=light.Direct.HasPendingPublication;
                        sample.fillPendingAtLight=light.Fill.HasWork;sample.detailRevisionAtLight=(light.Direct as PolarDirectLight)?.DetailRevision??-1;
                        sample.detailAtPublication=DetailCache(light.Direct as PolarDirectLight);
                        sample.publicationFrameMs=Time.unscaledDeltaTime*1000;
                    }
                    if(sample.lightFrame<0 || sample.artworkFrame<0 || sample.collisionFrame<0 || sample.soundFrame<0)continue;
                    sample.synchronized=sample.lightFrame==sample.artworkFrame && sample.lightFrame==sample.collisionFrame && sample.lightFrame==sample.soundFrame;
                    Require(sample.synchronized,"Публикация света/коллизии/картинки/звука разошлась, phase="+sample.phase+", door="+sample.door);
                    SendWitness(2,sample);active.Remove(sample);
                }
                if(active.Count==0)current=null;
            });
        }
        private void OnDoorSound(string id,long revision)
        {
            if(done)return;
            var actual=runtime.Session.World.doors.Find(d=>d.id==id);
            foreach(var sample in active)
                if(id==sample.door && revision==sample.expectedDoorRevision && actual!=null && actual.revision==revision && actual.open==sample.open)sample.soundFrame=Time.frameCount;
        }
        private void OnDestroy()
        {
            if(runtime==null)return;
            runtime.Session.ClientReady-=ClientHandlers;runtime.Session.ServerReady-=ServerHandlers;
            runtime.Session.ChangedDispatchStarted-=ObserveState;runtime.DoorVisuals.SoundPlayed-=OnDoorSound;
        }
        private IEnumerator ExitAfterFlush()
        {
            // A fixed delay cannot prove that a busy remote Player received the exit marker.
            if(Host)while(exitAcknowledged.Count!=Peers)yield return null;
            yield return new WaitForSecondsRealtime(Host?1f:.3f);
            stage="exit";WriteReport(true,"Переходы подтверждены; маркер завершения получен, штатный выход.",final:true);
            done=true;Application.Quit(0);
        }
        private void Guard(Action action){if(done)return;try{action();}catch(Exception error){Fail(error.Message);}}
        private static void Require(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
        private void Fail(string reason){if(done)return;WriteReport(false,reason);done=true;Debug.LogError("Трасса двери: "+reason);Application.Quit(1);}
        private void Finish(bool success,string detail){if(success)WriteReport(true,detail);else Fail(detail);}
        private void WriteReport(bool success,string detail,bool final=false)
        {
            if(reported && success && !final)return;reported=true;
            File.WriteAllText(runtime.Options.Report,StateJson.ToJson(new Report {success=success,detail=detail,door=fixture.door??door?.id,world=runtime.Session.World?.worldId,
                role=runtime.Options.Role,actor=Actor?.id,generation=Actor?.generation??-1,lifecycle=Actor?.lifecycleSequence??-1,peers=Peers,earlyRequest=Early,diagnosticFixtureJump=fixture.diagnosticJump,fixtureOrigin=fixture.origin,
                selectedColdFields=fixture.coldFields,selectedAffectedSources=fixture.affectedSources,selectedCompositionSources=fixture.compositionSources,
                backend=runtime.CurrentLevelLighting?.GetType().Name,containers=runtime.Session.World?.containers.Count??0,stage=stage,actorPosition=Actor?.Position??default,
                pendingPublication=runtime.ActiveFactoryLighting?.Light?.HasPendingPublication??false,lightWork=runtime.ActiveFactoryLighting?.Light?.HasWork??false,
                pendingPresentation=runtime.ActiveFactoryLighting?.Light?.HasPendingPresentation??false,
                sources=runtime.ActiveFactoryLighting?.Light?.Sources.Count??0,samples=samples,batchMode=Batch,doors=Batch?fixture.doors:new[]{fixture.door},sharedStateDispatches=sharedDispatches,overlappingPendingObservations=overlapObservations,
                waitsForEntryCleanup=!Early,entryCleanupWaitMs=entryCleanupWaitMs,
                exitMarkerReceived=exitMarkerReceived,exitWitnesses=Host?exitAcknowledged.Count:(exitMarkerReceived?1:0),
                presentationOnly=runtime.ActiveFactoryLighting?.Light?.PresentationOnly??false,
                publicationSynchronized=success && samples.Count==SampleCount && samples.All(s=>s.synchronized)},true));
        }
    }
}
