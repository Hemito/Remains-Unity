using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // Local presentation only. Audio does not author attacks, inventories or reloads.
    public sealed class GameplayAudio : MonoBehaviour
    {
        [Serializable] private sealed class SoundEntry
        {public string weapon,clip,kind;public float minGain,maxGain;[NonSerialized] public AudioClip audio;}
        [Serializable] private sealed class SoundCatalog {public SoundEntry[] entries;}
        private sealed class Voice
        {
            public AudioSource source;
            public string level;
            public Vector2 position;
            public CombatVoiceTiming timing;
            public bool tail;
            public float gain=1;
            public string fire;
            public ReloadSoundMessage? reload;
        }
        private Voice phoenixBurst;
        private const int MaxFireVoices=8;
        private CoopSession session;
        private LooseItemPickup pickup;
        private ItemPickupAudioCatalog pickupSounds;
        public ItemPickupAudioCatalog ItemContacts=>pickupSounds;
        private WeaponReloadController reload;
        private readonly Dictionary<string,SoundEntry> sounds=new();
        private readonly List<Voice> voices=new();
        private readonly Dictionary<string,Voice> fireVoices=new(StringComparer.Ordinal);
        private readonly List<(FireAudioPoint Point,float Distance)> audibleFires=new();
        private readonly HashSet<string> fireIds=new(StringComparer.Ordinal);
        private FireVisuals fireVisuals;
        private AudioClip fireCrackle,zombieRise,shieldCast,magicBlast;
        private readonly Dictionary<string,float> lastShieldCooldown=new(StringComparer.Ordinal);
        private void Wave(GuardBlastMessage cue)=>PlayContact(magicBlast,cue.level,cue.position,1);
        internal void ObserveShield(ActorState actor,ActorState listener)
        {
            if(actor.shieldCooldown<=0){lastShieldCooldown.Remove(actor.id);return;}
            lastShieldCooldown.TryGetValue(actor.id,out float previous);
            lastShieldCooldown[actor.id]=actor.shieldCooldown;
            if(actor.shieldHealth>0 && actor.shieldCooldown>previous && actor.level==listener.level &&
                !session.Pause.IsPaused(actor.level)) PlayContact(shieldCast,actor.level,actor.Position,1);
        }
        private readonly Dictionary<string,int> heardRises=new(StringComparer.Ordinal);
        internal void ObserveRevival(ActorState actor,ActorState listener)
        {
            if(actor.creature?.revival is not {ticks:<=25} state || listener.level!=actor.level ||
                session.Pause.IsPaused(actor.level) ||
                heardRises.TryGetValue(actor.id,out int sequence) && sequence==state.fallSequence)return;
            heardRises[actor.id]=state.fallSequence;
            PlayContact(zombieRise,actor.level,actor.Position,1);
        }
        public VortexHum Vortex {get;private set;}
        public void ObserveVortex()=>Vortex??=new VortexHum(gameObject,mix);
        public void ApplyVortex(ActorState listener)=>Vortex.Apply(session.World,listener,view.transform.position.x,Volume,session.Pause.IsPaused(listener.level));
        private readonly HashSet<string> seen=new(),missing=new();
        private readonly Queue<string> recent=new();
        // Presentation randomness must not advance a gameplay random sequence.
        private readonly System.Random gainRandom=new();
        private readonly Dictionary<string,AudioClip> reloads=new(StringComparer.Ordinal);
        private ReloadSoundMessage? localReload;
        public int RemoteReloadStarts {get;private set;}
        public int RemoteReloadStops {get;private set;}
        public int LocalShots {get;private set;}
        public int RemoteShots {get;private set;}
        public int ReloadStarts {get;private set;}
        public int MeleeSounds {get;private set;}
        public int ExplosionSounds {get;private set;}
        public int PickupSounds {get;private set;}
        private readonly Dictionary<string,AudioClip> naturalClips=new(StringComparer.Ordinal);
        private AudioMixSettings mix;
        private Camera view;
        public float BaseVolume=>mix.effectsVolume;
        public float Volume {get;set;}
        private bool offlineCapture;
        private RadiationController radiation;
        private AudioSource transmitter;
        internal AudioSource TransmitterSource=>transmitter;
        internal static AudioClip TransmitterClip()
        {
            var unit=ExportedContentCatalog.Load().Require("unit:"+Transmitter.Standing);
            var run=Array.Find(unit.sounds,b=>b.role=="run")??
                throw new InvalidOperationException("Передатчик. В "+unit.key+" отсутствует звук run.");
            return AudioClipSource.Load(AudioClipSource.ExportedPrefix+run.resourceId);
        }

        private void UpdateTransmitter()
        {
            if(transmitter==null)return;
            var listener=session.LocalActor;
            float gain=session.World!=null && listener is {connected:true,down:false} &&
                !session.Pause.IsPaused(listener.level)?radiation.TransmitterGain:0;
            if(gain<=0)
            {
                if(transmitter.isPlaying)transmitter.Stop();
                return;
            }
            transmitter.volume=Mathf.Clamp01(Volume)*gain;
            if(!transmitter.isPlaying)transmitter.Play();
        }
        // The caller must start AudioRenderer before enabling, and disable before stopping it.
        // Ordinary background checks retain their muted output.
        public void SetOfflineCapture(bool enabled)
        {
            offlineCapture=enabled;
            Vortex?.SetMuted(Application.isBatchMode && !enabled);
            if(transmitter!=null)transmitter.mute=Application.isBatchMode && !enabled;
            foreach(var voice in voices)
                if(voice.source!=null) voice.source.mute=Application.isBatchMode && !offlineCapture;
        }
        public void Initialize(CoopSession session,WeaponReloadController reload,Camera camera,RadiationController radiation=null)
        {
            PrepareImpactSurfaces();
            this.session=session;this.reload=reload;
            mix=AudioMixSettings.Load();view=camera;Volume=BaseVolume;
            var asset=GameAssets.Load<TextAsset>("Presentation/combat-audio");
            if(asset==null) throw new InvalidOperationException("Отсутствует Presentation/combat-audio.");
            LoadCatalog(asset.text,sounds,reloads);

            if(camera.GetComponent<AudioListener>()==null) camera.gameObject.AddComponent<AudioListener>();
            session.ReloadAudio.Received+=RemoteReload;
            if(radiation!=null)
            {
                this.radiation=radiation;
                transmitter=gameObject.AddComponent<AudioSource>();
                transmitter.playOnAwake=false;transmitter.loop=true;transmitter.spatialBlend=0;
                transmitter.clip=TransmitterClip();transmitter.mute=Application.isBatchMode && !offlineCapture;
            }
            magicBlast=AudioClipSource.Load("Original/Audio/blast");
            session.GuardBlastReceived+=Wave;
            session.AttackReceived+=Attack;reload.Started+=ReloadStarted;reload.Finished+=ReloadFinished;
        }
#if UNITY_EDITOR
        public static void ValidateCatalog(string json)
            => LoadCatalog(json,new Dictionary<string,SoundEntry>(),new Dictionary<string,AudioClip>());
#endif
        // AllData: no snd.shoot, snd.hit or tipdec on either drop.
        internal static bool SilentDrop(string weapon)=>weapon is CreatureSpells.AcidDrop or CreatureSpells.PinkDrop;

        private static void LoadCatalog(string json,Dictionary<string,SoundEntry> sounds,Dictionary<string,AudioClip> reloads)
        {
            var catalog=JsonUtility.FromJson<SoundCatalog>(json);
            if(catalog?.entries==null) throw new InvalidOperationException("Не заданы записи звуков боя.");
            foreach(var entry in catalog.entries)
            {
                if(entry==null) throw new InvalidOperationException("Пустая запись в Presentation/combat-audio.");
                if(string.IsNullOrWhiteSpace(entry.weapon) || string.IsNullOrWhiteSpace(entry.clip) || entry.kind is not ("shot" or "melee" or "explosion" or "reload") ||
                    !float.IsFinite(entry.minGain) || !float.IsFinite(entry.maxGain) || entry.minGain<=0 || entry.maxGain<entry.minGain || entry.maxGain>1)
                    throw new InvalidOperationException($"Некорректная звуковая привязка: weapon={entry.weapon}, clip={entry.clip}, kind={entry.kind}.");
                // A Resources key under Original/Audio, or an original sound of the content package (AudioClipSource).
                try
                {
                    entry.audio=entry.clip.StartsWith(AudioClipSource.ExportedPrefix,StringComparison.Ordinal)?AudioClipSource.Load(entry.clip):Load(entry.clip);
                }
                catch(InvalidOperationException error)
                {
                    throw new InvalidOperationException($"Ошибка звука боя: weapon={entry.weapon}, kind={entry.kind}, clip={entry.clip}. {error.Message}",error);
                }
                // A weapon has one attack sound and at most one reload sound.
                if(entry.kind=="reload") reloads.Add(entry.weapon,entry.audio);
                else sounds.Add(entry.weapon,entry);
            }
        }

        private static AudioClip Load(string key)
        {
            var clip=GameAssets.Load<AudioClip>("Original/Audio/"+key);
            if(clip==null || clip.samples<=0) throw new InvalidOperationException("Отсутствует или пуст звук Original/Audio/"+key);
            return clip;
        }
        public void ObservePickups(LooseItemPickup source)
        {
            if(pickup!=null)throw new InvalidOperationException("Звук подбора уже подключён.");
            pickup=source??throw new ArgumentNullException(nameof(source));
            pickupSounds=ItemPickupAudioCatalog.Load();pickup.Confirmed+=PickupConfirmed;
        }
        private void PickupConfirmed(string definition,string transaction)
        {
            var actor=session.LocalActor;if(actor==null)return;
            if(!pickupSounds.TryGet(definition,out var clip,out string reason))
            {
                if(missing.Add("pickup:"+definition))Debug.LogWarning($"Звук подбора пропущен: item={definition}, transaction={transaction}, actor={actor.id}; {reason}",this);
                return;
            }
            if(PlayContact(clip,actor.level,actor.BodyPosition,1))PickupSounds++;
        }
        public const float AudibleRadius=25f;
        private const float FullVolumeRadius=2f;
        public static float Attenuation(float distance)=>
            Mathf.Clamp01(1-Mathf.Max(0,distance-FullVolumeRadius)/(AudibleRadius-FullVolumeRadius));
        public void ObserveFire(FireVisuals source)
        {
            if(fireVisuals!=null) throw new InvalidOperationException("Звук горения уже подключён.");
            zombieRise=AudioClipSource.Load(ZombieRevival.Sound);
            shieldCast=AudioClipSource.Load("Original/Audio/mshit");
            fireCrackle=FireLoopAudio.Create();
            fireVisuals=source??throw new ArgumentNullException(nameof(source));
            fireVisuals.AudioFrame+=UpdateFireVoices;
        }

        private void UpdateFireVoices(IReadOnlyList<FireAudioPoint> points)
        {
            if(points.Count==0 && fireVoices.Count==0) return;
            var listener=session.LocalActor;
            audibleFires.Clear();fireIds.Clear();
            if(listener!=null)
            {
                var origin=listener.BodyPosition;
                foreach(var point in points)
                {
                    if(point.Level!=listener.level || point.Gain<=0 && !fireVoices.ContainsKey(point.Id)) continue;
                    float distance=Vector2.Distance(origin,point.Position);
                    if(Attenuation(distance)>0 && fireIds.Add(point.Id)) audibleFires.Add((point,distance));
                }
            }
            if(audibleFires.Count>MaxFireVoices) audibleFires.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
            int count=Mathf.Min(audibleFires.Count,MaxFireVoices);
            fireIds.Clear();
            for(int i=0;i<count;i++) fireIds.Add(audibleFires[i].Point.Id);
            for(int i=voices.Count-1;i>=0;i--)
            {
                var voice=voices[i];
                if(voice.fire!=null && (!fireIds.Contains(voice.fire) || voice.level!=listener?.level)) RemoveVoice(i);
            }
            for(int i=0;i<count;i++)
            {
                var point=audibleFires[i].Point;
                if(!fireVoices.TryGetValue(point.Id,out var voice))
                {
                    voice=Play(fireCrackle,point.Level,point.Position,point.Gain,point.Id);
                    if(voice!=null) fireVoices.Add(point.Id,voice);
                }
                else {voice.position=point.Position;voice.gain=point.Gain;}
            }
        }

        public event Action<string,Vector2> ObjectContact;
        private readonly Dictionary<string,string> impactSurfaces=new(StringComparer.Ordinal);
        private void PrepareImpactSurfaces()
        {
            foreach(var form in FactoryCatalogAsset.Load().Definitions.Items.Values)
            {
                if(form.Kind is not (Remains.RoomFormat.RoomDefinitionKind.Solid or Remains.RoomFormat.RoomDefinitionKind.Platform or Remains.RoomFormat.RoomDefinitionKind.Stairs))continue;
                string group=form.MainTexture switch
                {
                    "texture:tWood" or "texture:tWoodBeam"=>"door:wood",
                    "texture:tRoof"=>"door:metal",
                    "texture:tStones" or "texture:tBrick2"=>"Hub/concrete",
                    _=>form.MovementSound switch {"metal"=>"door:metal","normal"=>"Hub/concrete",_=>null}
                };
                if(group==null){Debug.LogWarning($"Не задан материал контакта для {form.Id}, текстура {form.MainTexture}.",this);continue;}
                impactSurfaces[form.Id]=group;
                if(!string.IsNullOrEmpty(form.MainTexture))impactSurfaces[form.MainTexture]=group;
            }
        }
        internal string ContactSurface(string id)=>id!=null && impactSurfaces.TryGetValue(id,out var group)?group:id;
        internal bool PlayObjectContact(AudioClip clip,string level,Vector2 position,float gain)
        {
            if(session.LocalActor?.level!=level || session.Pause.IsPaused(level))return false;
            ObjectContact?.Invoke(level,position);
            return PlayContact(clip,level,position,gain);
        }
        public bool PlayContact(AudioClip clip,string level,Vector2 position,float gain)
        {
            if(session.LocalActor?.level!=level || session.Pause.IsPaused(level) ||
                Attenuation(Vector2.Distance(position,session.LocalActor.BodyPosition))<=0) return false;
            return Play(clip,level,position,gain)!=null;
        }
        internal int ReclaimedTails {get;private set;}
        internal int RejectedVoices {get;private set;}
        private AudioSource StartChannel(AudioClip clip,string level,double now,Vector2 listener)
        {
            if(voices.Count<CombatVoiceTiming.Limit)
            {
                var created=new GameObject("Звук "+clip.name).AddComponent<AudioSource>();
                created.transform.SetParent(transform,false);
                created.playOnAwake=false;created.spatialBlend=0;
                return created;
            }
            int index=-1;
            double lowest=double.PositiveInfinity;
            for(int i=0;i<voices.Count;i++)
            {
                var voice=voices[i];
                double cost=voice.timing.Cost(now,voice.gain*Attenuation(Vector2.Distance(voice.position,listener)));
                if(cost>=lowest)continue;
                lowest=cost;index=i;
                if(cost<0)break;
            }
            if(index<0)
            {
                RejectedVoices++;
                Debug.LogWarning($"Превышен лимит {CombatVoiceTiming.Limit} звуков: clip={clip.name}, level={level}, нет завершённых записей или затихающих выстрелов.",this);
                return null;
            }
            if(lowest>=0)ReclaimedTails++;
            var source=DetachVoice(index);
            source.name="Звук "+clip.name;
            return source;
        }
        private Voice Play(AudioClip clip,string level,Vector2 position,float gain=1,string fire=null,bool shot=false)
        {
            double now=Time.unscaledTimeAsDouble;
            var listener=session.LocalActor.BodyPosition;
            var source=StartChannel(clip,level,now,listener);
            if(source==null)return null;
            source.priority=CombatVoiceTiming.NormalPriority;
            source.clip=clip;
            source.loop=fire!=null;
            // Background verification must not make sound on the user's desktop.
            source.mute=Application.isBatchMode && !offlineCapture;
            source.volume=Mathf.Clamp01(Volume)*gain*Attenuation(Vector2.Distance(position,listener));
            source.panStereo=mix.Pan(position.x,view.transform.position.x);
            var voice=new Voice {source=source,level=level,position=position,gain=gain,fire=fire,
                timing=new CombatVoiceTiming(now,source.loop?double.PositiveInfinity:clip.length,shot,session.Pause.IsPaused(level))};
            voices.Add(voice);
            source.Play();
            if(voice.timing.Paused)source.Pause();
            return voice;
        }
        private void Attack(AttackEvent attack)
        {
            if(session.LocalActor?.level!=attack.level) return;
            if(NpcNaturalAttack.IsNatural(attack))
            {
                var voices=ActorTypes.Get(attack.naturalAttackType).attackSounds;
                if(voices is {Length:>0})
                {
                    if(!seen.Add(attack.id)) return;
                    recent.Enqueue(attack.id);if(recent.Count>512) seen.Remove(recent.Dequeue());
                    string voice=voices[gainRandom.Next(voices.Length)];
                    if(!naturalClips.TryGetValue(voice,out var naturalClip)) naturalClips.Add(voice,naturalClip=AudioClipSource.Load(voice));
                    if(Play(naturalClip,attack.level,attack.Origin,1)!=null) MeleeSounds++;
                    return;
                }
                if(missing.Add("natural:"+attack.naturalAttackType))
                    Debug.LogWarning($"Звук естественной атаки пока не настроен: type={attack.naturalAttackType}, actor={attack.attacker}, attack={attack.id}. Оружейный звук не подставляется; см. CRAWLER_SPEC.md.",this);
                return;
            }
            // UnitSlime.control fires ceiling drips without a launch sound.
            if(SilentDrop(attack.weapon))return;
            // These innate projectiles have only an impact sound in 1.04.
            if(BloatCombat.IsShot(attack.weapon) || attack.weapon==ZombieBrain.Pink || GasPulse.Repeated(attack) || attack.weapon=="weapon:alipsy2:grade:0")return;
            if(attack.volley!=null) return;   // a volley sounds once, with its first pellet
            if(!sounds.TryGetValue(attack.weapon,out var entry))
            {if(missing.Add(attack.weapon)) Debug.LogWarning($"Нет звука атаки: weapon={attack.weapon}, attack={attack.id}.",this);return;}
            if(!seen.Add(attack.id)) return;
            recent.Enqueue(attack.id);if(recent.Count>512) seen.Remove(recent.Dequeue());
            // A one-shot outside hearing range must not consume the voice budget.
            // Remember its ID first so a late duplicate cannot sound after approaching.
            if(Attenuation(Vector2.Distance(attack.Origin,session.LocalActor.BodyPosition))<=0) return;
            float gain=Mathf.Lerp(entry.minGain,entry.maxGain,(float)gainRandom.NextDouble());
            // A flame burst uses one continuous recording, even at 15 projectiles per second.
            bool phoenix=attack.weapon==PhoenixFlame.Weapon;
            if(phoenix && phoenixBurst!=null && phoenixBurst.level==attack.level)
            {
                phoenixBurst.position=attack.Origin;
                return;
            }
            var attackVoice=Play(entry.audio,attack.level,attack.Origin,gain,shot:entry.kind=="shot" && !phoenix);
            if(attackVoice==null)return;
            if(phoenix)phoenixBurst=attackVoice;
            if(entry.kind=="melee") MeleeSounds++;
            else if(entry.kind=="explosion") ExplosionSounds++;
            else if(attack.attacker==session.LocalActorId) LocalShots++;else RemoteShots++;
        }
        private void ReloadStarted(ActorState actor,string weapon)
        {
            ReloadFinished();
            var message=new ReloadSoundMessage {actor=actor.id,token=Guid.NewGuid().ToString("N"),weapon=weapon,
                weaponItem=actor.equippedWeaponItem,selectionRevision=actor.weaponSelectionRevision,
                level=actor.level,generation=actor.generation,lifecycle=actor.lifecycleSequence,started=true};
            localReload=message;session.ReloadAudio.Send(message);
            if(PlayReload(message,actor)) ReloadStarts++;
        }
        internal bool PlayNpcReload(ActorState actor)
        {
            if(!reloads.TryGetValue(actor.weapon,out var clip))
            {Debug.LogWarning($"Нет звука перезарядки NPC {actor.id}, оружие {actor.weapon}, действие {actor.attackId}.",this);return false;}
            return session.LocalActor?.level==actor.level && Play(clip,actor.level,actor.BodyPosition)!=null;
        }
        private bool PlayReload(ReloadSoundMessage message,ActorState actor)
        {
            if(message.weapon==null || !reloads.TryGetValue(message.weapon,out var reloadClip))
            {Debug.LogWarning($"Нет звука перезарядки: actor={message.actor}, weapon={message.weapon}.",this);return false;}
            if(actor==null || session.LocalActor?.level!=message.level || actor.down || !actor.connected ||
                !SessionReloadAudio.Matches(actor,message)) return false;
            var voice=Play(reloadClip,message.level,actor.BodyPosition);
            if(voice==null) return false;
            voice.reload=message;return true;
        }
        private void ReloadFinished()
        {
            if(!localReload.HasValue) return;
            var message=localReload.Value;message.started=false;session.ReloadAudio.Send(message);
            StopReload(message.actor,message.token);localReload=null;
        }
        private void RemoteReload(ReloadSoundMessage message)
        {
            if(!message.started)
            {StopReload(message.actor,message.token);RemoteReloadStops++;return;}
            StopReload(message.actor,null);
            if(PlayReload(message,session.World?.Find(message.actor))) RemoteReloadStarts++;
        }
        private void StopReload(string actor,string token)
        {
            for(int i=voices.Count-1;i>=0;i--)
                if(voices[i].reload is ReloadSoundMessage message && message.actor==actor && (token==null || message.token==token))
                    RemoveVoice(i);
        }
        private void RemoveVoice(int index)=>Destroy(DetachVoice(index).gameObject);
        private AudioSource DetachVoice(int index)
        {
            var voice=voices[index];
            if(voice==phoenixBurst)phoenixBurst=null;
            if(voice.fire!=null) fireVoices.Remove(voice.fire);
            voice.source.Stop();voices.RemoveAt(index);return voice.source;
        }
        private void Update()
        {
            using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("GameplayAudio.Update");
            UpdateTransmitter();
            if(voices.Count==0)return;
            double now=Time.unscaledTimeAsDouble;
            var listener=session.LocalActor;
            var ear=listener?.BodyPosition??default;
            for(int i=voices.Count-1;i>=0;i--)
            {
                var voice=voices[i];
                bool invalidReload=false;
                if(voice.reload is ReloadSoundMessage message)
                {
                    var actor=session.World?.Find(message.actor);
                    invalidReload=actor==null || actor.down || !actor.connected || !SessionReloadAudio.Matches(actor,message);
                    if(!invalidReload) voice.position=actor.BodyPosition;
                }
                if(listener==null || listener.level!=voice.level || voice.timing.Finished(now) || invalidReload)
                {RemoveVoice(i);continue;}
                bool pause=session.Pause.IsPaused(voice.level);
                if(pause!=voice.timing.Paused)
                {
                    if(pause)voice.source.Pause();else voice.source.UnPause();
                    voice.timing.Pause(now,pause);
                }
                if(!voice.tail && voice.timing.Tail(now))
                {
                    voice.tail=true;
                    voice.source.priority=CombatVoiceTiming.TailPriority;
                }
                voice.source.volume=Mathf.Clamp01(Volume)*voice.gain*Attenuation(Vector2.Distance(voice.position,ear));
                voice.source.panStereo=mix.Pan(voice.position.x,view.transform.position.x);
            }
        }
        private void OnDestroy()
        {
            Vortex?.Stop();
            if(transmitter!=null)transmitter.Stop();
            if(fireVisuals!=null) fireVisuals.AudioFrame-=UpdateFireVoices;
            if(pickup!=null)pickup.Confirmed-=PickupConfirmed;
            if(session!=null) {session.GuardBlastReceived-=Wave;session.AttackReceived-=Attack;session.ReloadAudio.Received-=RemoteReload;}
            if(reload!=null) {reload.Started-=ReloadStarted;reload.Finished-=ReloadFinished;}
        }
    }
}
