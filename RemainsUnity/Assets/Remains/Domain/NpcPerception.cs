using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class NpcPerceptionSettings
    {
        [Range(0,360),InspectorName("Обзор по стволу, ° (0 — по корпусу)")] public float weaponConeDegrees;
        [Min(.01f),InspectorName("Дальность зрения")] public float sightDistance;
        [Min(0),InspectorName("Близкое обнаружение позади")] public float closeDistance;
        [Min(.01f),InspectorName("Время распознавания, с")] public float recognitionSeconds;
        [Min(.01f),InspectorName("Память контакта, с")] public float memorySeconds;
        [Min(0),InspectorName("Дальность реакции на шум")] public float hearingDistance;
        [Min(0),InspectorName("Высота точки зрения")] public float eyeHeight;
        [Min(0),InspectorName("Высота наблюдаемой точки")] public float targetHeight;

        public void Validate()
        {
            if(!float.IsFinite(weaponConeDegrees) || weaponConeDegrees<0 || weaponConeDegrees>360 ||
                !float.IsFinite(sightDistance) || sightDistance<=0 || !float.IsFinite(closeDistance) || closeDistance<0 || closeDistance>sightDistance ||
                !float.IsFinite(recognitionSeconds) || recognitionSeconds<=0 || !float.IsFinite(memorySeconds) || memorySeconds<=0 ||
                !float.IsFinite(hearingDistance) || hearingDistance<0 || !float.IsFinite(eyeHeight) || eyeHeight<0 ||
                !float.IsFinite(targetHeight) || targetHeight<0)
                throw new InvalidOperationException("Восприятие NPC: неверные дальности, высоты или время реакции/памяти.");
        }
    }

    // Persist this together with the actor. A simulation owner must not reconstruct it from visuals.
    [Serializable]
    public sealed class NpcPerceptionMemory
    {
        public string candidate;
        public float exposureSeconds;
        public bool hasKnownPosition;
        public bool securityAlert;
        public NpcSpeechState speech;
        public NpcEscape escape;
        public LevitatedFocus levitation;
        public float knownX,knownY,remainingSeconds;
        public Vector2 KnownPosition=>new(knownX,knownY);
        public NpcPerceptionMemory Copy()=>(NpcPerceptionMemory)MemberwiseClone();
    }

    // Independent perception policy. ActorState.target remains the sole confirmed target ID.
    // Sampling cadence and authoritative ownership belong to the caller, not this module.
    public enum HearingResult { Inaudible, AlreadyEngaged, Updated, New }

    public sealed class NpcPerception
    {
        public static void CopyState(ActorState source,ActorState destination)
        {
            if(source.player) return;
            if(source.perception==null) throw new InvalidOperationException($"Отсутствует память восприятия: actor={source.id}, type={source.actorType}.");
            destination.target=source.target;destination.perception=source.perception.Copy();
        }
        private readonly float weaponHalfAngle;
        private readonly float sightDistance,sightSquared,closeSquared,hearingSquared,recognitionSeconds,memorySeconds,eyeHeight,targetHeight;
        private readonly bool tracksScent;
        public NpcPerception(NpcPerceptionSettings settings,bool tracksScent=false)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            this.tracksScent=tracksScent;
            weaponHalfAngle=settings.weaponConeDegrees*.5f;
            sightDistance=settings.sightDistance;sightSquared=sightDistance*sightDistance;
            closeSquared=settings.closeDistance*settings.closeDistance;
            hearingSquared=settings.hearingDistance*settings.hearingDistance;recognitionSeconds=settings.recognitionSeconds;
            memorySeconds=settings.memorySeconds;eyeHeight=settings.eyeHeight;targetHeight=settings.targetHeight;
        }
        // brightness: how lit a subject stands, 0–1 (NpcDarkVision); null: full sight.
        public bool CanSee(ActorState observer,ActorState subject,Func<Vector2,Vector2,bool> clearSight,
            Func<ActorState,float> brightness=null,float reveal=0f,float sightScale=1f)
        {
            return Eligible(observer,subject) && Visible(observer,subject,clearSight,brightness,reveal,sightScale,targetHeight);
        }
        internal bool TrackPhoenix(ActorState observer,ActorState bird,Func<Vector2,Vector2,bool> clearSight,
            Func<ActorState,float> brightness,float sightScale)
        {
            if(!PhoenixTarget.IsBird(bird) || !PhoenixTarget.CanAnswer(observer) || observer.level!=bird.level ||
                !Visible(observer,bird,clearSight,brightness,0,sightScale,PhoenixTarget.SightHeight))return false;
            ConfirmAttacker(observer,bird);
            return true;
        }
        internal bool TrackPullAttacker(ActorState observer,ActorState attacker,RoomLayout room,
            Func<ActorState,float> brightness)
        {
            if(!ZombiePull.CanAnswer(observer,attacker) || !room.BoundsAt(observer.Position).Contains(attacker.Position) ||
                !Visible(observer,attacker,(from,to)=>RoomVisibility.Clear(room,from,to),brightness,0,
                    room.TurretSightScale(observer),targetHeight))return false;
            ConfirmAttacker(observer,attacker);
            return true;
        }
        private void ConfirmAttacker(ActorState observer,ActorState attacker)
        {
            observer.target=attacker.id;
            observer.perception.candidate=null;
            observer.perception.exposureSeconds=0;
            Remember(observer.perception,attacker.Position);
        }
        bool Visible(ActorState observer,ActorState subject,Func<Vector2,Vector2,bool> clearSight,
            Func<ActorState,float> brightness,float reveal,float sightScale,float height)
        {
            if(sightScale<=0)return false;
            var start=observer.BodyPosition+Vector2.up*eyeHeight;
            var end=subject.BodyPosition+Vector2.up*height;
            var delta=end-start;float distance=delta.sqrMagnitude;
            // Original Unit.checkVis adds demask after applying the location's visibility multiplier.
            const float movingThreshold=2f*30f/50f;
            float sourceVisibility=Mathf.Abs(subject.vx)<movingThreshold &&
                Mathf.Abs(subject.vy)<movingThreshold?1500f:2000f;
            float bonus=sightDistance*reveal/sourceVisibility;
            float range=sightDistance*sightScale+bonus;
            if(distance>range*range) return false;
            if(weaponHalfAngle>0)
            {
                float angle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
                if(Mathf.Abs(Mathf.DeltaAngle(observer.weaponAngle,angle))>weaponHalfAngle)return false;
            }
            else if(delta.x*observer.facing<0 && distance>closeSquared) return false;
            if(brightness!=null && distance>closeSquared)
            {
                float share=NpcDarkVision.Share(brightness(subject),NpcDarkVision.Carries(subject));
                range=sightDistance*sightScale*share+bonus;
                if(distance>range*range) return false;
            }
            return clearSight(start,end);
        }
        public void Step(ActorState observer,NpcPerceptionMemory memory,IReadOnlyList<ActorState> subjects,
            Func<Vector2,Vector2,bool> clearSight,float seconds,Func<ActorState,float> brightness=null,
            Func<ActorState,float,float> footstepRadius=null,Func<ActorState,float> reveal=null,float sightScale=1f,float observationOffset=0f)
        {
            if(!float.IsFinite(seconds) || seconds<0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if(seconds==0) return;
            memory.remainingSeconds=Math.Max(0,memory.remainingSeconds-seconds);
            if(memory.remainingSeconds==0) memory.hasKnownPosition=false;
            ActorState nearest=null,confirmed=null;float nearestDistance=float.PositiveInfinity;
            ActorState heard=null;float heardDistance=hearingSquared,nearestReveal=0f;
            foreach(var subject in subjects)
            {
                if(NpcPost.Guard(observer) && observer.turretControl==TurretControl.Normal && subject?.id!=observer.target)continue;
                if(footstepRadius!=null && (observer.orders & NpcOrders.IgnoreFootsteps)==0 && Eligible(observer,subject))
                {
                    float soundDistance=(subject.Position-observer.Position).sqrMagnitude;
                    if(soundDistance<heardDistance)
                    {
                        float radius=footstepRadius(subject,soundDistance);
                        if(radius>0f && soundDistance<=radius*radius) {heard=subject;heardDistance=soundDistance;}
                    }
                }
                float subjectReveal=Eligible(observer,subject)?reveal?.Invoke(subject)??0f:0f;
                // UnitHellhound.look detects the player inside 400 px even behind cover.
                // Keep optical visibility separate so this never authorizes a bite through a wall.
                bool scent=tracksScent && Eligible(observer,subject) && subject.player &&
                    (subject.Position-observer.Position).sqrMagnitude<8f*8f;
                if(!scent && !CanSee(observer,subject,clearSight,brightness,subjectReveal,sightScale)) continue;
                if(subject.id==observer.target) confirmed=subject;
                float distance=(subject.Position-observer.Position).sqrMagnitude;
                if(distance<nearestDistance || distance==nearestDistance && string.CompareOrdinal(subject.id,nearest?.id)<0)
                {nearest=subject;nearestDistance=distance;nearestReveal=subjectReveal;}
            }
            if(memory.candidate!=nearest?.id) {memory.candidate=nearest?.id;memory.exposureSeconds=0;}
            if(nearest!=null)
            {
                float exposure=seconds;
                if(nearest.player)exposure*=EquippedArmorProtection.Visibility(nearest);
                if(nearest.progression!=null)
                {
                    var catalog=Remains.Content.ProgressionCatalog.Original;
                    if(observer.factoryEnemy?.ActiveRank()==4)observationOffset+=8;
                    exposure*=catalog.SneakObservationScale(nearest.progression,observer.actorType,nearestReveal,observationOffset);
                    if(nearest.crouched) exposure*=catalog.CrouchedRecognitionMultiplier(nearest.progression);
                }
                memory.exposureSeconds=Math.Min(recognitionSeconds,memory.exposureSeconds+exposure);
                if(memory.exposureSeconds>=recognitionSeconds) confirmed=nearest;
            }
            observer.target=confirmed?.id;
            if(confirmed!=null) Remember(memory,confirmed.Position);
            else if(heard!=null) Remember(memory,heard.Position);
        }
        public bool Hear(ActorState observer,NpcPerceptionMemory memory,string level,Vector2 perceivedPosition)
            =>Listen(observer,memory,level,perceivedPosition)==HearingResult.New;

        // Loud events (budilo) are separate from direct perception and damage.
        public HearingResult ListenToBroadcast(RoomLayout room,ActorState listener,string eventId,string level,Vector2 origin,bool siren,bool laser=false,float? noiseVolume=null)
        {
            if(room.ignoresBroadcast?.Contains(listener.id)==true) return HearingResult.Inaudible;
            if(noiseVolume.HasValue)return SirenPulse.Listen(this,listener,eventId,level,origin,noiseVolume.Value);
            return siren || laser?SirenPulse.Listen(this,listener,eventId,level,origin,laser?1.2f:1.5f):
                Listen(listener,listener.perception,level,origin);
        }

        public HearingResult Listen(ActorState observer,NpcPerceptionMemory memory,string level,Vector2 perceivedPosition,
            float volume=1f,Vector2 uncertainty=default)
        {
            if(observer.down || observer.health<=0 || observer.level!=level || hearingSquared<=0 ||
                !float.IsFinite(volume) || volume<=0 || !float.IsFinite(perceivedPosition.x) || !float.IsFinite(perceivedPosition.y) ||
                (perceivedPosition-observer.Position).sqrMagnitude>hearingSquared*volume*volume)
                return HearingResult.Inaudible;
            if(!string.IsNullOrEmpty(observer.target)) return HearingResult.AlreadyEngaged;
            // Sound supplies a place to investigate, never an identity or current hidden-player coordinates.
            // True only for news: a louder fight just moves the point, as the countdown changes without a publication.
            bool news=!memory.hasKnownPosition;
            Remember(memory,perceivedPosition+uncertainty);return news?HearingResult.New:HearingResult.Updated;
        }
        // UnitTurret.alarma: for this one look the side it faces does not matter; unseen, it still knows where to turn.
        public bool Alarm(ActorState observer,NpcPerceptionMemory memory,ActorState subject,Func<Vector2,Vector2,bool> clearSight)
        {
            if(!Eligible(observer,subject)) return false;
            Remember(memory,subject.Position);
            var start=observer.BodyPosition+Vector2.up*eyeHeight;
            var end=subject.BodyPosition+Vector2.up*targetHeight;
            if((end-start).sqrMagnitude>sightSquared || !clearSight(start,end)) return false;
            observer.target=subject.id;return true;
        }
        private void Remember(NpcPerceptionMemory memory,Vector2 position)
        {
            memory.hasKnownPosition=true;memory.knownX=position.x;memory.knownY=position.y;memory.remainingSeconds=memorySeconds;
        }
        private static bool Eligible(ActorState observer,ActorState subject)=>
            observer!=null && !observer.down && observer.health>0 && subject!=null && subject.id!=observer.id &&
            observer.turretControl!=TurretControl.Offline &&
            (NpcPost.PlayerSide(observer)
                ? NpcPost.HostileNpc(subject) && !ActorPresence.Hidden(subject)
                : subject.player && subject.connected)
            && !subject.down && subject.health>0 && subject.level==observer.level;
    }
}
