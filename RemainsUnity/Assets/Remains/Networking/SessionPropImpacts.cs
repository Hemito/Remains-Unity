using System;
using System.Collections.Generic;
using Mirror;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Networking
{
    public struct PropImpactRequest : NetworkMessage {public string prop,sample,target;public int generation,lifecycle;public float targetVx,targetVy;}
    public struct PropImpactAccepted : NetworkMessage {public string json;}

    // The host journals source samples and accepted contact decisions. It does not re-test victim geometry.
    // NPC contact belongs to the Box owner; player contact belongs to that player's owner.
    public sealed class SessionPropImpacts
    {
        private readonly CoopSession session;
        private readonly Dictionary<string,PropImpactSample> accepted=new(StringComparer.Ordinal);
        public PropImpactSpatialIndex Spatial {get;}=new();
        private readonly Dictionary<string,Dictionary<string,PropImpactContact>> pending=new(StringComparer.Ordinal),localPending=new(StringComparer.Ordinal);
        public PropImpactTargetIndex Targets {get;}=new();
        private WorldState serverGraph;
        private string clientWorld;
        private readonly Dictionary<string,Queue<PropImpactSample>> expirations=new(StringComparer.Ordinal);
        private readonly Dictionary<string,Queue<PropImpactSample>> serverExpirations=new(StringComparer.Ordinal);
        private readonly Dictionary<string,bool> running=new(StringComparer.Ordinal);
        private readonly List<string> activeLevels=new();
        private readonly PropImpactSourceInbox newSources=new();
        private double nextRetry;
        private Func<ActorState,PropImpactContact,bool> apply;
        private PropImpactPlausibility plausibility;
        private readonly PropImpactBatchQueue outgoing;
        public void PrepareLevel(string level,RoomLayout room)
        {plausibility.ResetWorld(session.ServerWorld?.worldId);plausibility.Prepare(level,room);}
        public IReadOnlyDictionary<string,PropImpactSample> Samples=>accepted;
        public event Action<PropState> ImpulseAdopted;
        // Called only with parts already consumed by the canonical tick composer, not a world scan.
        public void ObserveCanonicalParts(IEnumerable<object> parts)
        {
            var world=session.ServerWorld;
            if(world==null || plausibility==null || parts==null) return;
            plausibility.ResetWorld(world.worldId);double now=Time.unscaledTimeAsDouble;
            foreach(var part in parts)
                // The initial snapshot also contains moving boxes in unloaded regions.
                // Their poses are frozen until SessionTravel restores the level and its limits.
                if(part is PropState prop && PropImpactRules.IsBox(prop) && session.StartupRooms?.Deferred(prop.level)!=true)
                    plausibility.ObserveCanonical(world.worldId,prop,now);
        }
        public void ObserveCanonicalPose(PropState prop)
        {
            var world=session.ServerWorld;
            if(world==null || plausibility==null || prop==null || !PropImpactRules.IsBox(prop)) return;
            if(session.StartupRooms?.Deferred(prop.level)==true)return;
            if(!ReferenceEquals(WorldProps.Find(world,prop.id),prop))
            {Debug.LogWarning($"История Box отклонила неканоническую позу: world={world.worldId}, prop={prop.id}.");return;}
            plausibility.ObserveCanonical(world.worldId,prop,Time.unscaledTimeAsDouble);
        }
        public SessionPropImpacts(CoopSession session)
        {
            this.session=session;session.Changed+=()=>
            {
                if(session.World==null || session.LastChange.Any(WorldChangeKind.Actors|WorldChangeKind.Identity))
                {Targets.Refresh(session.World,session.LastChangedParts);newSources.DropInactive(Targets.HasLevel);}
            };
            outgoing=new PropImpactBatchQueue(batch=>session.SendToServer(new PropImpactSampleMessage {batch=batch}),
                message=>Debug.LogWarning(message),CurrentOutgoing);
        }
        private static void Put(Dictionary<string,Dictionary<string,PropImpactContact>> groups,PropImpactContact contact)
        {
            if(!groups.TryGetValue(contact.source.level,out var level)) groups.Add(contact.source.level,level=new Dictionary<string,PropImpactContact>(StringComparer.Ordinal));
            level[contact.id]=contact;
        }
        public void Configure(Func<ActorState,PropImpactContact,bool> receiver)=>apply=receiver??throw new ArgumentNullException(nameof(receiver));
        public void RegisterServer()
        {
            var settings=TelekinesisSettings.Load();
            var progression=Remains.Content.ProgressionCatalog.Original;
            float rangeScale=progression.MaximumTelekinesisRangeScale;
            plausibility=new PropImpactPlausibility(settings.range*rangeScale,settings.releaseRange*rangeScale,
                level=>RoomLayout.Load(level,session.ServerWorld),progression.MaximumTelekinesisResponseScale,
                progression.MaximumTelekineticThrowImpulse*Mathf.Max(1f,ArmorProtectionCatalog.Current.MaximumMagicMultiplier));
            serverGraph=null;pending.Clear();serverExpirations.Clear();nextRetry=0;
            session.RegisterServerHandler<PropImpactSampleMessage>(MessageTiming.Server<PropImpactSampleMessage>(Sample));
            session.RegisterServerHandler<PropImpactRequest>(MessageTiming.Server<PropImpactRequest>(Contact));
        }
        public void RegisterClient()
        {
            ClientImpulseEpoch=Guid.NewGuid().ToString("N");
            outgoing.Clear();
            accepted.Clear();Spatial.Clear();expirations.Clear();newSources.Clear();localPending.Clear();clientWorld=null;
            NetworkClient.RegisterHandler<PropImpactSampleAccepted>(MessageTiming.Client<PropImpactSampleAccepted>(message=>ReceiveSamples(message.batch)));
            NetworkClient.RegisterHandler<PropImpactAccepted>(MessageTiming.Client<PropImpactAccepted>(message=>
            {
                var contact=StateJson.FromJson<PropImpactContact>(message.json);
                if(session.World==null || contact?.source?.world!=session.World.worldId) return;
                ResetWorld();
                var prop=WorldProps.Find(session.World,contact.source.prop);
                if(PropImpactRules.AdoptImpulse(prop,contact,ClientImpulseEpoch)) ImpulseAdopted?.Invoke(prop);
                Put(localPending,contact);
            }));
        }
        private void ReceiveSamples(PropImpactBatchData batch)
        {
            if(session.World==null || batch.world!=session.World.worldId || !batch.ValidHeader) return;
            ResetWorld();
            for(int i=0;i<batch.steps.Length;i++)
            {
                var sample=batch.Sample(i);
                if(!PropImpactRules.Valid(sample))
                {Debug.LogWarning($"Отклонён подтверждённый шаг Box: prop={batch.prop}, sequence={sample.sequence}.");continue;}
                if(!accepted.TryGetValue(sample.prop,out var old) || sample.generation>old.generation ||
                    sample.generation==old.generation && PropReplication.IsNewer(sample.sequence,old.sequence))
                {
                    accepted[sample.prop]=sample;Spatial.Add(sample);
                    if(!expirations.TryGetValue(sample.level,out var queue)) expirations.Add(sample.level,queue=new Queue<PropImpactSample>());
                    queue.Enqueue(sample);
                    // Geometry is decided once at accepted-source delivery, never against an old retained
                    // point on a later frame. The two-second index is delivery/history retention only.
                    newSources.Accept(sample,Targets.HasLevel(sample.level));
                    var prop=WorldProps.Find(session.World,sample.prop);
                    if(prop!=null && prop.generation==sample.generation)
                    {
                        prop.impacts??=new PropImpactJournal();
                        if(prop.impacts.sampleGeneration!=sample.generation || PropReplication.IsNewer(sample.sequence,prop.impacts.sampleSequence))
                        {prop.impacts.sampleGeneration=sample.generation;prop.impacts.sampleSequence=sample.sequence;}
                    }
                }
            }
        }
        public string ClientImpulseEpoch {get;private set;}
        private void ResetWorld()
        {
            if(clientWorld==session.World?.worldId) return;
            accepted.Clear();Spatial.Clear();expirations.Clear();newSources.Clear();localPending.Clear();clientWorld=session.World?.worldId;
            if(session.World==null) return;
            // Recovery/join reads the durable accepted journals once; ordinary snapshots do not re-scan them.
            foreach(var prop in WorldProps.All(session.World)) if(prop.impacts!=null)
                foreach(var contact in prop.impacts.contacts) Put(localPending,contact);
        }
        public void Publish(PropImpactSample sample)
        {
            outgoing.Reset(session.World?.worldId,session.LocalOwner);
            outgoing.Enqueue(sample,Time.unscaledTimeAsDouble);
        }
        private bool CurrentOutgoing(PropImpactBatchData batch)
        {
            var world=session.World;
            if(world==null || batch.world!=world.worldId || batch.owner!=session.LocalOwner ||
                session.LocalActor==null || !session.LocalActor.connected || session.Pause.IsPaused(batch.level) ||
                !Targets.HasLevel(batch.level)) return false;
            var prop=WorldProps.Find(world,batch.prop);
            return prop!=null && prop.owner==batch.owner && prop.level==batch.level && prop.generation==batch.generation &&
                !prop.held && PropImpactRules.IsBox(prop);
        }
        public void Report(PropImpactSample sample,ActorState target)=>session.SendToServer(new PropImpactRequest
        {prop=sample.prop,sample=sample.id,target=target.id,generation=target.generation,lifecycle=target.lifecycleSequence,targetVx=target.vx,targetVy=target.vy});
        public void Expire(string level,double now)
        {
            if(!expirations.TryGetValue(level,out var queue)) return;
            while(queue.Count>0 && queue.Peek().at<now-PropImpactRules.SampleHistorySeconds)
            {
                var sample=queue.Dequeue();
                if(accepted.TryGetValue(sample.prop,out var current) && current.id==sample.id)
                {accepted.Remove(sample.prop);Spatial.Remove(sample.prop,sample.id);}
            }
        }
        public void DrainSources(string level,List<PropImpactSample> output)
            =>newSources.Drain(level,output);
        public bool HasPendingSources(string level)=>newSources.HasPending(level);
        private void Sample(NetworkConnectionToClient connection,PropImpactSampleMessage message)
        {
            var actor=session.ConnectedActor(connection);var world=session.ServerWorld;
            if(world==null || actor==null) return;
            var batch=message.batch;
            if(!batch.ValidHeader || batch.world!=world.worldId || batch.owner!=actor.owner)
            {Debug.LogWarning($"Отклонена пачка Box: world={batch.world}, prop={batch.prop}, owner={batch.owner}/{actor.owner}.");return;}
            var prop=WorldProps.Find(world,batch.prop);
            if(prop==null || !PropPoseScope.CanPublish(world,actor,prop,session.Pause.IsServerPaused(prop.level)) ||
                !session.LevelTime.HasLocal(prop.level)) return;
            var acceptedSteps=new List<PropImpactWireStep>(batch.steps.Length);
            plausibility.ResetWorld(world.worldId);
            PropImpactBatchData canonical=default;bool anyNew=false;
            void Reply()
            {
                if(acceptedSteps.Count==0) return;
                canonical.steps=acceptedSteps.ToArray();var reply=new PropImpactSampleAccepted {batch=canonical};
                if(anyNew) {WorldChanges.Mark(world,prop);NetworkServer.SendToAll(reply);}
                else connection.Send(reply);
                acceptedSteps.Clear();anyNew=false;
            }
            for(int i=0;i<batch.steps.Length;i++)
            {
                var incoming=batch.Sample(i);
                bool duplicate=prop.impacts?.samples.Exists(value=>value.id==incoming.id)==true;
                if(!duplicate && !plausibility.Sample(prop,incoming,Time.unscaledTimeAsDouble,out string sampleReason))
                {Debug.LogWarning($"Отклонён неправдоподобный образец Box: prop={prop.id}, owner={actor.owner}, sample={incoming.id}; {sampleReason}");continue;}
                if(!PropImpactRules.AcceptSample(world,prop,actor.owner,incoming,session.LevelTime.ReadServer(prop.level),out var sample))
                {Debug.LogWarning($"Отклонён образец Box: id={incoming.id}, prop={prop.id}, owner={actor.owner}, generation={prop.generation}/{incoming.generation}.");continue;}
                // A historical duplicate can retain a different canonical friendly-player flag.
                if(acceptedSteps.Count>0 && (canonical.width!=sample.width || canonical.height!=sample.height || canonical.anchorHeight!=sample.anchorHeight ||
                    canonical.mass!=sample.mass || canonical.friendlyPlayers!=sample.friendlyPlayers)) Reply();
                if(acceptedSteps.Count==0) canonical=PropImpactBatchData.Header(sample);
                acceptedSteps.Add(PropImpactWireStep.From(sample));
                if(!duplicate)
                {
                    anyNew=true;
                    if(!serverExpirations.TryGetValue(sample.level,out var expiry)) serverExpirations.Add(sample.level,expiry=new Queue<PropImpactSample>());
                    expiry.Enqueue(sample);
                }
            }
            Reply();
        }
        private void Contact(NetworkConnectionToClient connection,PropImpactRequest request)
        {
            var reporter=session.ConnectedActor(connection);var world=session.ServerWorld;
            if(world==null || reporter==null) return;
            var prop=WorldProps.Find(world,request.prop);var target=world.Find(request.target);
            if(prop?.impacts==null || target==null || target.generation!=request.generation || target.lifecycleSequence!=request.lifecycle || target.level!=prop.level ||
                session.Pause.IsServerPaused(prop.level) || !LevelActivity.HasConnectedPlayer(world,prop.level)) return;
            var sample=prop.impacts.samples.Find(value=>value.id==request.sample);
            if(sample==null || !PropImpactRules.CanReport(sample,target,reporter.owner))
            {Debug.LogWarning($"Отклонён контакт Box без принятого источника/права решения: prop={prop.id}, sample={request.sample}, target={target.id}, reporter={reporter.owner}.");return;}
            string id=sample.id+":"+target.id+":"+target.lifecycleSequence;
            var previous=prop.impacts.contacts.Find(value=>value.id==id);
            if(previous!=null) {connection.Send(new PropImpactAccepted {json=StateJson.ToJson(previous)});return;}
            if(!PropImpactCatalog.ResolveBody(target,out var profile))
            {Debug.LogWarning($"Нет профиля физического контакта Box: target={target.id}, type={target.actorType}, prop={prop.id}; контакт пропущен.");return;}
            if(!plausibility.Target(target,new Vector2(request.targetVx,request.targetVy),profile.knocked,out var targetVelocity,out string targetReason))
            {Debug.LogWarning($"Отклонён неправдоподобный контакт Box: prop={prop.id}, target={target.id}, sample={sample.id}; {targetReason}");return;}
            var contact=PropImpactRules.Prepare(world,prop,sample,target,profile,targetVelocity,session.LevelTime.ReadServer(prop.level));
            if(contact==null) return;
            PropImpactRules.Commit(world,prop,target,contact);ObserveCanonicalPose(prop);Put(pending,contact);
            NetworkServer.SendToAll(new PropImpactAccepted {json=StateJson.ToJson(contact)});
            session.CommitWorldAtFrameEnd();
        }
        private readonly List<string> completed=new();
        public void Step()
        {
            outgoing.Reset(session.World?.worldId,session.LocalOwner);
            outgoing.Step(Time.unscaledTimeAsDouble);
            activeLevels.Clear();activeLevels.AddRange(Targets.Levels);
            if(NetworkServer.active && session.ServerWorld!=null)
            {
                if(serverGraph!=session.ServerWorld)
                {
                    serverGraph=session.ServerWorld;pending.Clear();serverExpirations.Clear();
                    foreach(var prop in WorldProps.All(serverGraph)) if(prop.impacts!=null)
                    {
                        foreach(var contact in prop.impacts.contacts) Put(pending,contact);
                        foreach(var sample in prop.impacts.samples)
                        {
                            if(!serverExpirations.TryGetValue(sample.level,out var expiry)) serverExpirations.Add(sample.level,expiry=new Queue<PropImpactSample>());
                            expiry.Enqueue(sample);
                        }
                    }
                    foreach(var queue in serverExpirations.Values)
                    {
                        var sorted=queue.ToArray();Array.Sort(sorted,(a,b)=>a.at.CompareTo(b.at));queue.Clear();
                        foreach(var sample in sorted) queue.Enqueue(sample);
                    }
                }
                if(NetworkTime.time>=nextRetry)
                {
                    nextRetry=NetworkTime.time+.15;completed.Clear();
                    running.Clear();
                    foreach(string level in activeLevels)
                    {
                        if(!Running(serverGraph,level,true)) continue;
                        ExpireServer(level);
                        if(!pending.TryGetValue(level,out var levelPending)) continue;
                        completed.Clear();
                        foreach(var pair in levelPending)
                        {
                        var contact=pair.Value;
                        if(!Running(serverGraph,contact.source.level,true)) continue;
                        var target=serverGraph.Find(contact.target);
                        if(target==null || target.lifecycleSequence!=contact.lifecycle || target.level!=contact.source.level ||
                            target.health<=0 || target.resolvedAttacks.Contains(contact.id)) {completed.Add(pair.Key);continue;}
                        NetworkServer.SendToAll(new PropImpactAccepted {json=StateJson.ToJson(contact)});
                        }
                        foreach(string id in completed)
                        {
                            var finished=levelPending[id];var prop=WorldProps.Find(serverGraph,finished.source.prop);
                            if(prop?.impacts!=null && prop.impacts.contacts.RemoveAll(value=>value.id==id)>0) WorldChanges.Mark(serverGraph,prop);
                            levelPending.Remove(id);
                        }
                    }
                }
            }
            if(session.World==null || apply==null) return;
            ResetWorld();completed.Clear();running.Clear();
            foreach(string level in activeLevels)
            {
                if(!localPending.TryGetValue(level,out var levelPending) || !Running(session.World,level,false)) continue;
                completed.Clear();
                foreach(var pair in levelPending)
                {
                var contact=pair.Value;
                if(!Running(session.World,contact.source.level,false)) continue;
                var target=session.World.Find(contact.target);
                if(target==null || target.lifecycleSequence!=contact.lifecycle || target.level!=contact.source.level || target.health<=0 ||
                    target.resolvedAttacks.Contains(contact.id)) {completed.Add(pair.Key);continue;}
                if(target.owner!=session.LocalOwner) continue;
                if(apply(target,contact)) session.PublishActor(target);
                completed.Add(pair.Key);
                }
                foreach(string id in completed) levelPending.Remove(id);
            }
        }
        private bool Running(WorldState world,string level,bool server)
        {
            if(!running.TryGetValue(level,out bool value))
                running[level]=value=!(server?session.Pause.IsServerPaused(level):session.Pause.IsPaused(level)) && LevelActivity.HasConnectedPlayer(world,level);
            return value;
        }
        private void ExpireServer(string level)
        {
            if(!serverExpirations.TryGetValue(level,out var queue) || !session.LevelTime.HasLocal(level)) return;
            double before=session.LevelTime.ReadServer(level)-PropImpactRules.SampleHistorySeconds;
            while(queue.Count>0 && queue.Peek().at<before)
            {
                var sample=queue.Dequeue();
                var prop=WorldProps.Find(serverGraph,sample.prop);
                if(prop?.impacts!=null && prop.impacts.samples.RemoveAll(value=>value.id==sample.id)>0) WorldChanges.Mark(serverGraph,prop);
            }
        }
    }
}
