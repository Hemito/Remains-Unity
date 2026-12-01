using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public struct LedgeProbeFixture : NetworkMessage
    {
        public int phase,direction,generation,lifecycle;
        public string driver,owner;
        public float x,y,top,blockedX,targetX;
    }
    public struct LedgeProbeReady : NetworkMessage {public int phase;}
    public struct LedgeProbeStage : NetworkMessage {public int phase,stage;}
    public struct LedgeProbeProof : NetworkMessage
    {public int phase,kind,generation,lifecycle;public string owner,pose;public uint sequence;public float x,y;public bool crouched;}
    public struct LedgeProbeFinish : NetworkMessage {}
    public struct LedgeProbeExitReady : NetworkMessage {}
    public struct LedgeProbeExit : NetworkMessage {}
    public struct LedgeProbeExitReceived : NetworkMessage {}

    // Explicit diagnostic placement in existing authored geometry, then ordinary PlayerCommand
    // and the production pose transport. No actor's successful final position is fabricated.
    [DefaultExecutionOrder(10000)]
    public sealed class NetworkLedgeClimbProbe : MonoBehaviour
    {
        [Serializable] public sealed class Sample
        {public int phase,direction,generation,lifecycle;public string driver,owner,pose;public uint sequence;public float startX,startY,top,x,y;public bool noWBlocked,crouched,clear,supported;}
        [Serializable] public sealed class Report
        {
            public bool success,exitMarkerReceived;
            public int exitReceipts;
            public string detail,scope="Native KCP loopback; complete seed104 authored factory geometry, NPC AI paused only for this test; explicit initial diagnostic staging from hub into factory and per-phase initial placement; ordinary PlayerCommand and PoseMessage for each climb. No ordinary travel, FPS/GPU timing or AIR comparison is claimed. Crouch-final ceiling is not covered by this native scenario.";
            public List<Sample> samples;
        }
        private PrototypeRuntime runtime;
        private LedgeProbeFixture fixture;
        private bool hasFixture,finished,finishing,exitSeen,readySent,baselineSent,climbSent,preparing,factoryStaged;
        private int stage;
        private float deadline,stageAt,stableAt=-1;
        private readonly HashSet<int> ready=new(),exitReady=new(),exitReceipts=new();
        private readonly Dictionary<int,LedgeProbeProof> baseline=new(),climbed=new();
        private readonly List<Sample> samples=new();
        private bool Host=>runtime.Options.Role=="host";
        private ActorState Driver=>hasFixture?runtime.Session.World?.Find(fixture.driver):null;

        public void Initialize(PrototypeRuntime value)
        {
            runtime=value;deadline=Time.unscaledTime+250;
            if(value.Options.ProbePeers!=2 || string.IsNullOrEmpty(value.Options.SaveDirectory) || string.IsNullOrEmpty(value.Options.Report))
                throw new InvalidOperationException("Взбирание: нужны два участника, отдельный профиль и отчёт.");
            value.CommandSource=Command;
            value.Session.ServerReady+=()=>
            {
                NetworkServer.RegisterHandler<LedgeProbeReady>((connection,message)=>
                {if(message.phase==fixture.phase && runtime.Session.ConnectedActor(connection)!=null)ready.Add(connection.connectionId);});
                NetworkServer.RegisterHandler<LedgeProbeProof>(AcceptProof);
                NetworkServer.RegisterHandler<LedgeProbeExitReady>((connection,_)=>
                {if(runtime.Session.ConnectedActor(connection)!=null)exitReady.Add(connection.connectionId);if(exitReady.Count==2)NetworkServer.SendToAll(new LedgeProbeExit());});
                NetworkServer.RegisterHandler<LedgeProbeExitReceived>((connection,_)=>
                {if(runtime.Session.ConnectedActor(connection)!=null)exitReceipts.Add(connection.connectionId);});
            };
            value.Session.ClientReady+=()=>
            {
                NetworkClient.RegisterHandler<LedgeProbeFixture>(message=>
                {fixture=message;hasFixture=true;stage=0;readySent=baselineSent=climbSent=false;stableAt=-1;});
                NetworkClient.RegisterHandler<LedgeProbeStage>(message=>
                {if(message.phase==fixture.phase){stage=message.stage;stageAt=Time.unscaledTime;stableAt=-1;}});
                NetworkClient.RegisterHandler<LedgeProbeFinish>(_=>
                {finishing=true;stage=3;NetworkClient.Send(new LedgeProbeExitReady());});
                NetworkClient.RegisterHandler<LedgeProbeExit>(_=>
                {exitSeen=true;NetworkClient.Send(new LedgeProbeExitReceived());if(!Host)Finish(true,"Четыре подъёма штатными командами, no-W контроль и репликация поз подтверждены.");});
            };
        }
        private PlayerCommand Command()
        {
            var actor=runtime.Session.LocalActor;
            if(finished || finishing || !hasFixture || actor?.id!=fixture.driver || actor.generation!=fixture.generation)return default;
            if(stage==1)return new PlayerCommand {movement=Vector2.right*fixture.direction};
            if(stage==2 && (Mathf.Abs(actor.y-fixture.top)>.02f || (actor.x-fixture.targetX)*fixture.direction<0))
                return new PlayerCommand {movement=new Vector2(fixture.direction,1)};
            return default;
        }
        private void Update()
        {
            if(finished)return;
            try {Step();}
            catch(Exception error){Finish(false,error.ToString());}
        }
        private void Step()
        {
            if(Time.unscaledTime>deadline)throw new InvalidOperationException($"Взбирание: таймаут phase={fixture.phase}, stage={stage}, driver={Driver?.Position}, ready={ready.Count}, factoryStaged={factoryStaged}, preparing={preparing}, localLevel={runtime.Session.LocalActor?.level}, factoryGeometry={runtime.Geometry.Find("factory:0")!=null}.");
            if(preparing)return;
            if(Host && !hasFixture)
            {
                if(runtime.Session.ServerWorld?.actors.Count(a=>a.player && a.connected)!=2 || runtime.Session.LocalActor==null || runtime.IsLevelPreparing)return;
                if(!factoryStaged){BeginPrepare(0);return;}
                if(runtime.Session.LocalActor.level!="factory:0" || runtime.Geometry.Find("factory:0")==null ||
                    runtime.Session.World.actors.Any(a=>a.player && a.connected && a.level!="factory:0"))return;
                var activeRoom=runtime.Geometry.Get("factory:0");
                // An authored entry can intentionally start above the floor. Let the
                // ordinary owners' gravity land both bodies before phase placement.
                if(runtime.Session.World.actors.Any(a=>a.player && a.connected &&
                    (!ActorTerrainMotion.Supported(activeRoom,Anatomy.Movement(a),a.Position) || Mathf.Abs(a.vy)>.001f)))return;
                BeginPrepare(1);return;
            }
            if(!hasFixture)return;
            var actor=Driver;if(actor==null)return;
            if(!readySent && !runtime.IsLevelPreparing && actor.level=="factory:0" && actor.generation==fixture.generation &&
                Vector2.Distance(actor.Position,new Vector2(fixture.x,fixture.y))<.02f)
            {readySent=true;NetworkClient.Send(new LedgeProbeReady {phase=fixture.phase});}
            if(Host && stage==0 && ready.Count==2)NetworkServer.SendToAll(new LedgeProbeStage {phase=fixture.phase,stage=1});
            if(stage==1 && !baselineSent && Time.unscaledTime-stageAt>.3f && Mathf.Abs(actor.x-fixture.blockedX)<.02f && Mathf.Abs(actor.y-fixture.y)<.02f && Mathf.Abs(actor.vx)<.001f)
            {baselineSent=true;NetworkClient.Send(Proof(actor,1));}
            if(Host && stage==1 && baseline.Count==2)NetworkServer.SendToAll(new LedgeProbeStage {phase=fixture.phase,stage=2});
            if(stage==2 && !climbSent)
            {
                bool at=actor.generation==fixture.generation && actor.owner==fixture.owner && actor.lifecycleSequence==fixture.lifecycle &&
                    Mathf.Abs(actor.y-fixture.top)<.02f && (actor.x-fixture.targetX)*fixture.direction>=0 &&
                    Mathf.Abs(actor.vx)<.001f && Mathf.Abs(actor.vy)<.001f && !actor.crouched && !actor.climbing;
                if(!at)stableAt=-1;
                else if(stableAt<0)stableAt=Time.unscaledTime;
                else if(Time.unscaledTime-stableAt>.3f)
                {
                    var room=runtime.Geometry.Get(actor.level);var hull=Anatomy.Movement(actor);
                    bool clear=ActorTerrainMotion.IsClear(room,hull,actor.Position),supported=ActorTerrainMotion.Supported(room,hull,actor.Position);
                    if(!clear || !supported)throw new InvalidOperationException("Взбирание оставило тело без свободного места или опоры.");
                    samples.Add(new Sample {phase=fixture.phase,direction=fixture.direction,driver=actor.id,owner=actor.owner,generation=actor.generation,
                        lifecycle=actor.lifecycleSequence,sequence=actor.motionSequence,pose=actor.pose,startX=fixture.x,startY=fixture.y,top=fixture.top,
                        x=actor.x,y=actor.y,noWBlocked=baselineSent,crouched=actor.crouched,clear=clear,supported=supported});
                    climbSent=true;NetworkClient.Send(Proof(actor,2));
                }
            }
            if(Host && stage==2 && climbed.Count==2)
            {
                stage=3;
                var authoritative=runtime.Session.ServerWorld.Find(fixture.driver);
                foreach(var proof in climbed.Values)
                    if(authoritative==null || authoritative.generation!=proof.generation || authoritative.owner!=proof.owner || authoritative.lifecycleSequence!=proof.lifecycle ||
                        authoritative.crouched!=proof.crouched || Vector2.Distance(authoritative.Position,new Vector2(proof.x,proof.y))>.03f)
                        throw new InvalidOperationException("Владелец, хост и второй участник не согласовали конечную позу.");
                if(fixture.phase==4){finishing=true;NetworkServer.SendToAll(new LedgeProbeFinish());}
                else BeginPrepare(fixture.phase+1);
            }
            if(Host && exitSeen && exitReceipts.Count==2)Finish(true,"Четыре подъёма штатными командами, no-W контроль и репликация поз подтверждены.");
        }
        private LedgeProbeProof Proof(ActorState actor,int kind)=>new() {phase=fixture.phase,kind=kind,generation=actor.generation,lifecycle=actor.lifecycleSequence,
            owner=actor.owner,sequence=actor.motionSequence,pose=actor.pose,x=actor.x,y=actor.y,crouched=actor.crouched};
        private void AcceptProof(NetworkConnectionToClient connection,LedgeProbeProof proof)
        {
            if(proof.phase!=fixture.phase || runtime.Session.ConnectedActor(connection)==null)return;
            if(proof.generation!=fixture.generation || proof.owner!=fixture.owner || proof.lifecycle!=fixture.lifecycle)
            {Finish(false,"Доказательство относится к другому владельцу или поколению.");return;}
            if(proof.kind==1)baseline[connection.connectionId]=proof;
            else if(proof.kind==2)climbed[connection.connectionId]=proof;
        }
        private void BeginPrepare(int phase)
        {
            preparing=true;stage=0;StartCoroutine(PreparePhase(phase));
        }
        private IEnumerator PreparePhase(int phase)
        {
            yield return null;
            try {if(phase==0)StageFactory();else Prepare(phase);}
            catch(Exception error){Finish(false,error.ToString());}
            finally {preparing=false;}
        }
        private void StageFactory()
        {
            var world=runtime.Session.ServerWorld;
            var players=world.actors.Where(a=>a.player && a.connected).ToArray();
            if(factoryStaged || players.Length!=2 || world.seed!=104 || !world.factories.Any(f=>f.level=="factory:0"))
                throw new InvalidOperationException("Начальное размещение требует двух игроков и подготовленного полного factory:0 seed104.");
            // The factory is not active yet: this source layout is used ONLY to validate
            // diagnostic entry placement. Climb candidates still use the later live geometry.
            var initial=new RoomDoorGeometry(RoomLayout.Load("factory:0",world));
            initial.Reconcile(world.doors,"factory:0");var room=initial.Room;
            var spawn=new Vector2(room.spawnX,room.spawnY);
            var positions=new Dictionary<string,Vector2>();
            foreach(var player in players)
            {
                var staged=player.Copy();staged.level="factory:0";staged.Position=spawn;staged.Velocity=Vector2.zero;
                staged.climbing=staged.crouched=staged.down=false;
                SavedActorPlacement.Repair(staged,room,"начальное диагностическое размещение взбирания");
                if(!ActorTerrainMotion.IsClear(room,Anatomy.Movement(staged),staged.Position))
                    throw new InvalidOperationException($"Небезопасная исходная точка фабрики после штатного placement: actor={player.id}, spawn={spawn}.");
                positions.Add(player.id,staged.Position);
            }
            foreach(var player in players)
            {
                string priorLevel=player.level;
                player.level="factory:0";player.Position=positions[player.id];player.Velocity=Vector2.zero;
                player.climbing=player.crouched=player.down=false;player.health=100;player.generation++;player.revision++;
                ActorPose.Select(player,"idle");WorldChanges.Mark(world,player);
                Debug.Log($"Начальное диагностическое размещение взбирания: actor={player.id}, from={priorLevel}, to=factory:0, authoredSpawn={spawn}, position={player.Position}, generation={player.generation}. Это не проверка штатного перехода.");
            }
            runtime.Session.CommitWorld();factoryStaged=true;
        }
        private void Prepare(int phase)
        {
            var world=runtime.Session.ServerWorld;
            var players=world.actors.Where(a=>a.player && a.connected).OrderBy(a=>a.id,StringComparer.Ordinal).ToArray();
            if(players.Length!=2)throw new InvalidOperationException("Fixture требует ровно двух игроков.");
            int direction=phase%2==1?1:-1;var driver=players[(phase-1)/2];
            if(world.seed!=104 || players.Any(player=>player.level!="factory:0"))
                throw new InvalidOperationException("Взбирание требует полного seed104 и игроков в активном factory:0.");
            // Exactly the geometry consumed by the ordinary controller, including current doors.
            var room=runtime.Geometry.Get("factory:0");var standing=Anatomy.Movement(driver.anatomy);var crouching=Anatomy.Crouching(driver.anatomy);
            Vector2 start=default;RoomSurface ledge=null;
            float band=MovementSettings.Load().ledgeClimbHeadBand;
            foreach(var candidate in room.platforms)
            {
                if(candidate.oneWay || candidate.slopeDirection!=0 || !string.IsNullOrEmpty(candidate.sourceDoorId) || candidate.width<2)continue;
                float edge=direction>0?candidate.x:candidate.x+candidate.width,top=candidate.y+candidate.height;
                float x=edge-direction*(standing.width*.5f+.05f);
                foreach(var floor in RoomSurfaces.Near(room,new Rect(x-standing.width*.5f,top-standing.height,standing.width,standing.height)))
                {
                    if(floor.oneWay || floor.slopeDirection!=0)continue;
                    var position=new Vector2(x,floor.y+floor.height);var delta=new Vector2(direction*.25f,-.01f);
                    if(!ActorTerrainMotion.IsClear(room,standing,position) || !ActorTerrainMotion.Supported(room,standing,position))continue;
                    var blocked=ActorTerrainMotion.Move(room,standing,position,delta,false);
                    if(!ActorLedgeClimbMotion.TryMove(room,standing,crouching,position,delta,blocked,band,out var result) ||
                        Mathf.Abs(result.y-top)>.001f || !ActorTerrainMotion.IsClear(room,standing,result))continue;
                    // Require a standing, supported stopping zone too, not merely a valid first sample.
                    var end=new Vector2(position.x+direction*.8f,top);
                    if(!ActorTerrainMotion.IsClear(room,standing,end) || !ActorTerrainMotion.Supported(room,standing,end))continue;
                    start=position;ledge=candidate;break;
                }
                if(ledge!=null)break;
            }
            if(ledge==null)throw new InvalidOperationException("В существующей геометрии нет проверенного плоского борта для направления "+direction);
            foreach(var player in players)
            {
                player.level="factory:0";player.Position=start;player.Velocity=Vector2.zero;player.climbing=player.crouched=player.down=false;
                player.health=100;player.generation++;player.revision++;ActorPose.Select(player,"idle");WorldChanges.Mark(world,player);
            }
            fixture=new LedgeProbeFixture {phase=phase,direction=direction,driver=driver.id,owner=driver.owner,generation=driver.generation,
                lifecycle=driver.lifecycleSequence,x=start.x,y=start.y,top=ledge.y+ledge.height,
                blockedX=(direction>0?ledge.x:ledge.x+ledge.width)-direction*standing.width*.5f,targetX=start.x+direction*.4f};
            hasFixture=true;stage=0;ready.Clear();baseline.Clear();climbed.Clear();
            runtime.Session.CommitWorld();NetworkServer.SendToAll(fixture);
            Debug.Log($"Взбирание fixture: phase={phase}, driver={driver.id}, direction={direction}, start={start}, top={fixture.top}. Только начальное размещение, без подмены результата.");
        }
        private void Finish(bool success,string detail)
        {
            if(finished)return;finished=true;
            if(success && (samples.Count!=4 || !exitSeen || Host && exitReceipts.Count!=2))
            {success=false;detail="Неполное доказательство конечных поз или штатного выхода.";}
            File.WriteAllText(runtime.Options.Report,JsonUtility.ToJson(new Report {success=success,detail=detail,samples=samples,exitMarkerReceived=exitSeen,exitReceipts=exitReceipts.Count},true));
            Debug.Log(detail);StartCoroutine(Exit(success));
        }
        private IEnumerator Exit(bool success){yield return new WaitForSecondsRealtime(1);Application.Quit(success?0:2);}
    }
}
