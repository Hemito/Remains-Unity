using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // Projects only non-owned live replicas. Recovery snapshots and owner messages remain untouched.
    public sealed class RemoteActorMotion
    {
        private readonly Remains.Content.MovementSettings settings;
        public RemoteActorMotion():this(Remains.Content.MovementSettings.Load()) {}
        public RemoteActorMotion(Remains.Content.MovementSettings settings)
        {
            this.settings=settings??throw new System.ArgumentNullException(nameof(settings));
        }
        public const float PredictionSeconds=.1f,CorrectionSeconds=.05f;
        private sealed class Sample
        {
            public string owner,level;
            public int generation,lifecycle,seen;
            public uint sequence;
            public bool down,climbing,pairedBody;
            public string pose;
            public uint poseSequence;
            public Vector2 position,velocity,correction,received;
            // The replicated weapon tip relative to the body it was captured with: it moves with the shown body.
            public Vector2 tip;
            public float age,phase,phaseCorrection,receivedPhase;
            public bool clockReady;
            public double clockOffset;
        }
        private readonly Dictionary<string,Sample> samples=new();
        private readonly List<string> removed=new();
        private int tick;
        private string worldId;
        // Lifetime diagnostic: count explicit confirmed-pair choices, never hidden floor fits.
        public long TerrainPairSnaps {get;private set;}

        // The caller must not independently advance a phase belonging to this
        // confirmed pair. Detached adapters retain their existing animation clock.
        public bool ControlsPosePhase(ActorState actor)=>actor!=null && !ActorSessionRules.IsPassive(actor) &&
            samples.TryGetValue(actor.id,out var sample) && (sample.climbing || sample.pairedBody) && sample.owner==actor.owner &&
            sample.level==actor.level && sample.generation==actor.generation && sample.lifecycle==actor.lifecycleSequence &&
            sample.pose==actor.pose && sample.poseSequence==actor.poseSequence;

        private readonly Dictionary<string,(ActorState source,Vector2 position,Vector2 bodyPosition,Vector2 tip,float phase,bool footContact)> presentations=new();
        public ActorState Presentation(ActorState actor)
        {
            if(actor==null || !presentations.TryGetValue(actor.id,out var value) || !ReferenceEquals(value.source,actor)) return actor;
            return actor.PresentationCopy(value.position,value.bodyPosition,value.tip,value.phase,value.footContact);
        }
        private readonly ConnectedPlayers connected=new();
        public void Step(WorldState world,string localOwner,float dt,System.Func<string,bool> paused,double now,bool pairBoundBodyPhase=false,
            IReadOnlyList<ActorState> frameActors=null,ConnectedPlayers framePlayers=null,bool preserveWorld=false)
        {
            if(worldId!=world.worldId) {Clear();worldId=world.worldId;}
            tick++;dt=Mathf.Max(0,dt);
            if(framePlayers==null) {connected.Refresh(world);framePlayers=connected;}
            var actors=frameActors??world.actors;
            for(int i=0;i<actors.Count;i++)
            {
                var actor=actors[i];
                if(actor.owner==localOwner || !ActorPresence.IsPresent(actor)) {samples.Remove(actor.id);presentations.Remove(actor.id);continue;}
                var canonicalPosition=actor.Position;float canonicalPhase=actor.poseTime,canonicalCorrection=actor.poseCorrectionRemaining;
                float canonicalTipX=actor.weaponTipX,canonicalTipY=actor.weaponTipY;
                try
                {
                bool climbing=actor.climbing && !ActorSessionRules.IsPassive(actor);
                bool pairedBody=pairBoundBodyPhase && !ActorSessionRules.IsPassive(actor) && ActorBodySupport.Sample(actor).HasFootProfile;
                bool reset=!samples.TryGetValue(actor.id,out var sample) || sample.owner!=actor.owner || sample.level!=actor.level ||
                    sample.generation!=actor.generation || sample.lifecycle!=actor.lifecycleSequence || sample.down!=ActorSessionRules.IsPassive(actor) ||
                    !ActorMotionReplication.IsNewer(actor.motionSequence,sample.sequence) && (sample.climbing!=climbing || sample.pairedBody!=pairedBody);
                if(reset)
                {
                    sample=new Sample {owner=actor.owner,level=actor.level,generation=actor.generation,lifecycle=actor.lifecycleSequence,
                        sequence=actor.motionSequence,down=ActorSessionRules.IsPassive(actor),position=actor.Position,received=actor.Position,velocity=actor.Velocity,
                        climbing=climbing,pairedBody=pairedBody,pose=actor.pose,poseSequence=actor.poseSequence,phase=actor.poseTime,receivedPhase=actor.poseTime,
                        tip=WeaponTip(actor)-actor.Position};
                    samples[actor.id]=sample;
                    ObserveClock(actor,sample,now);
                }
                else if(ActorMotionReplication.IsNewer(actor.motionSequence,sample.sequence))
                {
                    var received=actor.Position;
                    if(preserveWorld && !climbing && !pairedBody) sample.phase=actor.poseTime;
                    float age=ObserveClock(actor,sample,now);
                    var projected=ActorSessionRules.IsPassive(actor) || climbing || pairedBody?received:received+actor.Velocity*age;
                    // Teleports must not be traversed as motion. Normal envelopes include the last observed speed.
                    float discontinuity=Mathf.Max(3,(sample.velocity.magnitude+actor.Velocity.magnitude)*PredictionSeconds*2);
                    bool teleport=Vector2.Distance(received,sample.received)>discontinuity;
                    if(climbing || pairedBody)
                    {
                        // A hold resets phase; a direction/rate or pose change is
                        // a different path. Never traverse that reset as an animation.
                        bool changedPath=sample.climbing!=climbing || sample.pairedBody!=pairedBody || sample.pose!=actor.pose || sample.poseSequence!=actor.poseSequence ||
                            (sample.velocity-actor.Velocity).sqrMagnitude>.000001f ||
                            (actor.poseTime-sample.receivedPhase)*actor.vy<-.000001f;
                        if(teleport || changedPath)
                        {sample.position=received;sample.phase=actor.poseTime;sample.correction=Vector2.zero;sample.phaseCorrection=0;}
                        else
                        {sample.correction=received-sample.position;sample.phaseCorrection=actor.poseTime-sample.phase;}
                    }
                    else if(teleport || sample.climbing || sample.pairedBody)
                    {sample.position=projected;sample.correction=Vector2.zero;sample.phaseCorrection=0;}
                    else sample.correction=projected-sample.position;
                    sample.received=received;sample.tip=WeaponTip(actor)-received;sample.sequence=actor.motionSequence;sample.velocity=actor.Velocity;sample.age=age;
                    sample.climbing=climbing;sample.pairedBody=pairedBody;sample.pose=actor.pose;sample.poseSequence=actor.poseSequence;sample.receivedPhase=actor.poseTime;
                }
                sample.seen=tick;
                bool running=sample.clockReady && !paused(actor.level) && framePlayers.OnLevel(actor.level);
                if(running)
                {
                    // Bodies interpolate toward confirmed positions only: predicting their
                    // last falling velocity would carry them through an unseen landing.
                    float predict=ActorSessionRules.IsPassive(actor) || sample.climbing || sample.pairedBody?0:Mathf.Min(dt,Mathf.Max(0,PredictionSeconds-sample.age));
                    sample.age+=dt;
                    float fraction=1-Mathf.Exp(-dt/CorrectionSeconds);
                    var correction=sample.correction*fraction;
                    sample.correction-=correction;
                    sample.position+=sample.velocity*predict+correction;
                    if(sample.climbing || sample.pairedBody)
                    {
                        float phaseCorrection=sample.phaseCorrection*fraction;
                        sample.phaseCorrection-=phaseCorrection;sample.phase+=phaseCorrection;
                    }
                }
                actor.Position=sample.position;
                if(preserveWorld || sample.climbing || sample.pairedBody) actor.poseTime=sample.phase;
                if(running) ResolveTerrainPair(actor,sample);
                var shown=actor.Position;actor.weaponTipX=shown.x+sample.tip.x;actor.weaponTipY=shown.y+sample.tip.y;
                if(preserveWorld)
                {
                    if(running && !ControlsPosePhase(actor)) PlayerGait.Advance(actor,dt,settings);
                    sample.phase=actor.poseTime;
                    var support=ActorBodySupport.Sample(actor);
                    presentations[actor.id]=(actor,actor.Position,support.BodyPosition,new Vector2(actor.weaponTipX,actor.weaponTipY),actor.poseTime,support.HasContact);
                }
                }
                finally
                {
                    if(preserveWorld)
                    {
                        actor.Position=canonicalPosition;actor.poseTime=canonicalPhase;actor.poseCorrectionRemaining=canonicalCorrection;
                        actor.weaponTipX=canonicalTipX;actor.weaponTipY=canonicalTipY;
                    }
                }
            }
            removed.Clear();foreach(var pair in samples) if(pair.Value.seen!=tick) removed.Add(pair.Key);
            foreach(string id in removed) {samples.Remove(id);presentations.Remove(id);}
        }
        private static Vector2 WeaponTip(ActorState actor)=>new(actor.weaponTipX,actor.weaponTipY);
        private void ResolveTerrainPair(ActorState actor,Sample sample)
        {
            if(!sample.pairedBody || actor.vy!=0 || actor.climbing || ActorSessionRules.IsPassive(actor) ||
                sample.owner!=actor.owner || sample.level!=actor.level || sample.generation!=actor.generation ||
                sample.lifecycle!=actor.lifecycleSequence || sample.sequence!=actor.motionSequence ||
                sample.pose!=actor.pose || sample.poseSequence!=actor.poseSequence) return;
            var intermediate=ActorBodySupport.Sample(actor);
            if(intermediate.Outcome!=ActorBodySupportOutcome.Unsupported) return;
            var position=actor.Position;float phase=actor.poseTime;bool accepted=false;
            try
            {
                // Probe the same actor/binding synchronously, before publishing it to any
                // consumer. A real endpoint must fit; no contact is projected onto a chord.
                actor.Position=sample.received;actor.poseTime=sample.receivedPhase;
                var confirmed=ActorBodySupport.Sample(actor);
                if(!confirmed.IsBound || !confirmed.Grounded || !confirmed.HasContact ||
                    confirmed.GeometryRevision!=intermediate.GeometryRevision) return;
                sample.position=sample.received;sample.phase=sample.receivedPhase;
                sample.correction=Vector2.zero;sample.phaseCorrection=0;
                TerrainPairSnaps++;accepted=true;
            }
            finally
            {
                if(!accepted) {actor.Position=position;actor.poseTime=phase;}
            }
        }
        private static float ObserveClock(ActorState actor,Sample sample,double now)
        {
            // A recovered/handoff pose can predate this owner's clock. Wait for its
            // first publication; a previous owner's timestamp is not comparable.
            if(actor.motionClockGeneration!=actor.generation) {sample.clockReady=false;return 0;}
            if(!double.IsFinite(actor.motionSentAt) || actor.motionSentAt<0)
            {
                sample.clockReady=false;
                Debug.LogWarning($"Некорректная отметка движения: actor={actor.id}, generation={actor.generation}, sequence={actor.motionSequence}, time={actor.motionSentAt}.");
                return 0;
            }
            double offset=now-actor.motionSentAt;
            sample.clockOffset=sample.clockReady?System.Math.Min(sample.clockOffset,offset):offset;
            sample.clockReady=true;
            // Minimum observed offset includes the unknown constant one-way delay.
            // Only excess delivery delay is compensated; no cross-PC clock equality.
            return (float)System.Math.Clamp(offset-sample.clockOffset,0,PredictionSeconds);
        }
        public void Clear() {samples.Clear();presentations.Clear();}
    }
}
