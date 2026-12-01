using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Runtime
{
    public struct FastBoxFixtureMessage : NetworkMessage
    {public string source,target,owner;public string[] removedNpcs;public int generation,targetGeneration;public float x,y,targetX,targetY,health,width,height;public int damageSequence;}
    public struct FastBoxReadyMessage : NetworkMessage {}
    public struct FastBoxLaunchMessage : NetworkMessage {public int generation;}
    public struct FastBoxProofMessage : NetworkMessage
    {public bool success,endpointMiss;public string detail,contact;public float health;public int receipts,damageSequence,acceptedSamples,acceptedContacts;}
    public struct FastBoxFinishedMessage : NetworkMessage {public bool success;public string detail;}

    // Explicit fixture only: position the existing players/crate, then set the crate's launch velocity once.
    // FreePropMotion, PropImpactController, host admission and the owner's DamageReceiver do all flight/hit work.
    [DefaultExecutionOrder(10000)]
    public sealed class NetworkFastBoxProbe : MonoBehaviour
    {
        private const float LaunchSpeed=90;
        private PrototypeRuntime runtime;
        private FastBoxFixtureMessage fixture;
        private bool hasFixture,started,finished;
        private int phase;
        private string stage="await-connected-players";
        private float deadline;
        private float nextConnectionCheck;
        private int bootstrapRetries;
        private bool restartingClient;
        private PropImpactContact contact;
        private readonly HashSet<int> ready=new();
        private readonly Dictionary<int,FastBoxProofMessage> proofs=new();
        private int sampleMessagesIn,sampleStepsIn,contactMessagesIn,sampleMessagesOut,sampleStepsOut;
        private long sampleBytesIn,sampleBytesOut;
        private bool Host=>runtime.Options.Role=="host";
        private ActorState Target=>hasFixture?runtime.Session.World?.Find(fixture.target):null;
        private bool RequireEndpointMiss=>runtime.Options.ProbeFrameRate<=30;

        public void Initialize(PrototypeRuntime value)
        {
            runtime=value;deadline=Time.unscaledTime+90;nextConnectionCheck=Time.unscaledTime+15;
            if(value.Options.ProbePeers!=2 || string.IsNullOrEmpty(value.Options.Report) || string.IsNullOrEmpty(value.Options.SaveDirectory))
                throw new InvalidOperationException("Проверка быстрого Box требует двух участников, отдельного сохранения и JSON-отчёта.");
            value.CommandSource=()=>default;
            NetworkDiagnostics.InMessageEvent+=ObserveIncoming;
            NetworkDiagnostics.OutMessageEvent+=ObserveOutgoing;
            value.Session.ClientReady+=()=>
            {
                NetworkClient.RegisterHandler<FastBoxFixtureMessage>(message=>{fixture=message;hasFixture=true;});
                NetworkClient.RegisterHandler<FastBoxLaunchMessage>(_=>started=true);
                NetworkClient.RegisterHandler<FastBoxFinishedMessage>(message=>Finish(message.success,message.detail));
            };
            value.Session.ServerReady+=()=>
            {
                NetworkServer.RegisterHandler<FastBoxReadyMessage>((connection,_)=>
                {if(value.Session.ConnectedActor(connection)!=null)ready.Add(connection.connectionId);});
                NetworkServer.RegisterHandler<FastBoxProofMessage>(AcceptProof);
            };
            StartCoroutine(Guarded());
        }
        private IEnumerator Guarded()
        {
            var routine=Run();
            while(!finished)
            {
                object next=null;bool more=false;Exception failure=null;
                try
                {
                    CheckBootstrap();
                    if(Time.unscaledTime>deadline) throw new InvalidOperationException($"Таймаут быстрого Box: phase={phase}, stage={stage}, fixture={hasFixture}, launched={started}, samples={sampleStepsIn}, contact={contact?.id}, hp={Target?.health}; {ConnectionState}; readiness={StateJson.ToJson(ReadReadiness())}.");
                    more=routine.MoveNext();if(more)next=routine.Current;
                }
                catch(Exception error) {failure=error;}
                if(failure!=null) {Fail(failure.Message);yield break;}
                if(!more)yield break;
                yield return next;
            }
        }
        private string ConnectionState=>$"role={runtime.Options.Role}, address={runtime.Session.networkAddress}:{runtime.Options.Port}, active={NetworkClient.active}, connecting={NetworkClient.isConnecting}, connected={NetworkClient.isConnected}, actor={runtime.Session.LocalActorId}, peers={runtime.Session.World?.actors.Count(actor=>actor.player && actor.connected)??0}, canonicalPeers={runtime.Session.ServerWorld?.actors.Count(actor=>actor.player && actor.connected)??0}, retries={bootstrapRetries}, admission={runtime.Session.Admission.LastError}";
        private void CheckBootstrap()
        {
            if(phase!=0 || Host || runtime.Session.LocalActor!=null)return;
            if(!string.IsNullOrEmpty(runtime.Session.Admission.LastError))
                throw new InvalidOperationException("Подключение fast-box отклонено штатным admission: "+runtime.Session.Admission.LastError);
            // Two cold processes can finish content startup in a different order. Retry only a transport
            // that has never connected; an established connection/entry preparation is never interrupted.
            if(restartingClient)
            {
                if(NetworkClient.active)return;
                restartingClient=false;runtime.Session.StartClient();
                Debug.Log("Fast Box: повтор штатного StartClient после остановки неподключённого транспорта; "+ConnectionState);
                return;
            }
            if(Time.unscaledTime<nextConnectionCheck)return;
            nextConnectionCheck=Time.unscaledTime+15;
            Debug.Log("Fast Box: ожидание подключения; "+ConnectionState);
            if(NetworkClient.isConnected || bootstrapRetries>=3)return;
            bootstrapRetries++;restartingClient=true;
            if(NetworkClient.active)runtime.Session.StopClient();
        }
        private IEnumerator Run()
        {
            while(runtime.Session.World?.actors.Count(actor=>actor.player && actor.connected)!=2 || runtime.Session.LocalActor==null ||
                Host && runtime.Session.ServerWorld?.actors.Count(actor=>actor.player && actor.connected)!=2)yield return null;
            phase=1;
            stage="prepare-host-fixture";
            if(Host)PrepareFixture();
            stage="await-fixture-manifest";
            while(!hasFixture)yield return null;
            stage="await-fixture-replica";
            while(!FixtureArrived())yield return null;
            NetworkClient.Send(new FastBoxReadyMessage());phase=2;
            stage="await-peer-readiness";
            if(Host)
            {
                while(ready.Count!=2)yield return null;
                var world=runtime.Session.ServerWorld;var source=WorldProps.Find(world,fixture.source);
                if(source==null || source.owner!=fixture.owner || source.held)throw new InvalidOperationException("Потеряна власть над подготовленным Box.");
                // One launch, not a fabricated source sample or contact. The next ordinary physics step is observed.
                source.vx=LaunchSpeed;source.vy=0;source.generation++;
                source.impactFriendlyPlayers=false;WorldChanges.Mark(world,source);
                runtime.Session.CommitWorld();
                NetworkServer.SendToAll(new FastBoxLaunchMessage {generation=source.generation});
            }
            stage="await-launch-publication";
            while(!started)yield return null;phase=3;
            stage="await-accepted-contact-and-receipt";
            while(contact==null || Target==null || !Target.resolvedAttacks.Contains(contact.id))yield return null;
            var observed=Target;float finalHealth=observed.health;int damageSequence=observed.damageSequence;
            int receipts=observed.resolvedAttacks.Count(id=>id==contact.id);
            bool miss=EndpointMiss(contact.source);
            if(contact.source.path==null || sampleStepsIn==0 || contactMessagesIn==0 || receipts!=1 || finalHealth>=fixture.health ||
                damageSequence!=fixture.damageSequence+1 || RequireEndpointMiss && !miss)
                throw new InvalidOperationException($"Недостаточно доказательств swept Box: path={contact.source.path!=null}, samples={sampleStepsIn}, contact={contactMessagesIn}, receipts={receipts}, HP={fixture.health}->{finalHealth}, sequence={fixture.damageSequence}->{damageSequence}, endpointMiss={miss}.");
            phase=4;float stableUntil=Time.unscaledTime+.8f;
            stage="verify-stable-health-and-receipt";
            while(Time.unscaledTime<stableUntil)
            {
                if(Target==null || Target.health!=finalHealth || Target.damageSequence!=damageSequence || Target.resolvedAttacks.Count(id=>id==contact.id)!=1)
                    throw new InvalidOperationException("Повтор доставки изменил HP или receipt быстрого Box.");
                yield return null;
            }
            NetworkClient.Send(new FastBoxProofMessage {success=true,contact=contact.id,health=finalHealth,receipts=receipts,
                damageSequence=damageSequence,endpointMiss=miss,acceptedSamples=sampleStepsIn,acceptedContacts=contactMessagesIn});
            phase=5;stage="await-peer-proof-consensus";while(!finished)yield return null;
        }
        private void PrepareFixture()
        {
            var world=runtime.Session.ServerWorld;
            var players=world.actors.Where(actor=>actor.player && actor.connected).ToArray();
            var target=players.Single(actor=>actor.id!=runtime.Session.LocalActorId);
            var host=players.Single(actor=>actor.id==runtime.Session.LocalActorId);
            var source=WorldProps.Find(world,"prop:crate-1");
            if(source?.definition!="mcrate1" || !PropImpactRules.IsBox(source))throw new InvalidOperationException("Нет штатного legacy mcrate1 для проверки.");
            // This probe isolates one player-victim hit. The legacy guard is unrelated to this contract,
            // and a missed/rejected player sample must not turn into a second NPC-profile experiment.
            // Remove only fixture NPCs of this level; authored room surfaces and physical props stay intact.
            var removedNpcs=world.actors.Where(actor=>!actor.player && actor.level=="factory:0").Select(actor=>actor.id).ToArray();
            foreach(string id in removedNpcs)
            {
                var npc=world.Find(id);WorldChanges.Mark(world,npc);world.actors.Remove(npc);
            }
            var room=RoomLayout.Load("factory:0",world);
            var hull=Anatomy.Movement(target);var boxHull=new MovementHull {width=source.width,height=source.height};
            bool found=false;Vector2 targetPosition=default,sourceFeet=default,hostPosition=default;
            foreach(var floor in room.platforms)
            {
                if(floor.slopeDirection!=0 || floor.width<10)continue;
                float y=floor.y+floor.height;
                for(float x=Mathf.Max(floor.x+5,room.left+5);x<Mathf.Min(floor.x+floor.width-5,room.right-5);x+=1)
                {
                    var targetAt=new Vector2(x,y);var sourceAt=new Vector2(x-1.55f,y);var hostAt=new Vector2(x-5,y);
                    if(!ActorTerrainMotion.IsClear(room,hull,targetAt) || !ActorTerrainMotion.Supported(room,hull,targetAt) ||
                        !ActorTerrainMotion.IsClear(room,Anatomy.Movement(host),hostAt) ||
                        !ActorTerrainMotion.IsClear(room,boxHull,sourceAt) ||
                        !ActorTerrainMotion.IsClear(room,boxHull,new Vector2(x+4,y)) ||
                        !RoomVisibility.Clear(room,sourceAt+Vector2.up*.6f,new Vector2(x+4,y+.6f)))continue;
                    targetPosition=targetAt;sourceFeet=sourceAt;hostPosition=hostAt;found=true;break;
                }
                if(found)break;
            }
            if(!found)throw new InvalidOperationException("В legacy комнате не найден свободный плоский участок для реальной траектории Box.");
            foreach(var actor in players)
            {
                actor.level="factory:0";actor.Position=actor==target?targetPosition:hostPosition;actor.Velocity=Vector2.zero;
                actor.climbing=false;actor.health=100;actor.down=false;actor.generation++;actor.revision++;ActorPose.Select(actor,"idle");
                WorldChanges.Mark(world,actor);
            }
            source.level="factory:0";source.Position=sourceFeet+Vector2.up*source.anchorHeight;source.vx=source.vy=0;
            source.owner=target.owner;source.held=false;source.impactFriendlyPlayers=false;source.generation++;
            WorldChanges.Mark(world,source);
            var body=Anatomy.Movement(target);
            fixture=new FastBoxFixtureMessage {source=source.id,target=target.id,owner=source.owner,generation=source.generation,
                removedNpcs=removedNpcs,
                targetGeneration=target.generation,x=source.x,y=source.y,targetX=target.x,targetY=target.y,health=target.health,
                width=body.width,height=body.height,damageSequence=target.damageSequence};
            hasFixture=true;runtime.Session.CommitWorld();NetworkServer.SendToAll(fixture);
            Debug.Log($"Fast Box fixture: существующий {source.id}, владелец/жертва={target.id}, crate=({source.x},{source.y}), target={target.Position}, v={LaunchSpeed}, убраны fixture NPC=[{string.Join(",",removedNpcs)}]. Геометрия и остальные физические тела сохранены; стартовые позы/здоровье 100 и один импульс запуска заданы явно, hit pipeline штатный.");
        }
        private bool FixtureArrived()
        {
            var world=runtime.Session.World;var source=WorldProps.Find(world,fixture.source);var target=world.Find(fixture.target);
            return source!=null && target!=null && source.generation==fixture.generation && source.owner==fixture.owner &&
                (fixture.removedNpcs==null || fixture.removedNpcs.All(id=>world.Find(id)==null)) &&
                target.generation==fixture.targetGeneration && target.health==fixture.health && target.level=="factory:0" &&
                Mathf.Abs(target.x-fixture.targetX)<.01f && Mathf.Abs(target.y-fixture.targetY)<.01f &&
                runtime.Geometry.Find(target.level)!=null && runtime.Session.LevelTime.HasLocal(target.level) && !runtime.IsLevelPreparing;
        }
        private bool EndpointMiss(PropImpactSample sample)
        {
            var body=new Rect(fixture.targetX-fixture.width*.5f,fixture.targetY,fixture.width,fixture.height);
            return sample.path!=null && !new Rect(sample.x-sample.width*.5f,sample.y-sample.anchorHeight,sample.width,sample.height).Overlaps(body);
        }
        private FixtureReadiness ReadReadiness()
        {
            var world=runtime.Session.World;
            var source=hasFixture && world!=null?WorldProps.Find(world,fixture.source):null;
            var target=Target;
            var canonicalSource=Host && hasFixture && runtime.Session.ServerWorld!=null?WorldProps.Find(runtime.Session.ServerWorld,fixture.source):null;
            return new FixtureReadiness {fixtureReceived=hasFixture,launchReceived=started,sourceExists=source!=null,targetExists=target!=null,
                expectedSourceGeneration=fixture.generation,sourceGeneration=source?.generation??-1,sourceOwner=source?.owner,
                expectedOwner=fixture.owner,sourceX=source?.x??0,sourceY=source?.y??0,sourceVx=source?.vx??0,sourceVy=source?.vy??0,
                expectedTargetGeneration=fixture.targetGeneration,targetGeneration=target?.generation??-1,targetLevel=target?.level,
                targetX=target?.x??0,targetY=target?.y??0,targetHealth=target?.health??-1,
                expectedTargetX=fixture.targetX,expectedTargetY=fixture.targetY,expectedHealth=fixture.health,
                targetPositionMatches=target!=null && Mathf.Abs(target.x-fixture.targetX)<.01f && Mathf.Abs(target.y-fixture.targetY)<.01f,
                geometryReady=target!=null && runtime.Geometry.Find(target.level)!=null,
                remainingFixtureNpcs=world==null || fixture.removedNpcs==null?Array.Empty<string>():fixture.removedNpcs.Where(id=>world.Find(id)!=null).ToArray(),
                levelClockReady=target!=null && runtime.Session.LevelTime.HasLocal(target.level),levelPreparing=runtime.IsLevelPreparing,
                peersReady=ready.Count,peerProofs=proofs.Count,canonicalSourceGeneration=canonicalSource?.generation??-1,
                canonicalSourceOwner=canonicalSource?.owner,canonicalSourceX=canonicalSource?.x??0,canonicalSourceVx=canonicalSource?.vx??0};
        }
        private void ObserveIncoming(NetworkDiagnostics.MessageInfo info)
        {
            if(info.message is PropImpactSampleAccepted accepted && hasFixture && accepted.batch.prop==fixture.source)
            {sampleMessagesIn++;sampleStepsIn+=accepted.batch.steps?.Length??0;sampleBytesIn+=(long)info.bytes*info.count;}
            else if(info.message is PropImpactAccepted acceptedContact && hasFixture)
            {
                var value=StateJson.FromJson<PropImpactContact>(acceptedContact.json);
                if(value?.source?.prop!=fixture.source || value.target!=fixture.target)return;
                contactMessagesIn++;contact??=StateJson.Copy(value);
            }
        }
        private void ObserveOutgoing(NetworkDiagnostics.MessageInfo info)
        {
            if(info.message is PropImpactSampleMessage message && hasFixture && message.batch.prop==fixture.source)
            {sampleMessagesOut++;sampleStepsOut+=message.batch.steps?.Length??0;sampleBytesOut+=(long)info.bytes*info.count;}
        }
        private void AcceptProof(NetworkConnectionToClient connection,FastBoxProofMessage proof)
        {
            var actor=runtime.Session.ConnectedActor(connection);if(actor==null || finished)return;
            if(!proof.success){NetworkServer.SendToAll(new FastBoxFinishedMessage {detail=proof.detail});return;}
            proofs[connection.connectionId]=proof;if(proofs.Count!=2)return;
            var victim=runtime.Session.ServerWorld.Find(fixture.target);var all=proofs.Values.ToArray();
            bool valid=all.All(value=>value.contact==all[0].contact && value.health==victim.health && value.receipts==1 &&
                value.damageSequence==victim.damageSequence && value.acceptedSamples>0 && value.acceptedContacts>0 &&
                (!RequireEndpointMiss || value.endpointMiss)) && victim.resolvedAttacks.Count(id=>id==all[0].contact)==1;
            NetworkServer.SendToAll(new FastBoxFinishedMessage {success=valid,detail=valid?
                "Штатный быстрый Box: принятый путь дошёл обоим участникам, владелец жертвы подтвердил контакт, HP/receipt совпали с хостом и не повторились.":
                "Доказательства быстрого Box расходятся между хостом и клиентом."});
        }
        private void Fail(string detail)
        {
            if(Host && NetworkServer.active)NetworkServer.SendToAll(new FastBoxFinishedMessage {detail=detail});
            else if(NetworkClient.isConnected)NetworkClient.Send(new FastBoxProofMessage {success=false,detail=detail});
            Finish(false,detail);
        }
        private void Finish(bool success,string detail)
        {
            if(finished)return;finished=true;
            File.WriteAllText(runtime.Options.Report,StateJson.ToJson(new Report {success=success,detail=detail,phase=phase,
                requestedFps=runtime.Options.ProbeFrameRate,launchSpeed=LaunchSpeed,fixture=fixture,contact=contact,
                bootstrapRetries=bootstrapRetries,connectionState=ConnectionState,stage=stage,readiness=ReadReadiness(),
                initialHealth=fixture.health,finalHealth=Target?.health??-1,actualDamage=fixture.health-(Target?.health??fixture.health),
                receipts=contact==null?0:Target?.resolvedAttacks.Count(id=>id==contact.id)??0,
                endpointMissRequired=RequireEndpointMiss,endpointMiss=contact!=null && EndpointMiss(contact.source),
                sampleMessagesIn=sampleMessagesIn,sampleStepsIn=sampleStepsIn,sampleBytesIn=sampleBytesIn,
                sampleMessagesOut=sampleMessagesOut,sampleStepsOut=sampleStepsOut,sampleBytesOut=sampleBytesOut,contactMessagesIn=contactMessagesIn}));
            Debug.Log("Fast Box probe: "+(success?"PASS — ":"FAIL — ")+detail);StartCoroutine(Exit(success));
        }
        private IEnumerator Exit(bool success){yield return new WaitForSecondsRealtime(1);Application.Quit(success?0:1);}
        private void OnDestroy(){NetworkDiagnostics.InMessageEvent-=ObserveIncoming;NetworkDiagnostics.OutMessageEvent-=ObserveOutgoing;}
        [Serializable] private sealed class FixtureReadiness
        {
            public bool fixtureReceived,launchReceived,sourceExists,targetExists,targetPositionMatches,geometryReady,levelClockReady,levelPreparing;
            public int expectedSourceGeneration,sourceGeneration,expectedTargetGeneration,targetGeneration,peersReady,peerProofs,canonicalSourceGeneration;
            public string sourceOwner,expectedOwner,targetLevel,canonicalSourceOwner;
            public string[] remainingFixtureNpcs;
            public float sourceX,sourceY,sourceVx,sourceVy,targetX,targetY,targetHealth,expectedTargetX,expectedTargetY,expectedHealth,canonicalSourceX,canonicalSourceVx;
        }
        [Serializable] private sealed class Report
        {
            public bool success,endpointMissRequired,endpointMiss;
            public string detail,connectionState,stage;
            public FixtureReadiness readiness;
            public int bootstrapRetries;
            public int phase,requestedFps,receipts,sampleMessagesIn,sampleStepsIn,sampleMessagesOut,sampleStepsOut,contactMessagesIn;
            public long sampleBytesIn,sampleBytesOut;
            public float launchSpeed,initialHealth,finalHealth,actualDamage;
            public FastBoxFixtureMessage fixture;
            public PropImpactContact contact;
        }
    }
}
