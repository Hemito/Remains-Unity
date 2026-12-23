using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;
using Remains.Content;

namespace Remains.Presentation
{
    public sealed class MovementAudio : MonoBehaviour
    {
        [Serializable] public sealed class SoundBank {public string id;public string[] clips;}
        [Serializable] public sealed class Settings
        {
            public float teleportDistance,volume,landingGain,ladderGain;
            public MovementBeatPattern[] rhythms;
            public string[] quietPoses;
            public int landingLayers;
            public string[] actorTypes;
            public SoundBank[] banks;
        }
        private sealed class Track
        {
            public readonly MotionContacts contacts=new();
            public readonly MovementRhythm rhythm=new();
            public ActorState actor;
            public int sample;
        }
        private CoopSession session;
        private ActorFrameIndex frames;
        private readonly List<ActorState> nearby=new();
        private string world,branch,level,listenerId;
        public int CandidateCount=>nearby.Count;
        private SimulationGeometry geometry;
        private GameplayAudio audio;
        private Settings settings;
        private readonly Dictionary<string,Track> tracks=new();
        private readonly Dictionary<string,AudioClip[]> banks=new();
        private readonly Dictionary<string,MovementBeatPattern> rhythms=new();
        private readonly HashSet<string> quietPoses=new();
        private readonly HashSet<string> types=new(),missing=new(),active=new();
        private readonly List<string> removed=new();
        private readonly List<Track> audibleActors=new();
        public int LocalContacts {get;private set;}
        public int RemoteContacts {get;private set;}
        public int Landings {get;private set;}
        public int LandingVoices {get;private set;}
        public int LadderContacts {get;private set;}

        public void Initialize(CoopSession session,SimulationGeometry geometry,GameplayAudio audio,ActorFrameIndex actors)
        {
            frames=actors??throw new ArgumentNullException(nameof(actors));
            this.session=session;this.geometry=geometry;this.audio=audio;
            var asset=GameAssets.Load<TextAsset>("Presentation/movement-audio");
            if(asset==null) throw new InvalidOperationException("Нет настроек Presentation/movement-audio.");
            settings=JsonUtility.FromJson<Settings>(asset.text);
            if(settings.teleportDistance<=0 || settings.rhythms==null || settings.quietPoses==null ||
                settings.volume<=0 || settings.volume>1 || settings.landingGain<=0 || settings.ladderGain<=0 || settings.landingLayers<1 || settings.landingLayers>8 || settings.banks==null || settings.actorTypes==null)
                throw new InvalidOperationException("Некорректные настройки звуков движения.");
            foreach(var rhythm in settings.rhythms) {rhythm.Validate();rhythms.Add(rhythm.pose,rhythm);}
            foreach(string pose in settings.quietPoses)
                if(string.IsNullOrWhiteSpace(pose) || rhythms.ContainsKey(pose) || !quietPoses.Add(pose))
                    throw new InvalidOperationException("Некорректная тихая поза звука движения: "+pose);
            foreach(string type in settings.actorTypes) types.Add(type);
            foreach(var bank in settings.banks)
            {
                if(bank.clips==null || bank.clips.Length==0) throw new InvalidOperationException("Пустой набор шагов: "+bank.id);
                var clips=new AudioClip[bank.clips.Length];
                for(int i=0;i<clips.Length;i++)
                {
                    clips[i]=GameAssets.Load<AudioClip>(bank.clips[i]);
                    if(clips[i]==null || clips[i].samples<=0) throw new InvalidOperationException("Нет записи шагов: "+bank.clips[i]);
                }
                banks.Add(bank.id,clips);
            }
            session.Changed+=Reconcile;
            Reconcile();
        }
        private void Reconcile()
        {
            var listener=session.LocalActor;
            if(world==session.World?.worldId && branch==session.World?.branchId &&
                level==listener?.level && listenerId==listener?.id)return;
            world=session.World?.worldId;branch=session.World?.branchId;
            level=listener?.level;listenerId=listener?.id;
            tracks.Clear();nearby.Clear();audibleActors.Clear();
        }
        private void SelectTracks(ActorState listener)
        {
            active.Clear();audibleActors.Clear();
            // Keep a full movement discontinuity margin for hoof offsets and sampling before entry.
            frames.CollectInCells(listener.level,listener.BodyPosition,GameplayAudio.AudibleRadius+settings.teleportDistance,nearby);
            foreach(var actor in nearby)
            {
                if(actor.level!=listener.level || !types.Contains(actor.actorType))continue;
                active.Add(actor.id);
                if(!tracks.TryGetValue(actor.id,out var track)) tracks.Add(actor.id,track=new Track());
                track.actor=actor;audibleActors.Add(track);
            }
            removed.Clear();
            foreach(string id in tracks.Keys) if(!active.Contains(id)) removed.Add(id);
            foreach(string id in removed) tracks.Remove(id);
        }
        private void LateUpdate()
        {
            using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("MovementAudio.LateUpdate");
            var listener=session.LocalActor;if(listener==null) return;
            SelectTracks(listener);
            var room=geometry.Get(listener.level);
            bool paused=session.Pause.IsPaused(listener.level);
            foreach(var track in audibleActors)
            {
                var actor=track.actor;
                if(actor.level!=listener.level) continue;
                var support=ActorBodySupport.Sample(actor);
                // Motion history keeps the conservative movement anchor; drawing
                // bob/foot fit cannot manufacture a physical landing or teleport.
                bool grounded=support.IsBound?(support.HasFootProfile?support.HasContact:support.Grounded):
                    ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position);
                var contact=track.contacts.Sample(actor.Position,actor.level,actor.generation,grounded,actor.climbing,
                    paused || ActorSessionRules.IsPassive(actor),float.PositiveInfinity,float.PositiveInfinity,settings.teleportDistance);
                rhythms.TryGetValue(actor.pose,out var rhythm);
                if(rhythm==null && !quietPoses.Contains(actor.pose) && missing.Add("pose:"+actor.pose))
                    Debug.LogWarning($"Нет ритма или явной тихой позы: actor={actor.id}, pose={actor.pose}, level={actor.level}. Шаги пропущены.",this);
                int beats=track.rhythm.Sample(actor,rhythm,grounded,paused || ActorSessionRules.IsPassive(actor),settings.teleportDistance);
                if(contact!=MotionContact.Landing && beats>0) contact=actor.climbing?MotionContact.Ladder:MotionContact.Step;
                if(contact==MotionContact.None || RatForm.Active(actor)) continue;
                string bank=contact==MotionContact.Ladder?"ladder":support.IsBound?support.MovementSound:
                    SurfaceContactSound.Resolve(room,Anatomy.Movement(actor),actor.Position);
                if(string.IsNullOrEmpty(bank) || !banks.TryGetValue(bank,out var clips))
                {
                    if(missing.Add(room.id+":"+bank)) Debug.LogWarning($"Нет звуков поверхности: room={room.id}, bank={bank}, actor={actor.id}.",this);
                    continue;
                }
                float gain=settings.volume*(contact==MotionContact.Landing?settings.landingGain:contact==MotionContact.Ladder?settings.ladderGain:1);
                int layers=contact==MotionContact.Landing?settings.landingLayers:beats;
                var voicePosition=support.HasContact?support.ContactPoint:support.BodyPosition;
                int played=0;
                for(int layer=0;layer<layers;layer++)
                    if(audio.PlayContact(clips[track.sample++%clips.Length],actor.level,voicePosition,gain)) played++;
                if(played==0) continue;
                if(actor.id==listener.id) LocalContacts++;else RemoteContacts++;
                if(contact==MotionContact.Landing) {Landings++;LandingVoices+=played;}
                if(contact==MotionContact.Ladder) LadderContacts++;
            }
        }
        private void OnDestroy() {if(session!=null) session.Changed-=Reconcile;}
    }
}
