using System.Collections.Generic;
using System.Collections;
using System.IO;
using kcp2k;
using Mirror;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Persistence;
using Remains.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using Remains.Content;
using Remains.Diagnostics;

namespace Remains.Runtime
{
    public sealed class PrototypeRuntime : MonoBehaviour
    {
        private readonly HornLightSources hornLights=new();
        private QuickControls quickControls;
        private readonly FlashlightLightSources flashlights=new();
        private readonly BouncingLightSources throwableLights=new();
        private readonly List<WorldLightEmission> worldLightEmissions=new();
        public CoopSession Session { get; private set; }
        public CombatController Combat { get; private set; }
        public ItemShortcutActions ItemActions {get;private set;}
        private readonly ContainerPointerIndex pointerContainers=new();
        private readonly DoorPointerIndex pointerDoors=new();
        private readonly BodyTopSources bodyTops=new();
        public InteractionFocus InteractionFocus {get;}=new();
        public LooseItemPickup Pickup {get;private set;}
        public MechanismInteraction MechanismInteraction {get;private set;}
        public PlatformSimulation Platforms {get;private set;}
        private readonly PassengerMotionRegistry passengers=new();
        private readonly PhoenixFollower phoenixFollower=new();
        public HeldItemVisuals HeldItems {get;private set;}
        private Vector2? lastGameplayAim;
        private readonly PsychicCommands psychicCommands=new(new System.Random());
        private string pendingLockTool;
        private readonly PaintBrush paintBrush=new();
        private readonly WallPaintView wallPaint=new();
        private InteractionAttempt pendingLockContext;
        public LaunchOptions Options { get; private set; }
        public RevivalController Revival { get; private set; }
        public InteractionAdapter Interactions { get; private set; }
        public GrenadeController Grenades { get; private set; }
        public TelekinesisController Telekinesis { get; private set; }
        public SimulationGeometry Geometry { get; private set; }
        public GameplayAudio Audio {get;private set;}
        public GrenadeImpactAudio GrenadeAudio {get;private set;}
        public ProjectileAudio ImpactAudio {get;private set;}
        public MeleeImpactAudio MeleeAudio {get;private set;}
        public AreaMusic Music {get;private set;}
        public MovementAudio MovementAudio {get;private set;}
        public PropContactAudio PropAudio {get;private set;}
        public ContainerOpenAudio ContainerAudio {get;private set;}
        public HealingItemAudio HealingAudio {get;private set;}
        internal TransmitterEffects TransmitterVisuals {get;private set;}
        public ActorDeathAudio DeathAudio {get;private set;}
        public ExplosionEffects Explosions {get;private set;}
        private BossBreakupEffects bossBreakup;
        internal UltraCues UltraSignals {get;private set;}
        internal int MchaviSounds=>bossBreakup.MchaviSounds;
        internal int AlicornSounds=>bossBreakup.AlicornSounds;
        public AudioPreferences AudioPreferences {get;private set;}
        public InputPreferences InputPreferences {get;private set;}
        public DoorVisuals DoorVisuals {get;private set;}
        public MineVisuals MineVisuals {get;private set;}
        public HazardVisuals HazardVisuals {get;private set;}
        private float musicMixVolume;
        public DamageFeedback DamageFeedback {get;private set;}
        public NaturalHitEffects NaturalHits {get;private set;}
        public DamageNumbers DamageNumbers {get;private set;}
        public System.Func<PlayerCommand> CommandSource { get; set; }
        public PrototypeHud Hud => hud;
        private IRoomLighting ActiveLevelLighting {get;set;}
        public RoomLighting ActiveRoomLighting=>ActiveLevelLighting as RoomLighting;
        public IRoomLighting CurrentLevelLighting=>ActiveLevelLighting;
        public FactoryLevelView ActiveFactoryLighting=>ActiveLevelLighting as FactoryLevelView;
        public bool LevelPresentationReady=>roomPresentation?.IsReady==true;
        public bool IsLevelPreparing=>roomPresentation?.IsPreparing==true;
        public Camera WorldCamera=>cameraView;
        public long TerrainPairSnaps=>remoteMotion.TerrainPairSnaps;
        private RoomPresentationGate roomPresentation;
        private EntryRoomPreparation entryRoom;
        public RoomLighting EntryPreparationLighting=>entryRoom?.Lighting;
        public RoomLayout EntryPreparationRoom=>entryRoom?.Room;
        public bool EntryRoomPrepared=>entryRoom?.IsPrepared==true;
        public event System.Action<EntryPreparationContext> EntryPresentationPrepared;
        private bool roomFailurePending;
        private bool automaticStartCancelled;
        private MovementController movement;
        private MovementSettings movementSettings;
        private NpcController npcs;
        private readonly RoomQuakes quakes=new();
        private FactorySecurityController factorySecurity;
        private SpikeController spikes;
        public FireController Fires {get;private set;}
        private RadiationController radiation;
        private FreePropSimulation freeProps;
        private readonly Dictionary<string,ActorVisual> visuals = new();
        private readonly Dictionary<string,ActorVisual> activeVisuals=new();
        internal OpponentCaptions Captions {get;private set;}
        private readonly HashSet<string> visibleActors=new();
        private readonly List<string> sleepingVisuals=new(),posesToPublish=new();
        private readonly ActorFrameIndex actorFrames=new();
        private ActorShadowPresentation actorShadows;
        private readonly List<ProjectedLightShadow> projectedFlashShadows=new();
        private readonly PonyMagicActivitySource ponyMagic=new();
        private RemoteActorMotion remoteMotion;
        private readonly ActorActivity actorActivity=new();
        private InteractionVisuals interactionVisuals;
        internal ActorVisual FindActorVisual(string id)=>visuals.TryGetValue(id,out var visual)?visual:null;
        private ActorVisualLayers visualLayers;
        private readonly WorldVisualOrderTable visualOrders=new();
        private readonly TravelPointVisuals travelPointVisuals=new();
        private PrototypeHud hud;
        private HeldPropGlowPresentation heldAppearance;
        private SaveLibraries saveLibraries;
        private Camera cameraView;
        private readonly ReplicationCadence poseCadence=new(.05);
        private readonly WeaponElevation weaponElevation=new();
        private GameObject roomObject;
        private FactoryLevelView suspendedParent;
        private string shownLevel="hub";
        private string shownRoom="base:hub";
        private CameraFollower cameraFollower;
        internal CameraZoom Zoom {get;private set;}
        private readonly RoomAssetCleanup assetCleanup=new();
        private bool quitting;
        private System.IDisposable roomCatalogLease;
        private readonly List<GameObject> ownedObjects=new();
        private GameObject networkObject;
        private bool disposed;
        private string bodyWorld;
        private string hitchLevel;private int hitchProps=-1;   // FrameHitchLog context: rebuilt only on change
        public bool ReleasingUnusedAssets=>assetCleanup.Running;

        private async void Awake()
        {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR && UNITY_STANDALONE
            gameObject.AddComponent<DevelopmentBuildLabel>();
#endif
            Remains.Diagnostics.FrameHitchLog.Install();
            enabled=false;
            if(LocalizationProbe.IsRequested)return;
            try
            {
                Options=LaunchOptions.Parse();
                await ProjectStorage.PrepareAsync(Options);
                if(this==null || disposed)return;
                await Remains.Content.GameLocalization.PrepareAsync();
                if(this==null || disposed)return;
                enabled=true;Initialize();
            }
            catch(System.Exception failure)
            {
                enabled=false;
                Remains.Content.RoomAuthoring.PartitionProbeEnabled=false;
                try {DisposeRuntime();}
                catch(System.Exception cleanup) {Debug.LogError("Не удалось завершить частичную загрузку игры: "+cleanup,this);}
                StartupFailure.Show(failure);
            }
        }

        private void Initialize()
        {
            Remains.Content.RoomAuthoring.PartitionProbeEnabled=Options.Smoke?.StartsWith("training-wall-partition",System.StringComparison.Ordinal)==true;
            if(Options.Smoke=="pony-render-validation")
            {
                enabled=false;
                PonyRenderValidationProbe.Run(Options.Report);
                return;
            }
            if(Options.Smoke=="catalog-lifetime")
            {
                enabled=false;
                gameObject.AddComponent<RoomCatalogLifetimeProbe>().Initialize(Options);
                return;
            }
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                Debug.LogWarning("Player запущен без графического устройства. Свет не выводится; при отсутствии светового поля NPC используют штатное зрение без затемнения.",this);
            TransitionTiming.Enabled=Options.Smoke?.StartsWith("lighting-preparation")==true;
            TransitionTiming.Reset();
            using(TransitionTiming.Measure("runtime.catalog-prepare",GetInstanceID().ToString()))
                roomCatalogLease=RoomCatalogAsset.AcquireRuntime("PrototypeRuntime:"+GetInstanceID());
            Anatomy.Load();
            FootSupportCatalog.Load();
            movementSettings=MovementSettings.Load();
            remoteMotion=new RemoteActorMotion(movementSettings);
            WeaponCatalog.Load();
            CraftingCatalog.Load();
            _=StimulantCatalog.Original;
            Application.runInBackground=true;
            // Vertical sync off (user decision 2026-10-15): the quality level enabled it, which ignored the frame-rate
            // target and turned every frame over one refresh into a doubled frame. A menu setting may enable it later.
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=Options.Smoke==null?60:Options.ProbeFrameRate;
            networkObject=new GameObject("Сетевая сессия");
            networkObject.SetActive(false);
            var transport=TransportSetup.Create(networkObject,Options.Port,Options.NetworkStress,out var backlog);
            Session=networkObject.AddComponent<CoopSession>(); Session.transport=transport;Session.Backlog=backlog;
            backlog.SessionManagesRetry=()=>Session.Handoff.Following;
            Pickup=new LooseItemPickup(Session);
            // Mirror configures headless frame rate during StartClient/StartHost.
            // Apply the requested probe limit after that, including reconnections.
            if(Options.Smoke!=null) Session.ClientReady+=()=>Application.targetFrameRate=Options.ProbeFrameRate;
            Session.ConfigureHostSelfTicks(Options.HostSelfTicks);
            Session.ConfigureRules(WeaponCatalog.Rules);
            Session.UseLobby=Options.Smoke==null || Options.Smoke.StartsWith("lobby") || Options.Smoke.StartsWith("duplicate-lobby") || Options.Smoke.StartsWith("protocol") || Options.Smoke.StartsWith("grenade-resume-"); Session.autoCreatePlayer=false; Session.maxConnections=Options.Capacity;
            Session.DebugTravelAllowed=Options.Smoke!=null && !Options.Smoke.StartsWith("travel-points") && !Options.Smoke.StartsWith("prop-body") && !Options.Smoke.StartsWith("lighting-preparation");
            Session.networkAddress=Options.Address;
            bool characterLibraryProbe=Options.Smoke?.StartsWith("characters")==true;
            bool menuSelection=Options.Role==null && (Options.Smoke==null && Options.SaveDirectory==null ||
                Options.Smoke is "characters" or "characters-menu-resume");
            if(Options.SaveDirectory==null || characterLibraryProbe)
                saveLibraries=new SaveLibraries(characterLibraryProbe?Options.SaveDirectory:ProjectStorage.RootDirectory,Options.Character);
            if(menuSelection && !Options.ExplicitCharacter && saveLibraries?.RememberedCharacter() is string remembered)
                Options.SetSelectedCharacter(remembered);
            Session.CharacterId=Options.Character;
            Session.Saves=saveLibraries?.ForCharacter(Options.Character)??new SaveStore(Options.SaveDirectory);
            if(Options.Smoke!=null && Options.Role=="host" && !string.IsNullOrEmpty(Options.Report))
                gameObject.AddComponent<RecoveryTimingProbe>().Initialize(Session,Options.Report);
            // NetworkManager.Awake must see the final transport, including a test wrapper.
            networkObject.SetActive(true);
            DontDestroyOnLoad(gameObject);
            // Publish the shared order before simulation Changed callbacks can
            // create restored projectile, grenade or actor representations.
            Session.Changed+=RefreshVisualOrders;
            Session.GameplayPreparationFailed+=GameplayPreparationFailed;
            RefreshVisualOrders();
            Geometry=new SimulationGeometry(Session);Session.Mines.Geometry=Geometry.Find;
            Geometry.OcclusionChanged+=RefreshRoomOcclusion;
            Platforms=new PlatformSimulation(Session,Geometry);
            Platforms.TopologyChanged+=ActorBodySupport.InvalidateRoom;
            Session.Changed+=RefreshBodyBindings;
            Geometry.OcclusionChanged+=RefreshBodyGeometry;
            Session.Changed+=RefreshActorFrameIndex;
            Session.PoseReceived+=actorFrames.Observe;
            MechanismInteraction=new MechanismInteraction(Session);
            Combat=new CombatController(Session,Geometry);
            Session.PropImpacts.Configure(Combat.ApplyPhysicalContact);
            DamageFeedback=new DamageFeedback(Session);
            DamageNumbers=CreateOwnedObject("Числа урона").AddComponent<DamageNumbers>();DamageNumbers.Initialize(Session,DamageFeedback);
            NaturalHits=CreateOwnedObject("Частицы попаданий").AddComponent<NaturalHitEffects>();
            NaturalHits.Initialize(Session,DamageFeedback,visualOrders);
            if(Options.Diagnostics || Options.Smoke!=null)
                gameObject.AddComponent<SessionTimingDiagnostics>().Initialize(this);
            Combat.DamageApplied+=DamageFeedback.Publish;
            Revival=new RevivalController(Session,Geometry);
            Interactions=new InteractionAdapter(Session,Geometry.Find);
            Interactions.PropMoved+=pointerContainers.Moved;
            Session.Changed+=RefreshBodySources;
            RefreshBodySources();
            Grenades=new GrenadeController(Session,Interactions,Combat,Geometry);
            Telekinesis=new TelekinesisController(Session,Interactions,Geometry,Grenades);
            freeProps=new FreePropSimulation(Session,Geometry,Interactions,Platforms);
            visualLayers=new ActorVisualLayers(transform,visualOrders);
            interactionVisuals=CreateOwnedObject("Визуальные взаимодействия").AddComponent<InteractionVisuals>();
            interactionVisuals.Initialize(Session,Interactions,Grenades,Geometry,visualLayers,Combat.Reload);
            interactionVisuals.ConfigureActorFrame(actorFrames);
            interactionVisuals.PresentationActor=PresentActor;
            actorShadows=new ActorShadowPresentation(this,transform);
            FireVisuals fireVisuals=null;
            interactionVisuals.ConfigureMuzzleLighting(emissions=>
            {
                if(!LevelPresentationReady || ActiveFactoryLighting?.Light==null) {actorShadows.Clear();return;}
                worldLightEmissions.Clear();
                var lightArea=Session.LocalActor is {} litViewer?(Rect?)cameraFollower.AnimationArea(litViewer):null;
                if(fireVisuals!=null)foreach(var e in fireVisuals.Lights.Emissions)
                    if(!lightArea.HasValue || lightArea.Value.Overlaps(Rect.MinMaxRect(e.Bounds.xMin-e.Reach,e.Bounds.yMin-e.Reach,e.Bounds.xMax+e.Reach,e.Bounds.yMax+e.Reach)))worldLightEmissions.Add(e);
                travelPointVisuals.AppendMapLights(worldLightEmissions,lightArea);
                var lightRoom=Geometry.Get(shownLevel);
                hornLights.Append(activeVisuals,worldLightEmissions,lightArea,lightRoom);
                flashlights.Begin();
                foreach(var pair in activeVisuals)
                {
                    var sourceActor=actorFrames.Find(pair.Key);
                    if(sourceActor!=null && sourceActor.level==shownLevel) flashlights.Append(PresentActor(sourceActor),worldLightEmissions,lightArea,lightRoom);
                }
                flashlights.End();
                throwableLights.Append(Grenades,shownLevel,worldLightEmissions,lightArea);
                Explosions.AppendLights(worldLightEmissions,lightArea);
                using(Remains.Diagnostics.FrameHitchLog.Section("Тени: персонажи")) actorShadows.Present(ActiveFactoryLighting,activeVisuals,interactionVisuals,emissions,interactionVisuals.MuzzleSourceIds,
                    lightArea,worldLightEmissions);
                using(Remains.Diagnostics.FrameHitchLog.Section("Тени: проекции вспышек")) actorShadows.CollectProjectedLightShadows(projectedFlashShadows);
                using(Remains.Diagnostics.FrameHitchLog.Section("Свет: вспышки и тени")) ActiveFactoryLighting.RenderMuzzleFlashes(emissions,projectedFlashShadows,interactionVisuals.MuzzleSourceIds,worldLightEmissions);
                DoorVisuals.PublishPreparedArtwork();

            },(attack,emission)=>
            {
                if(LevelPresentationReady && ActiveFactoryLighting?.Light!=null)
                    using(Remains.Diagnostics.FrameHitchLog.Section("Тени: подготовка вспышки")) actorShadows.PrepareFlash(ActiveFactoryLighting,activeVisuals,interactionVisuals,"flash:"+attack.id,emission,
                        Session.LocalActor is {} viewer?(Rect?)cameraFollower.AnimationArea(viewer):null);
            });
            heldAppearance=CreateOwnedObject("Цвет удерживаемых предметов").AddComponent<HeldPropGlowPresentation>();
            heldAppearance.Initialize(Session,interactionVisuals,ponyMagic);
            HeldItems=CreateOwnedObject("Удерживаемые вещи").AddComponent<HeldItemVisuals>();HeldItems.Initialize(Session,visualLayers);HeldItems.PresentationActor=PresentActor;
            var room=RoomLayout.Load(shownLevel);
            movement=CreateMovement(room);
            npcs=new NpcController(Session,Geometry,Combat) {Quakes=quakes,GrenadeWarnings=Grenades.Warnings};
            Session.Hazards.EventHeard+=HearChime;
            Session.ZombieFlareReceived+=ReceiveFlare;
            Session.ZombieQuakeReceived+=ReceiveQuake;
            factorySecurity=new FactorySecurityController();
            npcs.LevelBrightness=(level,position)=>LevelBrightness.Read(ActiveFactoryLighting,level,position);
            spikes=new SpikeController(Session,Geometry,Combat);
            Fires=new FireController(Session,Geometry,Combat);
            fireVisuals=CreateOwnedObject("Огонь").AddComponent<FireVisuals>();fireVisuals.Initialize(Session,Fires,Grenades,actorFrames);
            radiation=new RadiationController(Session,Combat,Geometry);
            radiation.Reading+=(exposure,ambient)=>hud?.SetPipRadiation(exposure,ambient);
            roomObject=AuthoredRoomVisual.Create(shownLevel,room);
            ActiveLevelLighting=roomObject.GetComponent<IRoomLighting>();
            travelPointVisuals.Bind(roomObject);
            cameraView=CameraFollower.RequireCamera(Camera.main);
            Zoom=Options.Smoke=="characters-zoom"
                ?new CameraZoom(cameraView,75,_=>{}) // isolated comparison, never write player preferences
                :new CameraZoom(cameraView);
            roomPresentation=new RoomPresentationGate(cameraView);roomPresentation.Failed+=RoomPreparationFailed;
            roomPresentation.Bind(ActiveLevelLighting);
            cameraFollower=new CameraFollower(cameraView,room,Zoom);
            Audio=CreateOwnedObject("Звуки игры").AddComponent<GameplayAudio>();Audio.Initialize(Session,Combat.Reload,cameraView,radiation);
            Audio.ObserveFire(fireVisuals);
            Audio.ObserveVortex();
            Audio.ObservePickups(Pickup);
            HealingAudio=CreateOwnedObject("Звуки лечения").AddComponent<HealingItemAudio>();HealingAudio.Initialize(Session.HealingAudio,Audio);
            DeathAudio=CreateOwnedObject("Звуки смерти NPC").AddComponent<ActorDeathAudio>();DeathAudio.Initialize(Session,DamageFeedback,Audio);
            DoorVisuals=CreateOwnedObject("Двери мира").AddComponent<DoorVisuals>();DoorVisuals.Initialize(Session,Audio,visualOrders,DoorArtworkReady);
            NaturalHits.BindContacts(Combat,Geometry,DoorVisuals,interactionVisuals);
            var mechanismVisuals=CreateOwnedObject("Механизмы мира").AddComponent<MechanismVisuals>();mechanismVisuals.Initialize(Session,Platforms,visualOrders,Geometry);
            MineVisuals=CreateOwnedObject("Мины мира").AddComponent<MineVisuals>();MineVisuals.Initialize(Session,Audio,visualOrders,Geometry.Find);
            HazardVisuals=CreateOwnedObject("Ловушки мира").AddComponent<HazardVisuals>();HazardVisuals.Initialize(Session,Audio,visualOrders,Geometry.Find);
            GrenadeAudio=CreateOwnedObject("Звуки отскока гранаты").AddComponent<GrenadeImpactAudio>();GrenadeAudio.Initialize(Session,Grenades,Audio);
            CreateOwnedObject("Счётчик Гейгера").AddComponent<GeigerAudio>().Initialize(Session,()=>radiation.LocalDose,Audio);
            MovementAudio=CreateOwnedObject("Звуки движения").AddComponent<MovementAudio>();MovementAudio.Initialize(Session,Geometry,Audio,actorFrames);
            PropAudio=CreateOwnedObject("Звуки физических объектов").AddComponent<PropContactAudio>();PropAudio.Initialize(Session,Geometry,Audio,ItemLandingAudioCatalog.Shared(Audio.ItemContacts),Interactions);
            ContainerAudio=CreateOwnedObject("Звуки контейнеров").AddComponent<ContainerOpenAudio>();ContainerAudio.Initialize(Audio);
            ImpactAudio=CreateOwnedObject("Звуки попаданий").AddComponent<ProjectileAudio>();ImpactAudio.Initialize(Combat.Projectiles,Audio);
            CreateOwnedObject("Искры Вертушки").AddComponent<VortexSparks>().Initialize(Session,visualOrders);
            CreateOwnedObject("Разрушение ламп").AddComponent<LampBreakEffects>().Initialize(Session,Audio,visualOrders);
            MeleeAudio=CreateOwnedObject("Звуки контактов ближнего оружия").AddComponent<MeleeImpactAudio>();MeleeAudio.Initialize(Combat,Audio);
            CreateOwnedObject("Изображения снарядов").AddComponent<ProjectileVisuals>().Initialize(Session,Combat.Projectiles,visualOrders);
            var impacts=CreateOwnedObject("Попадания лазера").AddComponent<LaserImpactEffects>();
            impacts.Initialize(Session,Combat.Projectiles,visualOrders);
            UltraSignals=new UltraCues(impacts,Audio);
            Session.UltraStateConfirmed+=ObserveUltra;
            CreateOwnedObject("Знаки Мчави").AddComponent<MinistryGlyphEffects>().Initialize(Session,visualOrders);
            Explosions=CreateOwnedObject("Эффекты взрывов").AddComponent<ExplosionEffects>();Explosions.Initialize(Session,visualOrders);
            bossBreakup=new BossBreakupEffects(Audio,Explosions,NaturalHits);
            DeathAudio.DeathObserved+=bossBreakup.PlayDeath;
            TransmitterVisuals=CreateOwnedObject("Волны передатчиков").AddComponent<TransmitterEffects>();
            TransmitterVisuals.Initialize(Session,radiation,DeathAudio,NaturalHits,visualOrders);
            // A type with a death blast (destroyed turrets) shows it where the body is, once per observed death.
            DeathAudio.DeathObserved+=death=>
            {
                float scale=ActorTypes.Get(death.actorType).deathBlastScale;if(scale<=0) return;
                var body=Session.World?.Find(death.actor);
                var at=body!=null?body.BodyPosition+Vector2.up*(Anatomy.Movement(body).height*.5f):new Vector2(death.x,death.y);
                Explosions.PlayCosmetic("death:"+death.actor+":"+death.lifecycleSequence,death.level,at,scale);
            };
            Music=CreateOwnedObject("Музыка локации").AddComponent<AreaMusic>();Music.Initialize(Session);
            if(Application.isBatchMode && Options.Smoke!=null && string.IsNullOrEmpty(Options.SaveDirectory))
                throw new System.InvalidOperationException("Фоновая проверка требует отдельного каталога --save-dir для настроек.");
            string settingsDirectory=Path.Combine(Options.SaveDirectory??ProjectStorage.RootDirectory,"Settings");
            AudioPreferences=new AudioPreferences(Path.Combine(settingsDirectory,"audio.json"));
            InputPreferences=new InputPreferences(Path.Combine(settingsDirectory,"controls.json"));
            if(!AudioPreferences.ApplySavedBuffer(out string dspNotice))Debug.LogWarning(dspNotice);
            musicMixVolume=Music.Volume;AudioPreferences.Changed+=ApplyAudioPreferences;ApplyAudioPreferences();
            PonyVisual.Prepare();
            Session.Changed+=RefreshVisuals;
            Session.SessionStopped+=ReleaseStoppedRoom;
            Application.lowMemory+=LowMemory;
            entryRoom=new EntryRoomPreparation(this,Session,Geometry,BindEntryPresentation);
            entryRoom.Prepared+=context=>EntryPresentationPrepared?.Invoke(context);
            ItemActions=new ItemShortcutActions(Session,EquipWeaponItem);
            quickControls=new QuickControls(Session,ItemActions,InputPreferences,Zoom);
            ItemActions.SelectPaint=item=>
            {
                if(item!=null)
                {
                    pendingLockTool=null;
                    if(hud?.InventoryOpen==true)hud.ToggleInventory();
                }
                paintBrush.Select(Session,item);
            };
            ItemActions.SelectLockTool=item=>
            {
                if(hud?.InventoryOpen!=true)
                {
                    Session.RequestLockTool(item,InteractionFocus.Target);
                    return;
                }
                hud.ToggleInventory();
                pendingLockTool=item;
                pendingLockContext=new InteractionAttempt(Session.World,Session.LocalActor,0,0);
                Session.ShowNotice(CoopSession.LockToolPrompt());
            };
            if (!Application.isBatchMode || Options.Smoke=="characters-delete" || Options.Smoke?.StartsWith("lighting-preparation")==true || (Options.Smoke is "performance-audit" or "seed104-baseline") || Options.Smoke?.StartsWith("characters")==true || Options.Smoke?.StartsWith("prop-body")==true || Options.Smoke?.StartsWith("travel-points")==true || Options.Smoke?.StartsWith("door")==true || Options.Smoke?.Contains("-frames-")==true || Options.Smoke?.Contains("-mismatch-")==true || (Options.Smoke?.StartsWith("pause")==true || Options.Smoke?.StartsWith("body")==true) || Options.Smoke?.Contains("-ffui-")==true || Options.Smoke?.StartsWith("journey")==true || Options.Smoke?.StartsWith("session")==true || Options.Smoke?.StartsWith("container")==true || Options.Smoke=="history" || Options.Smoke=="world-management" || Options.Smoke=="world-library-volume" || Options.Smoke?.StartsWith("lobby")==true || Options.Smoke?.StartsWith("duplicate")==true)
            {
                hud=CreateOwnedObject("Интерфейс").AddComponent<PrototypeHud>(); hud.Initialize(Session,AudioPreferences,cameraView,InputPreferences,Zoom,actorFrames,Music);
                Captions=new OpponentCaptions(CreateOwnedObject(nameof(OpponentCaptions)).transform,ViewerEye);
                DeathAudio.DeathObserved+=death=>
                {
                    if(NamedOpponent.Victory(Session.World,Session.LocalActor,Session.World?.Find(death.actor)) is {} text)
                        hud.ShowMessage(text);
                };
                ExplorationView.Attach(hud,Session,Geometry,cameraView,ExplorationReady,()=>ActiveFactoryLighting,ViewerEye);
                roomPresentation.SetHud(hud);
                hud.VisibleRoom=Geometry.Find;
                hud.LocalActorVisual=()=>Session.LocalActor==null?null:FindActorVisual(Session.LocalActor.id);
                hud.LocalWeaponArtwork=()=>Session.LocalActor==null?null:interactionVisuals.FindWeapon(Session.LocalActor.id)?.Artwork;
                hud.LocalHeldItemArtwork=()=>Session.LocalActor==null?null:HeldItems.Find(Session.LocalActor.id);
                var outlineSources=new InteractionOutlineSources(visualLayers,FindActorVisual,interactionVisuals,DoorVisuals,travelPointVisuals,mechanismVisuals,MineVisuals,HazardVisuals,id=>ActiveFactoryLighting?.Captive(id));
                hud.ConfigureWorldOutline(cameraView,outlineSources.Resolve);
                hud.SelectedInteraction=()=>InteractionFocus.Target;
                hud.ContainerOpened+=ContainerAudio.Play;
                hud.PickupPending=()=>Pickup.Pending;
                hud.BedLabel=(actor,id)=>BedRest.Label(FindBed(actor,id));
                hud.MechanismProgress=MechanismInteraction.ProgressFor;
                hud.MechanismPending=Session.Mechanisms.PendingFor;
                hud.ReloadRemaining=()=>Combat.Reload.Active?Combat.Reload.Remaining:(float?)null;
                hud.ReloadClock=()=>Combat.Reload.Active?Combat.Reload.Clock:null;
                hud.RevivalProgress=()=>Revival.Progress;hud.RevivalPending=()=>Revival.Pending;
                hud.EquipWeaponItem=EquipWeaponItem;
                hud.ConfigureItemActions(ItemActions);
                hud.UseItemShortcut=slot=>ItemActions.Activate(slot,lastGameplayAim,Application.isFocused &&
                    InputPreferences.Current.Held(Keyboard.current,PlayerBinding.Sprint));
                hud.EquipWeapon=weapon=>{if(Session.LocalActor is {down:false}) Combat.Weapon=weapon;};
                bool characterProbe=Options.Smoke?.StartsWith("characters")==true;
                var characterLibrary=saveLibraries?.Characters??new CharacterLibrary(Path.Combine(ProjectStorage.RootDirectory,"Profiles"),Options.SaveDirectory);
                hud.SelectCharacter=name=>
                {
                    if(Session.CharacterSelectionLocked && name!=Session.CharacterId)
                    {hud.ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeRuntime.bcd19764c0327f25", "Персонаж уже выбран для подключения. Сначала выйдите из сессии.", "RemainsUnity/Assets/Remains/Runtime/PrototypeRuntime.cs"));return false;}
                    if(!CharacterName.IsProfileName(name))
                    {if(Options.Smoke==null) hud.ShowCharacterLibrary();else hud.ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeRuntime.aa66132387ca5155", "Имя персонажа: от 1 до 32 букв, цифр, пробелов, дефисов или подчёркиваний.", "RemainsUnity/Assets/Remains/Runtime/PrototypeRuntime.cs"));return false;}
                    if((Options.Smoke==null || characterProbe) && !File.Exists(Path.Combine(characterLibrary.ProfilePath(name),"character.json")))
                    {hud.ShowCharacterLibrary();return false;}
                    if(menuSelection) saveLibraries?.RememberCharacter(name);
                    if(Session.CharacterId==name) return true;
                    Session.CharacterId=name;
                    Options.SetSelectedCharacter(name);
                    Session.Saves=saveLibraries?.ForCharacter(name)??new SaveStore(characterLibrary.ProfilePath(name));
                    Session.CharacterContent.Reset();
                    return true;
                };
                hud.ConfigureCharacters(characterLibrary,Options.Smoke==null && Options.Role==null);
                if(Options.Smoke!=null && Options.Role==null)Session.Access.Select(AccessMode.Lan);
                hud.HostRequested+=Session.Access.StartFromMenu;
                hud.JoinRequested+=address=> { Session.networkAddress=address; Session.StartClient(); };
            }
            if(Options.Smoke?.Contains("-attacker-")==true) Session.ServerReady+=()=>Session.SetFriendlyFireDecision(FriendlyFireDecision.Attacker);
            if (Options.Smoke != null)
            {
                if(Options.Smoke=="runtime-catalog-release") new GameObject("Проверка завершения runtime").AddComponent<RuntimeCatalogReleaseProbe>().Initialize(this);
                else if(Options.Smoke=="characters-guest") gameObject.AddComponent<SelectedWorldGuestProbe>().Initialize(this);
                else if(Options.Smoke=="characters-delete") gameObject.AddComponent<CharacterDeleteProbe>().Initialize(this);
                else if(Options.Smoke is "characters-campaign" or "characters-campaign-host" or "characters-campaign-guest" or "characters-selection" or "characters-zoom" or "characters-copies" or "characters-world-content" or "characters-coop") gameObject.AddComponent<CharacterSelectionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("characters")) gameObject.AddComponent<CharacterMenuProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("audio-settings")) gameObject.AddComponent<AudioSettingsProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("cosmetics")) gameObject.AddComponent<NetworkCosmeticEquipmentProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("appearance")) gameObject.AddComponent<NetworkAppearanceProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("surface-audio")) gameObject.AddComponent<NetworkSurfaceAudioProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("contact-audio")) gameObject.AddComponent<NetworkContactAudioProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("prop-body")) gameObject.AddComponent<NetworkPropBodyProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("ledge-climb")) gameObject.AddComponent<NetworkLedgeClimbProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("fast-box")) gameObject.AddComponent<NetworkFastBoxProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("grid-door")) gameObject.AddComponent<GridDoorLatencyProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("ladder-contact")) gameObject.AddComponent<NetworkLadderContactProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("mechanism")) gameObject.AddComponent<NetworkMechanismProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("warehouse-furniture")) gameObject.AddComponent<FactoryWarehouseFurnitureProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("warehouse-metal-doors")) gameObject.AddComponent<FactoryWarehouseMetalDoorProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("raid-entry-pending-")) gameObject.AddComponent<PendingBodyDamageProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("raid-rejoin-frames-")) gameObject.AddComponent<RaidRejoinLightingProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("raid-entry")) gameObject.AddComponent<RaidEntryReadinessProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("warehouse-reload")) gameObject.AddComponent<WarehouseSaveReloadProbe>().Initialize(this);
                else if((Options.Smoke.StartsWith("warehouse-seam") || Options.Smoke.StartsWith("continuation-seam"))) gameObject.AddComponent<FactoryWarehouseSeamProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("office-furniture")) gameObject.AddComponent<FactoryOfficeFurnitureProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("office-opening")) gameObject.AddComponent<FactoryOfficeOpeningProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("lighting-preparation")) gameObject.AddComponent<RoomLightingPreparationProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("lighting-lifecycle")) gameObject.AddComponent<RoomLightingLifecycleProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("office-recovery")) gameObject.AddComponent<FactoryOfficeRecoveryProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("tool-stand") || Options.Smoke.StartsWith("office-cabinet")) gameObject.AddComponent<NetworkToolStandProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("crawler")) gameObject.AddComponent<NetworkCrawlerProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("creatures-")) gameObject.AddComponent<FactoryCreatureLiveProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("factory-number")) gameObject.AddComponent<FactoryNumberProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("projectile-handoff")) gameObject.AddComponent<NetworkProjectileHandoffProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("factory-room")) gameObject.AddComponent<NetworkFactoryRoomProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("travel-points")) gameObject.AddComponent<NetworkTravelPointProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("raid-reload")) gameObject.AddComponent<NetworkRaidReloadProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("legacy-doors")) gameObject.AddComponent<FactoryLegacyDoorProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("actor-death")) gameObject.AddComponent<NetworkActorDeathAudioProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("door")) gameObject.AddComponent<NetworkDoorProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("training-wall-partition")) gameObject.AddComponent<WallPartitionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("shot-spread")) gameObject.AddComponent<NetworkShotSpreadProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("weapon-reload")) gameObject.AddComponent<NetworkWeaponReloadProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("slope-poses")) gameObject.AddComponent<NetworkSlopePoseProbe>().Initialize(this,interactionVisuals);
                else if(Options.Smoke.StartsWith("held-prop-color")) gameObject.AddComponent<NetworkHeldPropColorProbe>().Initialize(this,interactionVisuals);
                else if(Options.Smoke.StartsWith("training-layers")) gameObject.AddComponent<NetworkTrainingLayerProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("training")) gameObject.AddComponent<NetworkTrainingProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("ladder-body")) gameObject.AddComponent<NetworkLadderBodyProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("obstacle")) gameObject.AddComponent<NetworkObstacleProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("journey")) gameObject.AddComponent<NetworkJourneyProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("lobby")) gameObject.AddComponent<NetworkLobbyProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("pauserestart")) gameObject.AddComponent<NetworkPauseRestartProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("pausegroup")) gameObject.AddComponent<NetworkPauseGroupProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("pause")) gameObject.AddComponent<NetworkPauseProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("rules") || Options.Smoke.StartsWith("pause")) gameObject.AddComponent<NetworkRulesProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("extensions")) gameObject.AddComponent<NetworkExtensionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("duplicate")) gameObject.AddComponent<NetworkDuplicateNameProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("protocol")) gameObject.AddComponent<NetworkProtocolProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("bodyrevival")) gameObject.AddComponent<NetworkBodyRevivalProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("body")) gameObject.AddComponent<NetworkBodyInventoryProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("receipt")) gameObject.AddComponent<NetworkReceiptLossProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("shortcuts") || Options.Smoke.StartsWith("direct-items")) gameObject.AddComponent<NetworkItemShortcutProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("container-window")) gameObject.AddComponent<NetworkContainerWindowProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("container")) gameObject.AddComponent<NetworkContainerProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("npc") && Options.Smoke.Contains("-door-")) gameObject.AddComponent<NetworkNpcDoorProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("npc") && (Options.Smoke.Contains("-workshop-loot-") || Options.Smoke.Contains("-office-loot-"))) gameObject.AddComponent<NetworkWorkshopLootProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("npc") && Options.Smoke.Contains("-ammo-")) gameObject.AddComponent<NetworkNpcAmmunitionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("npc")) gameObject.AddComponent<NetworkNpcProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("freeze")) gameObject.AddComponent<NetworkFreezeProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("telekinesis")) gameObject.AddComponent<NetworkTelekinesisProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("actor-hold")) gameObject.AddComponent<NetworkActorHoldProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("melee-occlusion")) gameObject.AddComponent<NetworkMeleeOcclusionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("melee")) gameObject.AddComponent<NetworkMeleeProbe>().Initialize(this);
                else if(Options.Smoke=="seed104-baseline") gameObject.AddComponent<Seed104CpuBaselineProbe>().Initialize(this);
                else if(Options.Smoke=="performance-audit") gameObject.AddComponent<RuntimePerformanceProbe>().Initialize(this);
                else if(Options.Smoke=="world-library-volume") gameObject.AddComponent<WorldLibraryVolumeProbe>().Initialize(this);
                else if(Options.Smoke=="world-management") gameObject.AddComponent<WorldManagementProbe>().Initialize(this);
                else if(Options.Smoke=="history") gameObject.AddComponent<WorldSelectionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("session")) gameObject.AddComponent<NetworkSessionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("grenade-telekinesis-")) gameObject.AddComponent<NetworkGrenadeTelekinesisProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("grenade")) gameObject.AddComponent<NetworkGrenadeProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("revival")) gameObject.AddComponent<NetworkRevivalProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("weapon-transfer")) gameObject.AddComponent<NetworkWeaponTransferProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("ammo")) gameObject.AddComponent<NetworkAmmunitionProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("movement")) gameObject.AddComponent<NetworkMovementProbe>().Initialize(this);
                else if(Options.Smoke.StartsWith("contracts")) gameObject.AddComponent<NetworkContracts>().Initialize(this);
                else gameObject.AddComponent<NetworkSmoke>().Initialize(this);
                if(Options.Smoke.StartsWith("shot-spread-frames-",System.StringComparison.Ordinal))
                    gameObject.AddComponent<WeaponShotEffectsFrameProbe>().Initialize(this,interactionVisuals);
                if(Options.Smoke.Contains("-backdrop-",System.StringComparison.Ordinal)) gameObject.AddComponent<FactoryBackdropFrameProbe>().Initialize(this);
            }
        }

        private IEnumerator Start()
        {
            if(automaticStartCancelled) yield break;
            if(Options.Smoke?.StartsWith("characters")==true && Options.Smoke!="characters-guest") yield break;
            if(Options.Smoke?.StartsWith("lobby-room-")==true) yield break; // Меню запускает обе стороны.
            LegacyPrototypeFixture.Prepare(this);
            if(saveLibraries!=null && Options.Role!=null)
            {
                var preparation=System.Threading.Tasks.Task.Run(()=>Session.Saves.EnsureWorldLibrary());
                while(!preparation.IsCompleted) {if(automaticStartCancelled) yield break;yield return null;}
                if(preparation.IsFaulted)
                {
                    Debug.LogError("Не удалось подготовить общую библиотеку миров: "+preparation.Exception);
                    Session.ShowNotice(Remains.Content.GameLocalization.UiText("source.PrototypeRuntime.6c5ba557eb51f008", "Не удалось подготовить библиотеку миров. Подключение не начато; подробности — в журнале игры.", "RemainsUnity/Assets/Remains/Runtime/PrototypeRuntime.cs"));
                    yield break;
                }
            }
            if(automaticStartCancelled) yield break;
            if (Options.Role=="host") Session.StartHost();
            else if (Options.Role=="client") Session.StartClient();
        }

        private void RefreshVisualOrders()=>visualOrders.Reconcile(Session.World,Session.LocalActor?.level,Session.LastChangedParts);

        private Vector2 ViewerEye(ActorState actor,RoomLayout room)
        {
            // Animated eyes can cross a wall even when the movement hull is still on this side.
            var body=actor.BodyPosition+Vector2.up*(Anatomy.Movement(actor).height*.5f);
            Vector2 point;
            if(activeVisuals.TryGetValue(actor.id,out var visual) && visual is PonyVisual pony && pony.TryGetEyeCenter(out point))
                return RoomVisibility.Clear(room,body,point)?point:body;
            // Poses without an eye anchor and non-pony actors use the anatomical viewpoint.
            if(Anatomy.TryRegion(actor,"head",out point,out _) && RoomVisibility.Clear(room,body,point))return point;
            return body;
        }

        private bool ExplorationReady()=>Session.LocalActor is {} viewer &&
            cameraFollower.Framed(viewer,Geometry.Find(viewer.level)) && DoorArtworkReady();

        private bool DoorArtworkReady()
        {
            var factory=ActiveFactoryLighting;string level=Session.LocalActor?.level;
            return factory==null || level==null || factory.Room==null || !ReferenceEquals(factory.Room,Geometry.Find(level)) ||
                factory.PresentedDoorRevision==Geometry.OcclusionRevision(level);
        }

        private void RefreshRoomOcclusion(string level,RoomLayout room,long revision)
        {
            if(Session.LocalActor?.level==level && ActiveLevelLighting!=null && ReferenceEquals(ActiveLevelLighting.Room,room))
                using(Remains.Diagnostics.FrameHitchLog.Section("Двери: свет")) ActiveLevelLighting.Synchronize(room,Session.World,revision);
        }

        private void RefreshVisuals()
        {
            using(Remains.Diagnostics.FrameHitchLog.Section("Представления: пассажиры"))
            passengers.Reconcile(Session.World,Session.LocalOwner);
            phoenixFollower.Bind(Session.World,Session.LocalActor?.level);
            if (Session.World==null || Session.LocalActor==null)
            {
                roomPresentation.SetContext(false,null);
                wallPaint.Clear();paintBrush.Reset();
                ReleaseSuspendedParent();
                ActiveLevelLighting?.Release();
                foreach(var visual in visuals.Values) {visual.SetVisible(false);Destroy(visual.gameObject);}
                guardArrivals.Clear();
                Captions?.Clear();
                actorVisualWorld=actorVisualLevel=null;
                visuals.Clear();activeVisuals.Clear();visualLayers.Synchronize(Session.World,Session.LocalActor?.level);travelPointVisuals.Clear();return;
            }
            string definition=WorldRooms.Definition(Session.World,Session.LocalActor.level);
            bool adoptEntry=entryRoom?.HasRoom==true;
            if(adoptEntry || shownLevel!=Session.LocalActor.level || shownRoom!=definition)
            {
                using var transition=TransitionTiming.Measure("runtime.room-transition",Session.LocalActor.level);
                shownLevel=Session.LocalActor.level;shownRoom=definition;
                var room=Geometry.Get(shownLevel);
                using(TransitionTiming.Measure("runtime.release-room",shownLevel))
                {
                    roomPresentation.Bind(null);
                    if(!adoptEntry && ActiveFactoryLighting is {IsReady:true} previous &&
                        previous.Room.id!=shownLevel && WorldFactories.ParentLevel(shownLevel)==previous.Room.id)
                    {
                        ReleaseSuspendedParent();
                        suspendedParent=previous;
                        roomObject.SetActive(false);
                        roomObject=null;ActiveLevelLighting=null;
                    }
                    else ReleaseRoomVisual();
                }
                using(Remains.Diagnostics.FrameHitchLog.Section(adoptEntry?"Переход: подготовленная локация":"Переход: создание локации"))
                {
                    if(!adoptEntry && suspendedParent!=null && ReferenceEquals(suspendedParent.Room,room))
                    {
                        roomObject=suspendedParent.gameObject;
                        roomObject.SetActive(true);
                        suspendedParent.RestoreWindow();
                        suspendedParent=null;
                    }
                    else
                    {
                        if(adoptEntry || suspendedParent!=null && WorldFactories.ParentLevel(shownLevel)!=suspendedParent.Room.id)
                            ReleaseSuspendedParent();
                        roomObject=adoptEntry?entryRoom.Take(Session.World,shownLevel,room):AuthoredRoomVisual.Create(shownLevel,room,Session.World);
                    }
                }
                ActiveLevelLighting=roomObject.GetComponent<IRoomLighting>();
                roomPresentation.Bind(ActiveLevelLighting);
                if(ActiveLevelLighting is FactoryLevelView factory)
                {
                    using(Remains.Diagnostics.FrameHitchLog.Section("Переход: свет двери/лампы")) factory.Synchronize(room,Session.World,Geometry.OcclusionRevision(shownLevel));
                    using(Remains.Diagnostics.FrameHitchLog.Section("Переход: окно света")) factory.Focus(Session.LocalActor.Position);
                    if(!roomObject.TryGetComponent<FactoryLightFocus>(out var focus))
                        throw new System.InvalidOperationException("Нет авторского наблюдателя камеры завода.");
                    focus.Bind(cameraView);
                    factory.CastAudio=Audio;
                }
                movement=CreateMovement(room);
                cameraFollower.Room=room;
            }
            travelPointVisuals.Bind(roomObject);
            travelPointVisuals.RefreshTrial(Session.World,shownLevel);
            var activeRoom=Geometry.Get(Session.LocalActor.level);
            if(ActiveLevelLighting==null) throw new System.InvalidOperationException("Нет света видимой локации: "+Session.LocalActor.level);
            using(Remains.Diagnostics.FrameHitchLog.Section("Представления: свет"))
                ActiveLevelLighting.Synchronize(activeRoom,Session.World,Geometry.OcclusionRevision(Session.LocalActor.level));
            roomPresentation.SetEntryPending(false);
            roomPresentation.SetContext(true,activeRoom);
            wallPaint.Reconcile(Session.World,shownLevel,roomObject,Session.LastChange);
            if(!ReferenceEquals(movement.Room,activeRoom)) movement=CreateMovement(activeRoom);
            cameraFollower.Room=activeRoom;
            using(Remains.Diagnostics.FrameHitchLog.Section("Представления: актёры и удаление"))
            {
            RefreshActorVisuals(Session.World,Session.LocalActor.level,Session.LastChangedParts,adoptEntry || Session.LastChange.Any(WorldChangeKind.Identity),heldAppearance.Colors);
            }
            using(Remains.Diagnostics.FrameHitchLog.Section("Представления: слои"))
            visualLayers.Synchronize(Session.World,Session.LocalActor?.level);
        }
        private void RefreshActorVisuals(WorldState world,string visibleLevel,IReadOnlyCollection<string> changedParts,bool forceFull,HeldPropColorSource colors)
        {
            if(actorVisualWorld!=world.worldId || actorVisualLevel!=visibleLevel){guardArrivals.Clear();Captions?.Clear();}
            bool sparse=actorVisualWorld==world.worldId && actorVisualLevel==visibleLevel &&
                !forceFull && changedParts!=null;
            string visible=visibleLevel;
            if(sparse)
            {
                foreach(string part in changedParts)
                    if(part.StartsWith("actors:",System.StringComparison.Ordinal))
                    {
                        string id=part.Substring(7);
                        RefreshActorVisual(id,world.Find(id),visible);
                    }
            }
            else
            {
                foreach(var actor in world.actors) RefreshActorVisual(actor.id,actor,visible);
                var removed=new List<string>();
                foreach(var pair in visuals)
                {
                    var actor=actorFrames.Find(pair.Key);
                    if(!ActorPresence.IsPresent(actor) || actor.level!=visible) removed.Add(pair.Key);
                }
                foreach(string id in removed) RefreshActorVisual(id,null,visible);
            }
            // A holder's appearance can change an unchanged held target. Keep this shared-source pass
            // independent of sparse actor binding; a wire key is not the complete tint dependency set.
            foreach(var visual in activeVisuals.Values) visual.ApplyHeldAppearance(colors);
            actorVisualWorld=world.worldId;actorVisualLevel=visible;
        }
        private ActorState PresentActor(ActorState actor)
        {
            var shown=Session.SharedHostWorld?remoteMotion.Presentation(actor):actor;
            // sovietStory takes control after arriving in the hall. Preserve the equipped
            // instance and the player's light switch for the return to the village.
            if(Session.World?.campaign?.council is {} visit && visit.phase!=CouncilVisit.Phase.Leaving && visit.Includes(shown))
            {
                var body=shown.SampleBody(out bool contact);
                var guest=shown.PresentationCopy(shown.Position,body,default,shown.poseTime,contact);
                guest.weapon=null;
                guest.heldItemPoseValid=false;
                return guest;
            }
            return TunnelOpening.Protected(Session.World?.campaign,shown)
                ?TunnelOpening.Project(shown,TunnelOpeningView.Tick(Session)):shown;
        }
        private readonly GuardArrivals guardArrivals=new();
        private string actorVisualWorld,actorVisualLevel;
        private void RefreshActorVisual(string id,ActorState actor,string visibleLevel)
        {
            if(guardArrivals.Observe(id,actor,visibleLevel))
                AlicornArrival.Play(actor,transform,Session,visualOrders);
            if(!ActorPresence.IsPresent(actor) || actor.level!=visibleLevel)
            {
                if(visuals.TryGetValue(id,out var removed))
                {
                    removed.SetVisible(false);
                    if(Application.isPlaying) Destroy(removed.gameObject);else DestroyImmediate(removed.gameObject);
                    visuals.Remove(id);activeVisuals.Remove(id);
                }
                return;
            }
            if(visuals.TryGetValue(id,out var previous) && previous.SmallForm!=RatForm.Active(actor))
            {
                previous.SetVisible(false);
                if(Application.isPlaying)Destroy(previous.gameObject);else DestroyImmediate(previous.gameObject);
                visuals.Remove(id);
                activeVisuals.Remove(id);
            }
            if(!visuals.TryGetValue(id,out var visual))
            {
                using(Remains.Diagnostics.FrameHitchLog.Section("Переход: визуал актёров")) visual=ActorVisualFactory.Create(actor);
                visuals.Add(id,visual);visualLayers.Attach(id,visual.transform);
                if(visual is AtlasActorVisual atlas) atlas.ConfigureVisibleArea(actorActivity.InVisibleArea);
            }
            if(visual is PonyVisual pony) pony.ConfigureMagicSource(ponyMagic);
            visual.ConfigurePresentationProjection(PresentActor);
            visual.Bind(actor);
            if(hud!=null && Session.World?.campaign!=null)hud.BossMeter.Observe(actor);
            visual.SetMemoryLayer(ExplorationMemory.LayerForActor(actor,Session.LocalActorId));
            visual.SetVisible(id==Session?.LocalActorId || activeVisuals.ContainsKey(id));
        }

        private void RefreshBodySources()
        {
            pointerDoors.Reconcile(Session.World,Session.LocalActor?.level,Session.LastChange,Session.LastChangedParts);
            pointerContainers.Reconcile(Session.World,Session.LocalActor?.level,Session.LastChange,Session.LastChangedParts);
            bodyTops.Reconcile(Session.World,Session.LastChange,Session.LastChangedParts);
        }

        private void HearChime(Remains.Networking.HazardEventMessage message)
        {
            if((message.kind is Remains.Networking.SessionHazards.Ring or Remains.Networking.SessionHazards.Laser) && Session.World!=null)
                npcs.HearChime(message,actorFrames.Frame);
        }

        private readonly List<ActorState> quakeListeners=new();
        private void ReceiveQuake(ZombieQuakeMessage pulse)
        {
            if(Session.World==null || string.IsNullOrEmpty(Session.LocalOwner))return;
            var bounds=Rect.MinMaxRect(pulse.roomMin.x,pulse.roomMin.y,pulse.roomMax.x,pulse.roomMax.y);
            quakes.Pulse(pulse.level,bounds,pulse.strength);
            if(Session.LocalActor is {} viewer && viewer.level==pulse.level && bounds.Contains(viewer.Position))
            {
                cameraFollower.Pulse(pulse.strength);
                Explosions.PlayQuake(pulse);
            }
            if(npcs.HearingRadius<=0)return;
            actorFrames.CollectInCells(pulse.level,pulse.position,npcs.HearingRadius*ZombieQuake.Volume(pulse.start),quakeListeners);
            npcs.HearQuake(pulse,bounds,quakeListeners);
            quakeListeners.Clear();
        }

        private readonly List<ActorState> flareTargets=new();
        private CreatureCatalog flareCreatures;
        void ObserveUltra(ActorState actor)
        {
            if(Session.LocalActor?.level==actor.level && !Session.Pause.IsPaused(actor.level))
                UltraSignals.Observe(Session.World.worldId,actor);
        }

        private void ReceiveFlare(ZombieFlareMessage pulse)
        {
            if(Session.World==null || string.IsNullOrEmpty(Session.LocalOwner))return;
            actorFrames.CollectInCells(pulse.level,pulse.position,pulse.radius,flareTargets);
            var bounds=Rect.MinMaxRect(pulse.roomMin.x,pulse.roomMin.y,pulse.roomMax.x,pulse.roomMax.y);
            foreach(var body in flareTargets)
            {
                if(body.player || body.owner!=Session.LocalOwner || Session.World.Find(body.id) is not {} target)continue;
                flareCreatures??=CreatureCatalog.Load();
                if(ZombieFlare.Heal(target,Session.LocalOwner,pulse.level,bounds,pulse.position,pulse.radius,pulse.amount,flareCreatures))
                    Session.PublishActor(target);
            }
            flareTargets.Clear();
        }

        private void RefreshActorFrameIndex()
        {
            if(Session.World==null || Session.LastChange.Any(WorldChangeKind.Actors|WorldChangeKind.Identity))
                actorFrames.Reconcile(Session.World,Session.LastChangedParts);
        }

        private void UpdateActorPresentation(string level)
        {
            visibleActors.Clear();sleepingVisuals.Clear();
            Captions?.Begin();
            double now=Captions!=null && LevelPresentationReady && Session.LevelTime.HasLocal(level)
                ?Session.LevelTime.ReadLocal(level):double.NaN;
            for(int i=0;i<actorFrames.Frame.Count;i++)
                if(actorFrames.CurrentAt(i) is {} actor && actor.level==level && visuals.TryGetValue(actor.id,out var view))
                {
                    visibleActors.Add(actor.id);
                    if(!actor.player && actor.perception!=null && actor.perception.speech.Active(now) && actorActivity.InVisibleArea(actor))
                        Captions.Show(actor,Session.LocalActor,Geometry.Get(level));
                    if(!activeVisuals.ContainsKey(actor.id))
                    {
                        view.ApplyHeldAppearance(heldAppearance.Colors);view.SetVisible(true);activeVisuals.Add(actor.id,view);
                    }
                }
            foreach(var pair in activeVisuals)
                if(!visibleActors.Contains(pair.Key))
                {
                    pair.Value.SetVisible(false);interactionVisuals.HideActorWeapon(pair.Key);sleepingVisuals.Add(pair.Key);
                }
            foreach(string id in sleepingVisuals) activeVisuals.Remove(id);
            Captions?.End();
        }
        private void BindEntryPresentation(IRoomLighting lighting,RoomLayout room,bool pending)
        {
            if(roomPresentation==null) return;
            roomPresentation.SetEntryPending(pending);
            roomPresentation.Bind(pending?lighting:ActiveLevelLighting);
            roomPresentation.SetContext(pending,room);
        }

        private MovementController CreateMovement(RoomLayout room)
        {
            var controller=new MovementController(room,movementSettings) {Quakes=quakes};
            controller.ObserveEntrySupport(Session.LocalActor);
            controller.PositionRecovered+=recovered=>
            {
                if(recovered.id==Session.LocalActor?.id) cameraFollower?.ResetMotion();
            };
            return controller;
        }

        private void ApplyAudioPreferences()
        {
            var value=AudioPreferences.Current;
            Audio.Volume=Audio.BaseVolume*value.master*value.effects;
            Music.Volume=musicMixVolume*value.master*value.music;
        }
        // Geometry is prepared on session changes, before actor consumers bind.
        // Per-frame body samples then read only this prepared room and scalar state.
        private void RefreshBodyBindings()
        {
            try
            {
                var world=Session.World;
                if(bodyWorld!=world?.worldId) {ActorBodySupport.Clear();bodyWorld=world?.worldId;}
                if(world==null) return;
                var loaded=new HashSet<string>(Geometry.LoadedLevels,System.StringComparer.Ordinal);
                foreach(var actor in world.actors)
                    if(ActorPresence.IsPresent(actor) && loaded.Contains(actor.level)) ActorBodySupport.Bind(actor,Geometry.Get(actor.level));
                    else ActorBodySupport.Unbind(actor);
            }
            catch(System.Exception failure) {Session.ReportGameplayPreparationFailure(failure);}
        }
        private void RefreshBodyGeometry(string level,RoomLayout changed,long revision)
        {using(Remains.Diagnostics.FrameHitchLog.Section("Двери: опоры тел")) ActorBodySupport.InvalidateRoom(changed);}

        private Vector2? lookPointer;
        private void Update()
        {
            lookPointer=null;
            using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("PrototypeRuntime.Update");
            if(roomFailurePending) {Audio?.Vortex?.Stop();return;}
            using(Remains.Diagnostics.FrameHitchLog.Section("Сохранения: очередь")) Session.PumpSaveWrites();
            if(Session.Handoff.Frozen)return;
            // Server messages handled in NetworkEarlyUpdate may add a level or actor before this simulation step.
            Session.FlushSharedHostChanged();
            using(Remains.Diagnostics.FrameHitchLog.Section("Сессия: шаги служб"))
            {
            Session.Admission.Step();Session.Travel.Step();Session.Lobby.Step();Session.Pause.Step();Session.Deposits.Step();Session.ActorHolds.Step();
            Session.LevelTime.Step(Time.deltaTime);
            // A local reply can arrive before the first animation tick. Keep the paired
            // destination until Bind has consumed it during the room change.
            if(Session.LocalActor?.level==shownLevel &&
                travelPointVisuals.Step(Session.Travel.Pending,LevelPresentationReady,Time.deltaTime,Session.LocalActor,Session.World))
                Session.ShowNotice(GameLocalization.Text("info:checkPoint[0]/n[0]","Контрольная точка",nameof(PrototypeRuntime)));
            Session.PropImpacts.Step();
            Session.Mechanisms.Step();Platforms.Step(Time.deltaTime);
            }
            using(Remains.Diagnostics.FrameHitchLog.Section("Мины")) {Session.Mines.Step(Time.deltaTime);Session.Mines.StepClient();}
            using(Remains.Diagnostics.FrameHitchLog.Section("Ловушки")) {Session.Hazards.Step(Time.deltaTime);Session.Hazards.StepClient();}
            var actor=Session.LocalActor;
            using(Remains.Diagnostics.FrameHitchLog.Section("Подбор")) Pickup.Step();
            if (actor==null || !NetworkClient.isConnected)
            {
                if(Session.EntryPreparation.ClientPending && Application.isFocused && hud?.ControlSettings?.ConsumesKeyboard!=true &&
                    InputPreferences.Current.Pressed(Keyboard.current,PlayerBinding.Menu))
                {if(NetworkServer.active) Session.StopHost();else Session.StopClient();}
                quakes.Clear();Audio.Vortex.Stop();remoteMotion.Clear();InteractionFocus.Clear();return;
            }
            if(actor.level=="surf" && LevelPresentationReady &&
                Session.World.campaign?.rescue is {landed:false,descentAt:not null} landing && Session.LevelTime.HasLocal(actor.level))
                ActiveFactoryLighting?.Descend(landing,Session.LevelTime.ReadLocal(actor.level));
            if(actor.level==ObserverDeparture.Level && LevelPresentationReady &&
                Session.World.campaign is {} village && Session.LevelTime.HasLocal(actor.level))
                ActiveFactoryLighting?.Fly(village.departure,Session.LevelTime.ReadLocal(actor.level));
            if(LevelPresentationReady && Session.World.trials?.TryGetValue(actor.level,out var trialView)==true &&
                trialView.cover!=null && Session.LevelTime.HasLocal(actor.level))
                ActiveFactoryLighting?.DrawPainting(trialView,Session.LevelTime.ReadLocal(actor.level));
            if(actor.level=="pi" && LevelPresentationReady)
                ActiveFactoryLighting?.ObserveResidents(actor,Time.deltaTime);
            if(actor.level!=hitchLevel || Session.World.props.Count!=hitchProps)
            {
                hitchLevel=actor.level;hitchProps=Session.World.props.Count;
                Remains.Diagnostics.FrameHitchLog.Context=$"{(Session.SharedHostWorld?"хост, один мир":NetworkServer.active?"хост, самоотправка":"клиент")}; уровень {actor.level}, игроков {Session.World.actors.FindAll(a=>a.player && a.connected).Count}, тел {hitchProps}, контейнеров {Session.World.containers.Count}";
            }
            // Tops of physical bodies as actor supports, current before any actor moves this frame.
            actorActivity.Refresh(Session.World,actorFrames.Players);
            using(Remains.Diagnostics.FrameHitchLog.Section("Опоры на телах"))
                foreach(string level in Geometry.LoadedLevels)
                    if(actorActivity.Connected.OnLevel(level))bodyTops.Update(Geometry.Get(level),level);
            using(Remains.Diagnostics.FrameHitchLog.Section("Актёры: активность"))
            {
                var area=cameraFollower.AnimationArea(actor);
                actorActivity.SetVisibleArea(actor.level,area);
                actorFrames.Select(actorActivity,actor.level,area);
                UpdateActorPresentation(actor.level);
                Session.StepPhoenix(actorFrames,Geometry,Time.deltaTime);
                if(Session.World.campaign?.phoenix?.friend!=null)
                    phoenixFollower.Step(Session.World,actor.level,Geometry.Get(actor.level),Session.PhoenixSample,
                        Session.Pause.IsPaused(actor.level)?0:Time.deltaTime);
            }
            using(Remains.Diagnostics.FrameHitchLog.Section("Удалённое движение"))
                remoteMotion.Step(Session.World,Session.LocalOwner,Time.deltaTime,Session.Pause.IsPaused,Time.unscaledTimeAsDouble,true,
                    actorFrames.Frame,actorActivity.Connected,Session.SharedHostWorld);
            using(Remains.Diagnostics.FrameHitchLog.Section("Актёры: движение и позы"))
            {
            foreach(var body in actorFrames.Frame)
                if(body.owner==Session.LocalOwner &&
                    actorActivity.Connected.OnLevel(body.level) && !Session.Pause.IsPaused(body.level))
                {
                    // Local player input chooses between a ghoul's pull and paid hover below.
                    if(body==actor && ZombiePull.Holding(body))continue;
                    if(ActorHoldRules.Active(body))
                        ActorHoldMotion.Step(body,Geometry.Get(body.level),Time.deltaTime,Session.Rules.Telekinesis,
                            actorFrames.Find(body.hold.holder));
                    else if(body!=actor && ActorSessionRules.IsPassive(body)) PassiveActorMotion.Step(body,Geometry.Get(body.level),Time.deltaTime,movementSettings,passengers.ForActor(body));
                }
            Audio.Vortex.Begin();
            bossBreakup.Begin(Session.World.worldId,actor.level);
            foreach(var animated in actorFrames.Frame)
            {
                // Remote interpolation and carried bodies can cross cells after Select, before input.
                actorFrames.Observe(animated);
                Audio.Vortex.Include(animated,actor);
                if(animated.down)Audio.ObserveRevival(animated,actor);
                if(animated.player)Audio.ObserveShield(animated,actor);
                if((MachineDestruction.Applies(animated) || animated.actorType=="bossnecr") && animated.level==actor.level && !Session.Pause.IsPaused(actor.level))
                    bossBreakup.Observe(animated);
                if(animated.owner==Session.LocalOwner) animated.poseCorrectionRemaining=0;
                if((!Session.SharedHostWorld || animated.owner==Session.LocalOwner) && actorActivity.Active(animated) && !Session.Pause.IsPaused(animated.level) &&
                    !remoteMotion.ControlsPosePhase(animated))
                {
                    if(animated.owner==Session.LocalOwner) actorActivity.ObserveSimulation(animated);
                    PlayerGait.Advance(animated,Time.deltaTime,movementSettings);
                }
            }
            }
            Audio.ApplyVortex(actor);
            using(Remains.Diagnostics.FrameHitchLog.Section("Отдача и гранаты"))
            {Session.Recoil.Step(Time.deltaTime,actorFrames);Grenades.Step(Time.deltaTime,actorActivity.Connected);}
            // Campaign probes only drive the player during explicit movement and combat checks.
            bool campaignInput=CommandSource!=null && (Options.Smoke is "characters-campaign" or "characters-campaign-host" or "characters-campaign-guest");
            if (campaignInput || Options.Smoke==null || Options.Smoke.StartsWith("ledge-climb") || Options.Smoke.StartsWith("grid-door") || Options.Smoke.StartsWith("factory-number") || Options.Smoke.StartsWith("actor-death") || Options.Smoke.StartsWith("legacy-doors") || Options.Smoke.StartsWith("cosmetics") || Options.Smoke.StartsWith("lighting-preparation") || (Options.Smoke is "performance-audit" or "seed104-baseline") || Options.Smoke.StartsWith("warehouse-furniture") || Options.Smoke.StartsWith("warehouse-metal-doors") || Options.Smoke.StartsWith("warehouse-reload") || Options.Smoke.StartsWith("raid-entry") || (Options.Smoke.StartsWith("warehouse-seam") || Options.Smoke.StartsWith("continuation-seam")) || Options.Smoke.StartsWith("office-furniture") || Options.Smoke.StartsWith("office-opening") || Options.Smoke.StartsWith("office-recovery") || Options.Smoke.StartsWith("tool-stand") || Options.Smoke.StartsWith("office-cabinet") || Options.Smoke.StartsWith("ladder-contact") || Options.Smoke.StartsWith("mechanism") || Options.Smoke.StartsWith("crawler") || Options.Smoke.StartsWith("creatures-") || Options.Smoke.StartsWith("surface-audio") || Options.Smoke.StartsWith("contact-audio") || Options.Smoke.StartsWith("prop-body") || Options.Smoke.StartsWith("factory-room") || Options.Smoke.StartsWith("raid-reload") || Options.Smoke.StartsWith("travel-points") || Options.Smoke.StartsWith("door") || Options.Smoke.StartsWith("ladder-body") || Options.Smoke.StartsWith("weapon-transfer") || Options.Smoke.StartsWith("projectile-handoff") || Options.Smoke.StartsWith("training") || Options.Smoke.StartsWith("shot-spread") || Options.Smoke.StartsWith("weapon-reload") || Options.Smoke.StartsWith("held-prop-color") || Options.Smoke.StartsWith("obstacle") || Options.Smoke.StartsWith("journey") || Options.Smoke.StartsWith("session") || Options.Smoke.StartsWith("ammo") || Options.Smoke.StartsWith("revival") || Options.Smoke.StartsWith("grenade") || Options.Smoke.StartsWith("npc") || Options.Smoke.StartsWith("container") || Options.Smoke.StartsWith("receipt") || Options.Smoke.StartsWith("shortcuts") || Options.Smoke.StartsWith("direct-items") || Options.Smoke.StartsWith("slope-poses") || Options.Smoke.StartsWith("body") || Options.Smoke.StartsWith("extensions") || Options.Smoke.StartsWith("freeze") || Options.Smoke.StartsWith("telekinesis") || Options.Smoke.StartsWith("actor-hold") || Options.Smoke.StartsWith("melee") || Options.Smoke.StartsWith("rules") || Options.Smoke.StartsWith("pause"))
            {
                // Keep factory content intact; only AI is paused in the isolated climb fixture.
                if(Options.Smoke?.StartsWith("ledge-climb")!=true)
                    using(Remains.Diagnostics.FrameHitchLog.Section("NPC")) npcs.Step(Time.deltaTime,actorFrames,actorActivity.Connected);
                factorySecurity.Step(Session,actorFrames,actorActivity.Connected,npcs,Audio);
                // Do not consume a probe/input source's one-shot actions until its room is
                // ready. Real Escape still passes through; physics/network continue below.
                var command=IsLevelPreparing?ReadCommand():CommandSource?.Invoke() ?? ReadCommand();
                if(!IsLevelPreparing && CommandSource!=null && Options.Smoke!=null) command=ProbeWeaponSelection.Resolve(actor,command);
                using(Remains.Diagnostics.FrameHitchLog.Section("Управление")) ApplyCommand(command,Time.deltaTime);
                if(quakes.Active)quakes.Advance(Time.deltaTime,Session.Pause.IsPaused);
            }
            Combat.ResolveThrowContacts(actorFrames);
            // After every local motion of the frame: the owner decides its actors' spike hits from their motion.
            using(Remains.Diagnostics.FrameHitchLog.Section("Шипы")) spikes.Step(actorFrames,actorActivity);
            using(Remains.Diagnostics.FrameHitchLog.Section("Огонь")) Fires.Step(actorFrames);
            using(Remains.Diagnostics.FrameHitchLog.Section("Радиация")) radiation.Step(Time.deltaTime);
            using(Remains.Diagnostics.FrameHitchLog.Section("Физические тела")) freeProps.Step(Time.deltaTime,actorActivity.Connected.Players);
            using(Remains.Diagnostics.FrameHitchLog.Section("Бой")) Combat.Step(Time.deltaTime);
            if (poseCadence.TryAdvance(Time.unscaledTimeAsDouble))
            using(Remains.Diagnostics.FrameHitchLog.Section("Актёры: публикация поз"))
            {
                foreach(var owned in actorFrames.Frame)
                    if(owned.owner==Session.LocalOwner &&
                        actorActivity.TakePosePublication(owned,out bool final,Session.Pause.IsPaused(owned.level))) Session.PublishPose(owned,final);
                posesToPublish.Clear();posesToPublish.AddRange(actorActivity.PendingPoses);
                foreach(string id in posesToPublish)
                {
                    var owned=actorFrames.Find(id);
                    if(owned==null || owned.owner!=Session.LocalOwner) {actorActivity.ForgetPose(id);continue;}
                    if(actorActivity.TakePosePublication(owned,out bool final,Session.Pause.IsPaused(owned.level))) Session.PublishPose(owned,final);
                }
            }
            // Follow the resolved body that the visuals will draw in LateUpdate.
            // Input above used the camera from the last displayed frame.
            if(Session.LocalActor is {} renderedActor && NetworkClient.isConnected)
                using(Remains.Diagnostics.FrameHitchLog.Section("Камера")) cameraFollower.Step(renderedActor,Time.deltaTime,lookPointer,Session.World,
                    CampaignMeeting.Focus(Session.World?.campaign,renderedActor,hud?.Dialogue?.Current,hud?.Dialogue?.PageIndex??-1));
        }

        private void ReleaseSuspendedParent()
        {
            if(suspendedParent==null)return;
            var instance=suspendedParent.gameObject;
            suspendedParent.Release();suspendedParent=null;Destroy(instance);
        }
        private void ReleaseStoppedRoom()
        {
            phoenixFollower.Clear();
            quickControls?.Cancel(hud?.QuickSelection);
            ReleaseSuspendedParent();
            // CoopSession raises this after both Mirror endpoints stop and FactoryContentSources.Clear().
            if(disposed || quitting || NetworkClient.active || NetworkServer.active)return;
            roomPresentation.Bind(null);
            ReleaseRoomVisual();
            shownRoom=null;
            QueueAssetCleanup(false);
        }

        private void ReleaseRoomVisual()
        {
            wallPaint.Clear();paintBrush.Reset();
            if(roomObject!=null)roomObject.SetActive(false);
            ActiveLevelLighting?.Release();
            ActiveLevelLighting=null;
            if(roomObject!=null)Destroy(roomObject);
            roomObject=null;
        }

        private void LowMemory()=>QueueAssetCleanup(true);
        private void QueueAssetCleanup(bool pressure)
        {
            if(disposed || quitting || !gameObject.activeInHierarchy || !assetCleanup.Request(pressure))return;
            StartCoroutine(assetCleanup.Drain(()=>NetworkClient.active || NetworkServer.active || Session.World!=null,
                UnloadRoomAssets,AssetCleanupFinished));
        }

        private AsyncOperation UnloadRoomAssets(bool pressure)
        {
            using(TransitionTiming.Measure("runtime.unload-unused-call",pressure?"low-memory":"session-stop"))
                return Resources.UnloadUnusedAssets();
        }
        private void AssetCleanupFinished(bool pressure,double elapsed)
        {
            if(Options.Smoke!=null || pressure)
                Debug.Log($"Диагностика выгрузки: level={shownLevel}, нехватка памяти={pressure}, elapsed={elapsed*1000:F1}мс; включает ожидание операции и возобновления coroutine, не CPU кадра.");
        }

        private PlayerCommand ReadCommand()
        {
            // Background simulation continues, but desktop devices drive only the focused instance.
            if(!Application.isFocused || hud?.ControlSettings?.ConsumesKeyboard==true) return default;
            var command=InputPreferences.Current.Read(Keyboard.current,CampaignSuit.Active(Session?.LocalActor));
            var mouse=Mouse.current;
            if(mouse!=null)
            {
                command.pointer=mouse.position.ReadValue();command.hasPointer=true;
                command.planUndo=mouse.rightButton.wasPressedThisFrame;
                command.lookAhead|=mouse.rightButton.isPressed;
                command.hasAim=true;command.aim=cameraView.ScreenToWorldPoint(command.pointer);
                bool clearPointer=!hud.BlocksPointerGameplay(command.pointer) &&
                    (UnityEngine.EventSystems.EventSystem.current==null || !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject());
                command.tossHeld&=clearPointer;
                if(clearPointer && !hud.ContainerOpen)
                {
                    command.wheel=-System.Math.Sign(mouse.scroll.ReadValue().y);
                }
                bool singlePress=!paintBrush.Active && (WeaponCatalog.IsGrenade(Session.LocalActor?.weapon) || HeldItemSelection.HasSelection(Session.LocalActor));
                command.fire=clearPointer && (singlePress?mouse.leftButton.wasPressedThisFrame:mouse.leftButton.isPressed);
            }
            command.planClick=command.fire && mouse.leftButton.wasPressedThisFrame;
            return command;
        }

        private void EquipWeaponItem(string item)
        {
            var actor=Session.LocalActor;
            if(actor==null || actor.down) return;
            if(!WeaponInventory.Select(actor,item,out var reason)) {Session.ShowNotice(reason);return;}
            Combat.Weapon=actor.weapon;Session.PublishActor(actor);
        }
        private RoomRest FindBed(ActorState actor,string id)=>System.Array.Find(Geometry.Get(actor.level).beds,b=>b.id==id);
        // E at a bed: on the belly or, when its clip is in the game, at random on the back (user 2026-11-01).
        private void LieOnBed(ActorState actor,string id)
        {
            var bed=FindBed(actor,id);
            if(bed==null || BedRest.Rejection(actor,bed)!=null) return;
            bool back=PonyRenderSelection.HasClip(BedRest.BackClip);
            if(!back) Debug.LogWarning($"Кровать {id}: позы на спине ({BedRest.BackClip}) ещё нет в игровом банке пони — ложится только на живот.",this);
            BedRest.LieDown(actor,bed,back && UnityEngine.Random.value<.5f?BedRest.Back:BedRest.Belly);
            Session.PublishActor(actor);
        }
        private void ApplyCommand(PlayerCommand command,float dt)
        {
            var actor=Session.LocalActor;
            if(IsLevelPreparing || TunnelOpening.Protected(Session.World?.campaign,actor)) command=new PlayerCommand {menu=command.menu};
            if(actor.stunRemaining>0f)
            {
                if(!Session.Pause.IsPaused(actor.level)) actor.stunRemaining=Mathf.Max(0f,actor.stunRemaining-dt);
                command=new PlayerCommand {menu=command.menu,inventory=command.inventory};
            }
            if(command.hasPointer && hud?.BlocksPointerGameplay(command.pointer)==true) command.fire=command.tossHeld=false;
            bool gameplayAim=command.hasAim && hud?.BlocksGameplayInput!=true && (!command.hasPointer ||
                hud?.BlocksPointerGameplay(command.pointer)!=true && (UnityEngine.EventSystems.EventSystem.current==null ||
                !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()));
            if(!IsLevelPreparing && actor.stunRemaining<=0 && !actor.down && !Session.Pause.IsPaused(actor.level) &&
                !Session.Sats.Active && !Session.Travel.Pending && hud?.BlocksGameplayInput!=true && !command.menu && !command.inventory)
                psychicCommands.Step(actor,Geometry.Get(actor.level),ref command,dt,gameplayAim);
            if(gameplayAim) lastGameplayAim=command.aim;
            if(Session.Sats.Active)command.tossHeld=false;
            if(Session.Sats.Active && command.menu) {Session.Sats.Cancel(Session,actor);command.menu=false;command.fire=false;}
            if(command.inventory) hud?.ToggleInventory();
            else if(!command.menu && !Session.Sats.Active && !Session.Travel.Pending && command.pip!=PipShortcut.None)
                hud?.OpenPipPage(command.pip);

            bool small=RatForm.Active(actor);
            if(small)command.RestrictToSmallForm();
            var interactionRoom=Geometry.Get(actor.level);
            InteractionFocus.Step(Session.World,actor,Session.Rules,command.hasAim?command.aim:(Vector2?)null,
                small || IsLevelPreparing || Session.Travel.Pending || hud?.BlocksGameplayInput==true || command.hasPointer &&
                    (hud?.BlocksPointerGameplay(command.pointer)==true || UnityEngine.EventSystems.EventSystem.current?.IsPointerOverGameObject()==true),
                interactionRoom.travelPoints,MechanismInteraction.Points,interactionRoom.beds,interactionRoom,pointerContainers,actorFrames,pointerDoors);
            quickControls.Step(actor,hud?.QuickSelection,InteractionFocus.Target,
                IsLevelPreparing || Session.Travel.Pending || Session.Sats.Active || Session.Pause.IsPaused(actor.level) ||
                hud==null || hud.BlocksGameplayInput || hud.ContainerOpen || !Application.isFocused ||
                small || BedRest.Active(actor) || ActorHoldRules.Active(actor) || paintBrush.Active,ref command);
            if(command.menu)hud?.ToggleMenu();
            if(pendingLockTool!=null)
            {
                if(!pendingLockContext.Current(Session.World,actor) || IsLevelPreparing || Session.Travel.Pending ||
                    command.menu || command.inventory || command.fire || command.telekinesis || !string.IsNullOrEmpty(command.weaponShortcut))
                    pendingLockTool=null;
                else if(command.interact && !Session.Pause.IsPaused(actor.level) && hud?.BlocksGameplayInput!=true)
                {
                    Session.RequestLockTool(pendingLockTool,InteractionFocus.Target);
                    pendingLockTool=null;
                    command.interact=command.revive=false;
                }
            }
            bool powerThrow=command.interact && command.telekinesis && !IsLevelPreparing &&
                !Session.Travel.Pending && hud?.BlocksGameplayInput!=true && hud?.ContainerOpen!=true &&
                Telekinesis.TryPowerThrow();
            MechanismInteraction.Step(InteractionFocus.Target,command.interact && !powerThrow,command.revive,
                !IsLevelPreparing && !Session.Travel.Pending && hud?.BlocksGameplayInput!=true && hud?.ContainerOpen!=true,dt);
            if(command.interact && !powerThrow && !Session.Travel.Pending)
            {
                if(hud.WorldMap.IsOpen) hud.WorldMap.Close();
                else if(hud.ContainerOpen) hud.CloseContainer();
                else if(!hud.BlocksGameplayInput)
                {
                    var target=InteractionFocus.Target;
                    if(target.kind==InteractionKind.Container) hud.OpenContainer(target.id);
                    else if(target.kind==InteractionKind.Pickup) Pickup.Request(target);
                    else if(target.kind==InteractionKind.Door && target.holdSeconds==0)
                    {
                        var door=Session.World.FindDoor(target.id);
                        Session.Doors.Request(door.id,!door.open);
                    }
                    else if(target.kind==InteractionKind.Map) hud.WorldMap.Open(Session.Travel.Find(target.id,actor.level));
                    else if(target.kind==InteractionKind.Exit && target.holdSeconds==0) travelPointVisuals.RequestVia(Session.Travel,target.id);
                    else if(target.kind==InteractionKind.Mine) Session.Mines.RequestDisarm(target.id);
                    else if(target.kind==InteractionKind.Hazard) Session.Hazards.RequestAction(target.id);
                    else if(target.kind==InteractionKind.Craft) hud.OpenCrafting(target.station);
                    else if(target.kind==InteractionKind.Bed) LieOnBed(actor,target.id);
                }
            }
            if(IsLevelPreparing || hud?.BlocksGameplayInput==true || Session.Travel.Pending || !Application.isFocused)
                Session.Sats.Cancel(Session,actor);
            if(IsLevelPreparing || hud?.BlocksGameplayInput==true) command=default;
            hud?.CloseContainerForSprint(command.sprint,command.movement);
            if(Session.Pause.IsPaused(actor.level)) {Revival.Step(InteractionFocus.Target,false,0);return;}
            if(Session.Travel.Pending) command=default;
            if(ZombiePull.Holding(actor))
            {
                if(ActorHoldMotion.StepPlayerPull(actor,actorFrames.Find(actor.hold.holder),interactionRoom,movementSettings,
                    command.movement,command.jumpHeld,dt))Session.PublishActor(actor);
            }
            else if(AlicornGrip.Holding(actor) && actor.hold.resisting!=command.jumpHeld)
            {
                actor.hold.resisting=command.jumpHeld;
                actor.revision++;
                Session.PublishActor(actor);
            }
            if(activeVisuals.TryGetValue(actor.id,out var localView) && localView is PonyVisual localPony)
                localPony.SetLookTarget(gameplayAim && command.hasAim?command.aim.y:null);
            // On a bed it lies still; W or Space gets it up, and that press does not also jump.
            if(BedRest.Active(actor))
            {
                if(!BedRest.Step(actor,command.jump || command.movement.y>.5f)) Session.PublishActor(actor);
                command.fire=command.strike=command.grenade=command.tossHeld=false;
            }
            else if(!ActorHoldRules.Active(actor))
            {
                bool inCombat=Session.LevelTime.HasLocal(actor.level) &&
                    PlayerStamina.InCombat(actor,Session.LevelTime.ReadLocal(actor.level));
                movement.Step(actor,command.movement,command.jump,dt,command.sprint,command.jumpHeld,inCombat:inCombat,dash:command.dash,
                    teleportCursor:command.hasAim && (!command.telekinesis || CampaignSuit.Active(actor)) && !Session.Travel.Pending &&
                        (!command.hasPointer || hud?.BlocksPointerGameplay(command.pointer)!=true)?command.aim:null,
                    teleportHeld:command.teleport,careful:command.careful,suitTeleport:command.strike,
                    ship:actor.level==ThunderBoarding.Level?Session.World.Find(CampaignFinal.ShipId):null,
                    boarding:Session.World.campaign?.boarding);
                if(movement.SuitTeleported)command.telekinesis=false;
                if(command.defend && !Session.Travel.Pending && CampaignShield.Cast(actor))
                {
                    command.telekinesis=false;
                    actor.revision++;
                    Session.PublishActor(actor);
                }
            }
            CampaignMeeting.Turn(Session.World?.campaign,actor,hud?.Dialogue?.Current);
            long selectionBefore=actor.weaponSelectionRevision;
            if(command.weaponItem!=null) EquipWeaponItem(command.weaponItem);
            if(command.weaponShortcut!=null)
                ItemActions.Activate(command.weaponShortcut,command.hasAim?command.aim:lastGameplayAim,command.shortcutWholeStack);
            paintBrush.Step(Session,interactionRoom,ref command);
            if(command.weapon!=null)
            {
                if(actor.weaponInventoryVersion==0) Combat.Weapon=command.weapon;
                else Debug.LogWarning($"Отклонён выбор определения вместо экземпляра: actor={actor.id}, weapon={command.weapon}, inventoryVersion={actor.weaponInventoryVersion}. Используйте weaponItem или weaponShortcut.",this);
            }
            if(actor.weaponInventoryVersion==1) Combat.Weapon=WeaponInventory.Selected(actor)?.definition;
            actor.weapon=Combat.Weapon;
            if(command.lookAhead && command.hasPointer && !command.sats && !Session.Sats.Active &&
                !actor.down && Application.isFocused && hud?.ContainerOpen!=true &&
                hud?.BlocksPointerGameplay(command.pointer)!=true &&
                (UnityEngine.EventSystems.EventSystem.current==null || !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()))
                lookPointer=command.pointer;
            if(Session.Sats.Active || command.sats)
                Session.Sats.Step(Session,Combat,Geometry.Get(actor.level),actor,actorFrames.Frame,ref command);
            weaponElevation.Step(actor,Geometry.Get(actor.level),command.movement.y>.1f,dt);
            if(command.hasAim && !small)
            {
                if(HeldItemSelection.HasSelection(actor)) HeldItemPose.Aim(actor,command.aim,Geometry.Get(actor.level));
                else if(!Combat.IsMeleeActive) WeaponPose.Aim(actor,command.aim,Geometry.Get(actor.level),dt);
            }
            if(command.reload && MineRules.RemoteSelected(actor)) Session.Mines.RequestRemote(actor);
            else if(command.reload && !HeldItemSelection.HasSelection(actor) && !Combat.IsMeleeActive) Combat.Reload.Request(actor,Combat.Weapon);
            if(command.strike)
            {
                if(small)Session.RequestReturnToPony();
                else if(!CampaignSuit.Active(actor)) Combat.Strike(actor,command.sprint);
            }
            Revival.Step(InteractionFocus.Target,command.revive,dt);
            Telekinesis.Step(command.telekinesis,command.aim,dt);
            // G uses the throw slot as the original: a mine held in telekinesis is released, otherwise a grenade is thrown.
            if(command.grenade && !actor.down && command.hasAim)
            {if(SessionMines.HoldsMine(actor)) Session.Mines.RequestPlace(Geometry.Get(actor.level));else Grenades.TryThrow(command.aim,command.sprint);}
            if(command.heal && !actor.down) Session.RequestSelfHeal();
            if(command.WantsHeldToss && !SessionMines.HoldsMine(actor) && actor.weaponSelectionRevision==selectionBefore &&
                HeldItemSelection.HasSelection(actor))
                ItemActions.TryThrow(command.aim,command.throwWholeStack);
            if(command.fire && command.hasAim && (actor.weaponSelectionRevision==selectionBefore ||
                !HeldItemSelection.HasSelection(actor) && !WeaponCatalog.IsGrenade(actor.weapon)))
            {
                if(SessionMines.HoldsMine(actor)) Session.Mines.RequestPlace(Geometry.Get(actor.level));
                else if(HeldItemSelection.HasSelection(actor)) ItemActions.UseHeldItem(command.aim,command.throwWholeStack);
                else if(WeaponCatalog.IsGrenade(actor.weapon)) Grenades.TryThrow(command.aim,command.sprint);
                else Combat.Fire(actor,command.aim,usePreparedAim:!Combat.IsMeleeActive);
            }
        }

        private void OnApplicationQuit()
        {
            quitting=true;
            // Children may be destroyed before this runtime; stop light→HUD callbacks before either disappears.
            roomPresentation?.Dispose();
            wallPaint.Clear();paintBrush.Reset();
            Session?.SaveLocalCharacter();
            Session?.FlushSaveWrites();
        }
        private void RoomPreparationFailed(IRoomLighting source,System.Exception error)
        {
            if(roomFailurePending || source!=ActiveLevelLighting && source!=entryRoom?.Light) return;
            automaticStartCancelled=true;roomFailurePending=true;StartCoroutine(EndFailedSession(source,error,Remains.Content.GameLocalization.UiText("source.PrototypeRuntime.dfd9f8a9eb5df78a", "Не удалось загрузить локацию. Сессия остановлена; подробности — в журнале ошибки.", "RemainsUnity/Assets/Remains/Runtime/PrototypeRuntime.cs")));
        }
        private void GameplayPreparationFailed(System.Exception error)
        {
            if(roomFailurePending) return;
            automaticStartCancelled=true;roomFailurePending=true;
            StartCoroutine(EndFailedSession(ActiveLevelLighting,error,Remains.Content.GameLocalization.UiText("source.PrototypeRuntime.b4a5d9df4a8dd8aa", "Ошибка игрового правила. Сессия остановлена; подробности — в журнале ошибки.", "RemainsUnity/Assets/Remains/Runtime/PrototypeRuntime.cs")));
        }
        private IEnumerator EndFailedSession(IRoomLighting source,System.Exception error,string notice)
        {
            // Let the world/geometry notification that initiated this binding finish before
            // Mirror releases it. The next frame cannot run a partially prepared simulation.
            yield return null;
            Debug.LogError($"Сессия остановлена: room={source?.Room?.id}, world={Session.World?.worldId}, reason={error}.",this);
            if(NetworkServer.active) Session.StopHost();else if(NetworkClient.active) Session.StopClient();
            Debug.Log($"Завершение после ошибки игрового правила: server={NetworkServer.active}, client={NetworkClient.active}, connected={NetworkClient.isConnected}.",this);
            roomPresentation.SetContext(false,null);source?.Release();
            Session.ShowNotice(notice);
            SessionLoadFailure.Show(error,notice);roomFailurePending=false;
        }
        private GameObject CreateOwnedObject(string name)
        {
            var value=new GameObject(name);ownedObjects.Add(value);return value;
        }
        private void DisposeRuntime()
        {
            if(disposed) return;
            phoenixFollower.Clear();
            Captions?.Dispose();Captions=null;
            Application.lowMemory-=LowMemory;
            automaticStartCancelled=true;enabled=false;StopAllCoroutines();
            roomPresentation?.Dispose();
            // Stop UI subscriptions before disconnect resets lobby state; children may already be destroyed at exit.
            if(hud!=null) hud.Dispose();
            if(Session!=null)
            {
                Session.SessionStopped-=ReleaseStoppedRoom;
                Session.Changed-=RefreshVisualOrders;Session.Changed-=RefreshVisuals;Session.Changed-=RefreshBodyBindings;
                Session.Changed-=RefreshBodySources;
                if(Interactions!=null)Interactions.PropMoved-=pointerContainers.Moved;
                Session.Hazards.EventHeard-=HearChime;
                Session.UltraStateConfirmed-=ObserveUltra;
                Session.ZombieFlareReceived-=ReceiveFlare;
                Session.ZombieQuakeReceived-=ReceiveQuake;
                Session.Changed-=RefreshActorFrameIndex;Session.PoseReceived-=actorFrames.Observe;
                Session.GameplayPreparationFailed-=GameplayPreparationFailed;
            }
            if(Geometry!=null) {Geometry.OcclusionChanged-=RefreshRoomOcclusion;Geometry.OcclusionChanged-=RefreshBodyGeometry;}
            if(AudioPreferences!=null) AudioPreferences.Changed-=ApplyAudioPreferences;
            // Keep content and presentation consumers alive until stop callbacks have
            // saved the character/world and published World=null to their views.
            if(Session!=null)
            {
                if(NetworkManager.singleton==Session)
                {
                    if(NetworkServer.active) Session.StopHost();else if(NetworkClient.active) Session.StopClient();
                    if(NetworkServer.active || NetworkClient.active)
                        throw new System.InvalidOperationException("Runtime нельзя уничтожить до полного отключения транспорта. Каталог комнат удерживается до завершения consumers.");
                }
                Session.FlushSaveWrites();
            }
            ReleaseSuspendedParent();
            travelPointVisuals.Clear();
            entryRoom?.Dispose();entryRoom=null;EntryPresentationPrepared=null;
            actorShadows?.Dispose();actorShadows=null;hornLights.Clear();flashlights.Clear();throwableLights.Clear();worldLightEmissions.Clear();
            ActiveLevelLighting?.Release();
            Pickup?.Dispose();MechanismInteraction?.Dispose();
            if(Platforms!=null) {Platforms.TopologyChanged-=ActorBodySupport.InvalidateRoom;Platforms.Dispose();}
            Geometry?.Dispose();
            ActorBodySupport.Clear();bodyWorld=null;
            if(roomObject!=null) {roomObject.SetActive(false);Destroy(roomObject);roomObject=null;}
            foreach(var value in ownedObjects) if(value!=null) {value.SetActive(false);Destroy(value);}
            ownedObjects.Clear();
            if(networkObject!=null) {networkObject.SetActive(false);Destroy(networkObject);networkObject=null;}
            roomCatalogLease?.Dispose();roomCatalogLease=null;disposed=true;
        }
        private void OnDestroy()
        {
            Remains.Content.RoomAuthoring.PartitionProbeEnabled=false;
            try {DisposeRuntime();}
            catch(System.Exception failure) {Debug.LogError("Ошибка завершения runtime: "+failure,this);}
        }
    }
}
