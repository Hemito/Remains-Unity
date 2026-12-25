using System;
using Remains.Networking;
using Remains.Persistence;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using System.Collections.Generic;

namespace Remains.Presentation
{
    [DefaultExecutionOrder(100)]
    public sealed class PrototypeHud : MonoBehaviour, IDisposable
    {
        private CoopSession session;
        private InputPreferences inputPreferences;
        private Text inventoryButtonLabel,menuButtonLabel;
        private bool disposed;
        private SessionHudView sessionHud;
        private Text status;
        private Text message;
        private GameObject lobby;
        private MainMenuPanel mainMenu;
        private WorldAccessPanel mainAccess,pauseAccess;
        private GameObject inventory;
        private ContainerWindowView containerWindow;
        private FloatingContainerPanel containerPanel;
        private IReadOnlyList<RectTransform> containerLayoutReservations;
        public Func<ActorVisual> LocalActorVisual {get;set;}
        public Func<SpriteRenderer> LocalWeaponArtwork {get;set;}
        public Func<SpriteRenderer> LocalHeldItemArtwork {get;set;}
        public Rect? LocalActorArtworkBounds
        {
            get
            {
                var actor=session?.LocalActor;var visual=LocalActorVisual?.Invoke();
                return actor!=null && visual!=null && visual.ActorId==actor.id && visual.TryGetDrawnBounds(out var bounds)?ActorArtworkBounds.WorldRect(bounds):null;
            }
        }
        public Rect? LocalWeaponArtworkBounds=>ActorArtworkBounds.VisibleSprite(LocalWeaponArtwork?.Invoke());
        public Rect? LocalHeldItemArtworkBounds=>ActorArtworkBounds.VisibleSprite(LocalHeldItemArtwork?.Invoke());
        public IReadOnlyList<RectTransform> ContainerLayoutReservations=>containerLayoutReservations??
            throw new InvalidOperationException("Окно контейнера: HUD ещё не собрал области интерфейса.");
        public bool ContainerOpen=>containerPanel?.IsOpen==true;
        public int ContainerCellBindingCount=>containerPanel?.CellBindingCount??0;
        public int InteractionHintTextRevisionCount=>containerHint?.TextRevisionCount??0;
        public int InteractionHintPlacementEvaluationCount=>containerHint?.PlacementEvaluationCount??0;
        public RectTransform ContainerWindowRect=>containerPanel.WindowRect;
        public int FirstVisibleContainerItem=>containerPanel.FirstItem;
        public int ContainerRowCount=>containerPanel.RowCount;
        private GameObject worldPicker;
        private Text selectedWorld;
        private Button worldPickerButton,hostButton;
        private SaveStore describedStore;
        private bool worldDescriptionDirty=true;
        private SelectedWorldPanel selectedWorldPanel;
        private BackgroundSaveOperation newGameOperation;
        public bool WorldPickerReady=>worldPicker!=null && worldPicker.GetComponent<WorldPickerPanel>().Ready;
        public bool WorldDescriptionReady=>selectedWorldPanel!=null && !selectedWorldPanel.Busy;
        private readonly Dictionary<string,RectTransform> worldChoices=new();
        public RectTransform WorldPickerButtonRect=>worldPickerButton.GetComponent<RectTransform>();
        public RectTransform HostButtonRect=>hostButton.GetComponent<RectTransform>();
        public RectTransform WorldChoiceRect(string id)=>worldChoices[id];
        private InputField address;
        private InputField character;
        private CharacterLibrary characterLibrary;
        public CharacterLibraryPanel Characters {get;private set;}
        public RectTransform CharactersButtonRect=>mainMenu.Characters.GetComponent<RectTransform>();
        public Func<string,bool> SelectCharacter { get; set; }
        private InventoryArtwork inventoryArtwork;
        private ItemTextCatalog itemText;
        private InteractionHint containerHint;
        public Func<InteractionTarget> SelectedInteraction {get;set;}
        public Func<bool> PickupPending {get;set;}
        public Func<InteractionTarget,double> MechanismProgress {get;set;}
        public Func<string,bool> MechanismPending {get;set;}
        public InteractionTarget CurrentInteraction=>SelectedInteraction?.Invoke()??default;
        public WorldInteractionOutline InteractionOutline=>containerHint?.WorldOutline;
        public void ConfigureWorldOutline(Camera camera,Func<InteractionTarget,WorldOutlineSource> resolve)=>
            containerHint.ConfigureWorldOutline(camera,resolve);
        public string ShownInventorySourceId=>containerPanel.Source?.id??
            (CurrentInteraction.kind is InteractionKind.Container or InteractionKind.Pickup?CurrentInteraction.id:null);
        private Font font;
        private HudElements elements;
        public WorldLobbyPanel NetworkLobby {get;private set;}
        public CharacterContentPanel CharacterContent {get;private set;}
        public SessionModPanel SessionMods {get;private set;}
        public PauseMenu PauseMenu {get;private set;}
        // The name of a place to lie on: its room is the host runtime's, not the HUD's.
        public System.Func<ActorState,string,string> BedLabel=(actor,id)=>Remains.Content.GameLocalization.UiText("ui.bed.default", "кровать", "PrototypeHud");
        private DebugItemsPanel debugItems;
        public bool FogEnabled=>debugItems?.FogEnabled!=false;
        public MemoryAppearance MemoryStyle {get;}=new();
        public bool SketchMemory=>MemoryStyle.IsSketch;
        private RoomLoadingView roomLoading;
        private Transform pauseMenuLayer;
        private bool roomPresentationPending;
        public bool RoomPresentationPending=>roomPresentationPending && (session?.LocalActor!=null || session?.EntryPreparation.ClientPending==true);
        public bool RoomLoadingVisible=>roomLoading!=null && roomLoading.IsVisible;
        public RectTransform RoomLoadingRect=>roomLoading.Rect;
        public AudioSettingsPanel AudioSettings {get;private set;}
        public ControlSettingsPanel ControlSettings {get;private set;}
        public LanguageSettingsPanel LanguageSettings {get;private set;}
        public GraphicsSettingsPanel GraphicsSettings {get;private set;}
        private bool SettingsOpen=>storyDialogue?.IsOpen==true || AudioSettings.IsOpen || ControlSettings.IsOpen || LanguageSettings.IsOpen || GraphicsSettings.IsOpen;
        public RectTransform MainMenuSoundRect=>mainMenu.SoundRect;
        public bool BlocksGameplayInput=>RoomPresentationPending || inventory.activeSelf || PauseMenu.IsOpen ||
            session.World?.campaign?.post?.HoldsInput(session.LocalActor)==true ||
            GraveOpening.Active(session.World?.campaign,session.LocalActor) is {tick:<GraveOpening.FirstLine} ||
            MentorVisit.Active(session.World?.campaign,session.LocalActor) is {tick:MentorVisit.Interlude} ||
            session.LocalActor is {down:false,health:>0} && session.World?.campaign?.council?.Includes(session.LocalActor)==true ||
            session.World?.campaign?.boarding?.Includes(session.LocalActor)==true ||
            session.World?.campaign?.departure?.Holds(session.LocalActor)==true ||
            CampaignMeeting.Local(session.World?.campaign,session.LocalActor)!=null ||
            session.LocalActor?.level=="begin" && session.World?.campaign?.lesson?.Holds(session.LocalActor.id)==true ||
            SettingsOpen || WorldMap.IsOpen || debugItems?.IsOpen==true;
        public bool InventoryOpen=>inventory.activeSelf;
        public bool BlocksPointerGameplay(Vector2 screenPosition)=>BlocksGameplayInput || containerPanel.PointerBlocked(screenPosition);
        public void CloseContainerForSprint(bool sprint,Vector2 movement)
        {if(sprint && movement.sqrMagnitude>0 && !BlocksGameplayInput) CloseContainer();}
        private string inventoryActorId;
        private int inventoryActorGeneration,inventoryActorLifecycle;
        private readonly TrialHud trialHud=new();
        private string statusLevel;
        private int statusPlayers=-1;
        private ActorFrameIndex actorIndex;
        internal readonly CampaignBossMeter BossMeter=new();
        internal Func<string,RoomLayout> VisibleRoom;
        private Text friendlyFireText,friendlyDecisionText;
        private bool? displayedFriendlyFire;
        private string displayedFriendlyDecision;
        public int PersonalInventoryRefreshCount {get;private set;}
        private CombatHud combatHud;
        private HudFeedbackView feedback;
        private GameObject quickActions;
        private readonly HudNotices notices=new();
        private readonly TunnelLessonHints lessons=new();
        internal TunnelOpeningView Opening {get; private set;}
        internal MentorVisitView Mentor {get; private set;}
        internal GraveOpeningView Grave {get; private set;}
        private Image sceneFade;
        private PersonalInventoryPanel personalItems;
        internal QuickSelectionView QuickSelection {get;private set;}
        internal void SetPipRadiation(float exposure,float ambient)=>personalItems?.Gauge.SetReading(exposure,ambient);
        internal void SetPipMap(Texture texture,ExplorationField field=null,bool refreshed=false)=>
            personalItems?.Information.SetMap(texture,field,refreshed);
        private ItemShortcutActions itemActions;
        public string PersonalSelectedItemId=>personalItems.SelectedItemId;
        public void ConfigureItemActions(ItemShortcutActions actions)
        {
            itemActions=actions??throw new ArgumentNullException(nameof(actions));
            itemActions.OpenKit=OpenCrafting;
            itemActions.OpenNote=id=>
            {
                if(!InventoryOpen)ToggleInventory();
                if(InventoryOpen)personalItems.OpenNote(id);
            };
            if(personalItems!=null) RefreshPersonalInventory();
        }
        public InventoryCategory PersonalCategory=>personalItems.Category;
        public RectTransform PersonalCategoryRect(InventoryCategory category)=>personalItems.CategoryRect(category);
        private InventoryAudio inventoryAudio;
        public RectTransform DepositRowRect(int index)=>personalItems.RowRect(index);
        public int PersonalPage=>personalItems.Page;
        public int PersonalFirstVisibleRow=>personalItems.FirstVisibleRow;
        public int PersonalPageSize=>personalItems.PageSize;
        public RectTransform PersonalNextRect=>personalItems.NextRect;
        public RectTransform PersonalPreviousRect=>personalItems.PreviousRect;
        public RectTransform DepositActionRect=>personalItems.DepositRect;
        public RectTransform UseItemRect=>personalItems.UseRect;
        public RectTransform InventoryWeaponRect(int index)=>personalItems.WeaponRect(index);
        public Action<string> EquipWeapon {get;set;}
        public Action<string> EquipWeaponItem {get;set;}
        public Action<string> UseItemShortcut {get;set;}
        private Text revival;
        public Func<float> RevivalProgress {get;set;}
        public Func<bool> RevivalPending {get;set;}
        public Func<float?> ReloadRemaining {get;set;}
        public Func<ActiveReloadClock> ReloadClock {get;set;}
        private ActiveReloadBarView reloadBar;
        private Button friendlyFire;
        private Button friendlyDecision;
        private Button leave;
        public WorldMapPanel WorldMap {get;private set;}
        public event Action HostRequested;
        public event Action<InventorySource> ContainerOpened;
        public event Action<string> JoinRequested;

        public void Initialize(CoopSession value,AudioPreferences audioPreferences=null,Camera worldCamera=null,InputPreferences input=null,CameraZoom zoom=null,ActorFrameIndex actors=null,AreaMusic music=null)
        {
            actorIndex=actors;
            if(disposed) throw new ObjectDisposedException(nameof(PrototypeHud),"Завершённый HUD нельзя инициализировать повторно.");
            session = value;
            GameLocalization.Initialize();
            inputPreferences=input??new InputPreferences(null);
            itemText=ItemTextCatalog.Load();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) throw new InvalidOperationException("Не найден системный шрифт Unity LegacyRuntime.ttf.");
            elements=new HudElements(font);
            inventoryArtwork=new InventoryArtwork();
            var canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280,720);
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            containerHint=new InteractionHint(transform,elements,()=>LocalActorArtworkBounds);
            audioPreferences??=new AudioPreferences(null);
            inventoryAudio=gameObject.AddComponent<InventoryAudio>();inventoryAudio.Initialize(audioPreferences);
            AudioSettings=new AudioSettingsPanel(transform,audioPreferences);
            ControlSettings=new ControlSettingsPanel(transform,elements,inputPreferences,zoom);
            if(Application.isPlaying)EnvironmentGraphics.Initialize();
            GraphicsSettings=new GraphicsSettingsPanel(transform,elements,inputPreferences,()=>PauseMenu?.PublishIntent());
            LanguageSettings=new LanguageSettingsPanel(transform,elements,()=>PauseMenu?.PublishIntent());
            var events = new GameObject("События интерфейса"); events.AddComponent<EventSystem>(); events.AddComponent<InputSystemUIInputModule>();
            sessionHud=SessionHudView.Create(transform);status=sessionHud.Status;
            inventoryButtonLabel=sessionHud.Inventory.GetComponentInChildren<Text>();
            menuButtonLabel=sessionHud.Menu.GetComponentInChildren<Text>();
            combatHud=new CombatHud(transform,weapon=>EquipWeapon?.Invoke(weapon),item=>EquipWeaponItem?.Invoke(item),slot=>
            {
                if(UseItemShortcut==null) {Debug.LogWarning("Не подключено действие быстрой клавиши: slot="+slot,this);return;}
                UseItemShortcut(slot);
            });
            quickActions=sessionHud.gameObject;
            feedback=HudFeedbackView.Create(transform);message=feedback.Notice;revival=feedback.Revival;
            reloadBar=ActiveReloadBarView.Create(transform,worldCamera);
            bool PlayedBefore()
            {
                if(characterLibrary==null || string.IsNullOrWhiteSpace(character.text))return false;
                try {return CharacterTimeRecord.Read(characterLibrary.ProfilePath(character.text))?.seconds>0;}
                catch(Exception error)
                {
                    Debug.LogWarning($"Не удалось проверить время игры персонажа {character.text} для подсказки сюжета: {error.Message}",this);
                    return false;
                }
            }
            modePanel=new WorldModePanel(transform,elements,StartNewWorld,PlayedBefore);
            mainMenu=new MainMenuPanel(transform,
                ()=>HostSelected(false),
                ()=>{if(SelectCharacter?.Invoke(character.text)==true) PrepareConnection(_=>JoinRequested?.Invoke(address.text));},
                ()=>ShowWorldPicker(0),()=>AudioSettings.Open(),modePanel.Open,ShowCharacterLibrary,()=>
                {
                    if(!NetworkSelected())return;
                    if(SelectCharacter?.Invoke(character.text)!=true) return;
                    PrepareConnection(_=>{session.ConfigureHostStartup(SessionStartupIntent.ChooseCopies());HostRequested?.Invoke();});
                },controls:ControlSettings.Open,language:LanguageSettings.Open,graphics:GraphicsSettings.Open,lobby:()=>HostSelected(true));
            var credit=elements.Label(mainMenu.Root.transform,()=>GameLocalization.Ui("ui.menu.unityCredit"),
                new Vector2(34,-207),new Vector2(400,28));
            credit.fontSize=17;
            credit.color=new Color32(255,215,42,255);
            lobby=mainMenu.Controls;selectedWorld=mainMenu.World;worldPickerButton=mainMenu.Worlds;hostButton=mainMenu.Host;
            selectedWorldPanel=mainMenu.Root.AddComponent<SelectedWorldPanel>();selectedWorldPanel.Initialize(selectedWorld,hostButton,()=>!newGameOperation.Busy && !session.CharacterSelectionLocked);
            newGameOperation=mainMenu.Root.AddComponent<BackgroundSaveOperation>();
            mainAccess=new WorldAccessPanel(elements,mainMenu.Root.transform,session,false);
            character=mainMenu.Character;address=mainMenu.Address;character.text=session.CharacterId??"pony-one";
            var inventoryView=InventoryWindowView.Create(transform);inventory=inventoryView.gameObject;
            containerWindow=ContainerWindowView.Create(transform);
            containerPanel=new FloatingContainerPanel(containerWindow,session,inventoryArtwork,worldCamera,()=>
            {RefreshPersonalInventory();PauseMenu?.PublishIntent();});
            var reservedAreas=new List<RectTransform>(combatHud.LayoutReservations) {
                (RectTransform)sessionHud.transform,(RectTransform)message.transform.parent,(RectTransform)revival.transform.parent};
            var containerReservations=reservedAreas.ToArray();
            containerLayoutReservations=Array.AsReadOnly(containerReservations);
            containerPanel.ConfigureArtworkLayout(containerReservations,()=>LocalActorArtworkBounds,()=>LocalWeaponArtworkBounds,()=>LocalHeldItemArtworkBounds,
                ()=>$"actor={session.LocalActor?.id??"не назначен"}, type={session.LocalActor?.actorType??"не назначен"}");
            inventory.SetActive(false);
            personalItems=new PersonalInventoryPanel(inventoryView.PersonalContents,session,ItemName,()=>0,weapon=>EquipWeapon?.Invoke(weapon),inventoryArtwork,item=>EquipWeaponItem?.Invoke(item),inventoryAudio.Page,itemText,()=>itemActions);
            Opening=new TunnelOpeningView(transform,elements);
            Mentor=new MentorVisitView(transform,elements);
            Grave=new GraveOpeningView(transform,elements);
            sceneFade=elements.Panel(transform,"Затемнение сцены",Vector2.zero,Vector2.zero).GetComponent<Image>();
            var fadeRect=sceneFade.rectTransform;
            fadeRect.anchorMin=Vector2.zero;fadeRect.anchorMax=Vector2.one;
            fadeRect.offsetMin=fadeRect.offsetMax=Vector2.zero;
            sceneFade.raycastTarget=false;
            sceneFade.gameObject.SetActive(false);
            storyDialogue=new CampaignDialoguePanel(transform,elements,session,music);
            personalItems.Information.OpenDialogue=storyDialogue.Open;
            combatHud.Observed+=personalItems.Information.Observe;
            QuickSelection=new QuickSelectionView(transform,elements,itemText);
            var pauseView=PauseMenuView.Create(transform);
            pauseAccess=new WorldAccessPanel(elements,pauseView.Panel.transform,session,true);
            pauseMenuLayer=pauseView.transform;
            friendlyFire=pauseView.FriendlyFire;friendlyFire.onClick.AddListener(()=>
            {
                if(Mirror.NetworkServer.active)session.SetFriendlyFire(!session.World.friendlyFire);
                else {session.Handoff.Toggle();ShowHostConsent();}
            });
            friendlyDecision=pauseView.FriendlyDecision;friendlyDecision.onClick.AddListener(()=>
                session.SetFriendlyFireDecision(session.World.friendlyFireDecision==FriendlyFireDecision.Victim?FriendlyFireDecision.Attacker:FriendlyFireDecision.Victim));
            friendlyDecision.gameObject.SetActive(false);
            friendlyFireText=friendlyFire.GetComponentInChildren<Text>();friendlyDecisionText=friendlyDecision.GetComponentInChildren<Text>();
            leave=pauseView.Leave;leave.onClick.AddListener(session.Handoff.Leave);
            friendlyFire.gameObject.SetActive(false);leave.gameObject.SetActive(false);
            WorldMap=new WorldMapPanel(transform,session);
            session.Changed += Refresh;
            session.SessionStopped+=RefreshAfterSessionStop;
            session.Notice += ShowMessage;
            SessionMods=new SessionModPanel(transform,elements,session);
            NetworkLobby=new WorldLobbyPanel(transform,session,Refresh);
            CharacterContent=new CharacterContentPanel(transform,elements,session);
            PauseMenu=new PauseMenu(pauseView,session,()=>inventory.activeSelf || ContainerOpen,()=>AudioSettings.Open(),
                ()=>WorldMap.IsOpen || debugItems?.IsOpen==true || LanguageSettings.IsOpen || GraphicsSettings.IsOpen,ControlSettings.Open,LanguageSettings.Open,GraphicsSettings.Open);
            GameLocalization.Changed+=RefreshLanguage;
            debugItems=new DebugItemsPanel(DebugItemsView.Create(transform),session,inventoryArtwork,ItemName,()=>PauseMenu.PublishIntent(),MemoryStyle);
            WorldMap.StateChanged+=PauseMenu.PublishIntent;
            sessionHud.Inventory.onClick.AddListener(ToggleInventory);
            sessionHud.Menu.onClick.AddListener(ToggleMenu);
            roomLoading=RoomLoadingView.Create(transform,font,pauseMenuLayer);
            inputPreferences.Changed+=RefreshBindingLabels;
            RefreshBindingLabels();
            Refresh();
            LocalizationFonts.ApplyTree(transform);
            LanguageSettings.RefreshFonts();
        }

        private void RefreshBindingLabels()
        {
            var keys=inputPreferences.Current;
            inventoryButtonLabel.text=Remains.Content.GameLocalization.Format("source.PrototypeHud.779d71e44a18fa09", $"Инвентарь · {keys.Label(PlayerBinding.Inventory)}", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs");
            menuButtonLabel.text=Remains.Content.GameLocalization.Format("source.PrototypeHud.b92e70e1a33f251e", $"Меню · {keys.Label(PlayerBinding.Menu)}", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs");
            containerHint.SetInteractKey(keys.Label(PlayerBinding.Interact));
            combatHud.SetBindings(keys);
            personalItems.SetBindings(keys);
            personalItems.Information.Bindings=keys;
            storyDialogue.Bindings=keys;
            PauseMenu.SetBindings(keys);
        }

        // Explicit presentation events own this flag; loading is not a pause request.
        public void SetRoomPresentationPending(bool pending)
        {
            if(session==null || ReferenceEquals(roomLoading,null))
                throw new InvalidOperationException("Загрузка локации: HUD ещё не инициализирован.");
            // Initialized, but its loading view is already destroyed: application shutdown destroys HUD children in
            // any order, and a lighting release reaching here then has no interface left to publish to.
            if(roomLoading==null) return;
            bool next=pending && (session.LocalActor!=null || session.EntryPreparation.ClientPending);
            if(roomPresentationPending==next) return;
            roomPresentationPending=next;statusLevel=null;
            if(next)
            {
                inventory.SetActive(false);CloseContainer();WorldMap.Close();
                PauseMenu.PublishIntent();
            }
            Refresh();
        }
        private void RefreshRoomLoading()
        {
            if(session.LocalActor==null && !session.EntryPreparation.ClientPending) roomPresentationPending=false;
            bool visible=RoomPresentationPending;
            if(roomLoading.IsVisible==visible) return;
            roomLoading.SetVisible(visible);
        }

        public void ConfigureCharacters(CharacterLibrary library,bool hideUncreatedSelection)
        {
            characterLibrary=library;
            if(hideUncreatedSelection && !System.IO.File.Exists(System.IO.Path.Combine(library.ProfilePath(session.CharacterId),"character.json")))
                character.text="";
        }
        internal WorldModePanel Modes=>modePanel;
        internal CampaignDialoguePanel Dialogue=>storyDialogue;
        internal float SceneDarkness=>sceneFade.isActiveAndEnabled?sceneFade.color.a:0;
        private WorldModePanel modePanel;
        private CampaignDialoguePanel storyDialogue;
        internal MainMenuPanel Menu=>mainMenu;
        private bool NetworkSelected()
        {
            if(session.Access.Selected!=AccessMode.Solo)return true;
            ShowMessage(GameLocalization.Ui("ui.access.choose"));
            return false;
        }
        private void HostSelected(bool gather)
        {
            if(gather && !NetworkSelected())return;
            if(SelectCharacter?.Invoke(character.text)!=true) return;
            PrepareConnection(copy=>
            {
                if(copy==null){session.CancelJoinSelection();modePanel.Open(gather);return;}
                session.ConfigureHostStartup(SessionStartupIntent.Continue(copy,gather));
                HostRequested?.Invoke();
            },true);
        }
        private void StartNewWorld(WorldMode mode,bool gather)
        {
            if(SelectCharacter?.Invoke(character.text)!=true) return;
            if(newGameOperation.Busy) return;
            session.BeginJoinSelection();
            var store=session.Saves;mainMenu.SetActionsBusy(true);selectedWorldPanel.SetPending(Remains.Content.GameLocalization.UiText("source.PrototypeHud.e314c97693889a30", "Подготовка нового мира…", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeHud.e314c97693889a30", "Подготовка нового мира…", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));
            newGameOperation.Run(_=>{store.RecoverPendingPair();new WorldLibrary(store).PrepareNewGame();return true;},_=>
            {mainMenu.SetActionsBusy(false);RefreshSelectedWorld();ShowMessage("");session.ConfigureHostStartup(SessionStartupIntent.NewWorld(mode,gather));HostRequested?.Invoke();},error=>
            {session.CancelJoinSelection();mainMenu.SetActionsBusy(false);RefreshSelectedWorld();ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeHud.2e4fa696a06810bf", "Не удалось создать новую игру: ", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs")+error.Message);Debug.LogError(error);});
        }
        private void PrepareConnection(Action<RecoverySnapshot> start,bool readSelected=false)
        {
            if(newGameOperation.Busy || Mirror.NetworkClient.active || Mirror.NetworkServer.active) return;
            session.BeginJoinSelection();
            var store=session.Saves;mainMenu.SetActionsBusy(true);
            selectedWorldPanel.SetPending(Remains.Content.GameLocalization.UiText("source.PrototypeHud.d8a91258784388d3", "Подготовка общей библиотеки миров…", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));
            newGameOperation.Run(_=>{store.RecoverPendingPair();store.EnsureWorldLibrary();return readSelected?store.SelectedSnapshot():null;},copy=>
            {mainMenu.SetActionsBusy(false);RefreshSelectedWorld();start(copy);},error=>
            {
                session.CancelJoinSelection();mainMenu.SetActionsBusy(false);RefreshSelectedWorld();
                ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeHud.89857995e1e2da6d", "Не удалось подготовить библиотеку миров: ", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs")+error.Message);Debug.LogError(error);
            });
        }
        public void ShowCharacterLibrary()
        {
            if(characterLibrary==null) {ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeHud.09a5bf0a5796f508", "Библиотека персонажей ещё не подключена.", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));return;}
            if(Characters!=null || session.LocalActor!=null || newGameOperation.Busy || session.CharacterSelectionLocked) return;
            mainMenu.SetActionsBusy(true);
            Characters=CharacterLibraryPanel.Open(transform,characterLibrary,inventoryArtwork,session.CharacterId,name=>
            {
                if(SelectCharacter?.Invoke(name)!=true) return false;
                character.text=name;RefreshSelectedWorld();return true;
            },()=>{Characters=null;mainMenu.SetActionsBusy(false);RefreshSelectedWorld();},name=>{if(character.text==name) character.text="";});
        }

        public void ToggleMenu()
        {
            if(storyDialogue.IsOpen){storyDialogue.Escape();return;}
            if(GraphicsSettings.IsOpen) {GraphicsSettings.Close();return;}
            if(LanguageSettings.IsOpen) {LanguageSettings.Close();return;}
            if(ControlSettings.IsOpen) {ControlSettings.Cancel();return;}
            if(Characters!=null) {Characters.Close();return;}
            if(debugItems?.IsOpen==true) {debugItems.Close();return;}
            if(AudioSettings.IsOpen) {AudioSettings.Cancel();return;}
            if(WorldMap.IsOpen) {WorldMap.Close();return;}
            if(InventoryOpen) {ToggleInventory();CloseContainer();return;}
            if(ContainerOpen) {CloseContainer();return;}
            PauseMenu.Toggle();
        }
        public void OpenCrafting(CraftingStation point)
        {
            if(InventoryOpen && !point.Portable) return;
            if(!InventoryOpen) ToggleInventory();
            if(InventoryOpen) personalItems.OpenCrafting(point);
        }
        public void OpenPipPage(PipShortcut target)
        {
            if(target==PipShortcut.None || RoomPresentationPending || SettingsOpen || PauseMenu.IsOpen ||
                WorldMap.IsOpen || debugItems?.IsOpen==true)return;
            if(!InventoryOpen)ToggleInventory();
            if(InventoryOpen)personalItems.OpenPage(target);
        }
        public void ToggleInventory() {if(RoomPresentationPending || SettingsOpen || PauseMenu.IsOpen || debugItems?.IsOpen==true) return;if(WorldMap.IsOpen) WorldMap.Close();personalItems.EndCrafting();personalItems.CloseStatus();inventoryAudio.Toggle();inventory.SetActive(!inventory.activeSelf);if(inventory.activeSelf) inventory.transform.SetAsLastSibling();Refresh();PauseMenu.PublishIntent();}
        public void OpenContainer() {if(!ContainerOpen) ToggleContainer();}
        public void ToggleContainer()
        {
            if(ContainerOpen) {CloseContainer();return;}
            if(RoomPresentationPending || SettingsOpen || PauseMenu.IsOpen || session.Travel.Pending || session.LocalActor is not {down:false}) return;
            var target=CurrentInteraction;
            if(target.kind!=InteractionKind.Container) {ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeHud.f1e34fb3c0a5a28c", "Курсор не выбрал доступный контейнер.", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));return;}
            OpenContainer(target.id);
        }
        public void OpenContainer(string id)
        {
            if(RoomPresentationPending || SettingsOpen || PauseMenu.IsOpen || session.Travel.Pending || session.LocalActor is not {down:false}) return;
            var source=InventorySource.Resolve(session.World,id);
            if(source?.HasSkillLock==true) {session.RequestContainerUnlock(source);return;}
                if(source?.IsLooseItem==true) {ShowMessage(Remains.Content.GameLocalization.Format("source.PrototypeHud.fcc4e69f0e39d36e", $"Свободная вещь подбирается по {inputPreferences.Current.Label(PlayerBinding.Interact)} целиком.", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));return;}
            if(!ContainerAccess.Accessible(session.LocalActor,source,session.Rules.Loot,session.Rules.Deposit))
            {ShowMessage(Remains.Content.GameLocalization.UiText("source.PrototypeHud.5ed361a0a987f983", "Контейнер больше недоступен.", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));return;}
            if(!containerPanel.Open(source.id)) return;
            inventoryAudio.Toggle();ContainerOpened?.Invoke(source);Refresh();PauseMenu.PublishIntent();
        }
        public void CloseContainer()
        {
            containerPanel.Close();
        }
        public RectTransform FriendlyFireButtonRect=>friendlyFire.GetComponent<RectTransform>();
        public RectTransform FriendlyDecisionButtonRect=>friendlyDecision.GetComponent<RectTransform>();
        public bool FriendlyDecisionInteractable=>friendlyDecision.interactable;
        public RectTransform ContainerSlotRect(int index)=>containerPanel.SlotRect(index);
        public void ShowMessage(string text)
        {
            notices.Show(text,Time.unscaledTime);LayoutNotice();
            if(mainMenu!=null) mainMenu.Notice.text=text;
        }
        private void LayoutNotice()
        {
            message.text=notices.Text;
            feedback.LayoutNotice(inventory.activeSelf);
        }
        private void Refresh()
        {
            var actor = session.LocalActor;
            RefreshRoomLoading();
            mainMenu.Root.SetActive(actor==null);
            storyDialogue?.Observe(actor!=null && !RoomPresentationPending && !InventoryOpen && !PauseMenu.IsOpen && !SettingsOpen && !WorldMap.IsOpen);
            if(actor==null) mainMenu.SetActionsBusy(newGameOperation.Busy || session.CharacterSelectionLocked);
            if(inventoryActorId!=actor?.id || actor!=null && (inventoryActorGeneration!=actor.generation || inventoryActorLifecycle!=actor.lifecycleSequence))
            {
                if(inventory.activeSelf || ContainerOpen)
                    Debug.Log($"Окна инвентаря закрыты при смене состояния персонажа: прежнее={inventoryActorId}:{inventoryActorGeneration}:{inventoryActorLifecycle}, текущее={actor?.id}:{actor?.generation}:{actor?.lifecycleSequence}, container={containerPanel.Source?.id}.");
                inventoryActorId=actor?.id;inventoryActorGeneration=actor?.generation??0;inventoryActorLifecycle=actor?.lifecycleSequence??0;inventory.SetActive(false);containerPanel.Close();
            }
            RefreshGameplayHud(actor);
            if(!RoomPresentationPending && trialHud.Refresh(session.World,actor?.level,out var trialNotice))
            {
                statusLevel=null;
                if(trialNotice!=null || trialHud.Title==null)notices.ShowTrial(trialNotice,Time.unscaledTime);
            }
            if(notices.NewDelivery(actor==null?null:session.World))
                notices.Show(GameLocalization.Text("info:refill[0]/n[0]","Новые товары у торговцев",nameof(PrototypeHud)),Time.unscaledTime);
            LayoutNotice();
            // The pause panel owns its visibility. Combat widgets disappear while it is open.
            friendlyDecision.gameObject.SetActive(actor!=null && Mirror.NetworkServer.active);
            friendlyFire.gameObject.SetActive(actor!=null);
            if (actor == null)
            {statusLevel=null;statusPlayers=-1;containerHint.Refresh(null,false);lobby.SetActive(!session.Lobby.ClientWaiting);RefreshSelectedWorld(false);inventory.SetActive(false);friendlyFire.gameObject.SetActive(false);leave.gameObject.SetActive(false);status.text=Remains.Content.GameLocalization.UiText("source.PrototypeHud.6cc7f7410c83b39b", "Подключение не установлено", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs");return;}
            worldDescriptionDirty=true;
            lobby.SetActive(false);
            leave.gameObject.SetActive(actor!=null);
            if(!Mirror.NetworkServer.active)
            {
                if(displayedFriendlyFire!=null || displayedConsent!=session.Handoff.Willing)ShowHostConsent();
            }
            else if(displayedFriendlyFire!=session.World.friendlyFire)
            {displayedFriendlyFire=session.World.friendlyFire;friendlyFireText.text=Remains.Content.GameLocalization.UiText("source.PrototypeHud.e87da19d2218986d", "Дружественный огонь: ", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs")+(session.World.friendlyFire?Remains.Content.GameLocalization.UiText("source.PrototypeHud.35cfe273a48c034a", "включён", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"):Remains.Content.GameLocalization.UiText("source.PrototypeHud.2d2d65e8e86a39f0", "выключен", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));}
            friendlyDecision.interactable=session.World.friendlyFire;
            if(displayedFriendlyDecision!=session.World.friendlyFireDecision)
            {displayedFriendlyDecision=session.World.friendlyFireDecision;friendlyDecisionText.text=Remains.Content.GameLocalization.UiText("source.PrototypeHud.fbc726de644a4fa6", "Прямое попадание:\nрешает ", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs")+(session.World.friendlyFireDecision==FriendlyFireDecision.Attacker?Remains.Content.GameLocalization.UiText("source.PrototypeHud.513af71abdd5e829", "атакующий", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"):Remains.Content.GameLocalization.UiText("source.PrototypeHud.bbd47bafb78f37e6", "пострадавший", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"));}
            // Standalone HUD previews have no runtime simulation index.
            int players=SessionHudView.CountPlayers(actorIndex?.Players??session.World.actors);
            if(statusLevel!=actor.level || statusPlayers!=players)
            {statusLevel=actor.level;statusPlayers=players;
                sessionHud.ShowLocation(actor.level,players,RoomPresentationPending?null:trialHud.Title,trialHud.Counter);
            }
            containerPanel.Refresh();
            RefreshPersonalInventory();
        }
        private bool? displayedConsent;
        private void ShowHostConsent()
        {
            displayedFriendlyFire=null;
            displayedConsent=session.Handoff.Willing;
            friendlyFireText.text=session.Handoff.Willing
                ?GameLocalization.UiText("handoff.allow","Принять мир при выходе хоста — да",nameof(PrototypeHud))
                :GameLocalization.UiText("handoff.deny","Принять мир при выходе хоста — нет",nameof(PrototypeHud));
        }
        private void RefreshAfterSessionStop()
        {
            // The early state-clear event still hides gameplay. Refresh the menu
            // again only after network shutdown and the final save writes are done.
            worldDescriptionDirty=true;
            Refresh();
        }
        private void RefreshPersonalInventory()
        {
            if(!inventory.activeSelf || personalItems==null) return;
            PersonalInventoryRefreshCount++;personalItems.Refresh(containerPanel.Source);
        }
        private void RefreshSelectedWorld(bool force=true)
        {
            if(!force && !worldDescriptionDirty && ReferenceEquals(describedStore,session.Saves)) return;
            describedStore=session.Saves;worldDescriptionDirty=false;
            selectedWorldPanel.Refresh(session.Saves);
        }

        private void ShowWorldPicker(int page)
        {
            RefreshSelectedWorld();
            if(worldPicker!=null) Destroy(worldPicker);
            worldChoices.Clear();
            var view=WorldPickerView.Create(transform);worldPicker=view.gameObject;
            var panel=worldPicker.AddComponent<WorldPickerPanel>();
            panel.Initialize(view,session.Saves,page,worldChoices,()=>RefreshSelectedWorld(),ShowMessage);
        }

        private string ItemName(string id)=>itemText.Name(id,"PrototypeHud.ItemName");

        private void RefreshInteractionHint()
        {
            var actor=session.LocalActor;
            bool show=actor!=null && !ContainerOpen && !BlocksGameplayInput;
            var interaction=actor==null?default:CurrentInteraction;
            if(interaction.kind is InteractionKind.Map or InteractionKind.Exit)
                containerHint.Refresh(session.Travel.Find(interaction.id,actor.level),show,actor,session.World,MechanismProgress?.Invoke(interaction)??0);
            else if(interaction.kind==InteractionKind.Door)
            {
                var selected=session.World.FindDoor(interaction.id);
                containerHint.Refresh(selected,show,actor,interaction.holdSeconds,MechanismProgress?.Invoke(interaction)??0);
            }
            else if(interaction.kind==InteractionKind.Revival)
                containerHint.RefreshRevival(session.World.Find(interaction.id),show,actor);
            else if(interaction.kind==InteractionKind.Panel)
                containerHint.RefreshPanel(interaction.panel,show,actor,MechanismProgress?.Invoke(interaction)??0);
            else if(interaction.kind==InteractionKind.Mechanism)
            {
                MechanismButtonState selected=null;foreach(var button in session.World.mechanismButtons) if(button.id==interaction.id) {selected=button;break;}
                containerHint.RefreshMechanism(selected,interaction.bounds,show,actor,MechanismProgress?.Invoke(interaction)??0,MechanismPending?.Invoke(interaction.id)==true);
            }
            else if(interaction.kind==InteractionKind.Mine)
                containerHint.RefreshMine(session.World.mines.Exists(mine=>mine.id==interaction.id),interaction.bounds,show,actor,session.Mines.Pending);
            else if(interaction.kind==InteractionKind.Hazard)
            {
                var hazard=session.World.hazards.Find(h=>h.id==interaction.id);
                containerHint.RefreshHazard(hazard,interaction.bounds,show,actor,session.Hazards.Pending);
            }
            else if(interaction.kind==InteractionKind.Craft)
                containerHint.RefreshAction(interaction.station.Title,interaction.bounds,show,actor,false);
            else if(interaction.kind==InteractionKind.Bed)
                containerHint.RefreshAction(Remains.Content.GameLocalization.UiText("source.PrototypeHud.6b25c9eb2bd785b0", "лечь на ", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs")+BedLabel(actor,interaction.id),interaction.bounds,show,actor,false);
            else containerHint.RefreshSource(interaction.kind is InteractionKind.Container or InteractionKind.Pickup?
                InventorySource.Resolve(session.World,interaction.id):null,show,actor,PickupPending?.Invoke()==true,session.Rules.Loot,session.World);
            containerHint.Highlight(interaction,show);
        }
        // Readiness may change after Update, before the first ready camera frame.
        // Events and frame updates must publish the same complete personal/session HUD.
        private void RefreshGameplayHud(ActorState actor)
        {
            bool ready=actor!=null && !RoomPresentationPending && !inventory.activeSelf && !PauseMenu.IsOpen && !WorldMap.IsOpen;
            Opening?.Refresh(session,ready && !SettingsOpen);
            var visit=MentorVisit.Active(session.World?.campaign,actor);
            Mentor?.Refresh(session,visit,ready && (!SettingsOpen || storyDialogue?.Current==MentorVisit.Second));
            var grave=GraveOpening.Active(session.World?.campaign,actor);
            Grave?.Refresh(session,grave,ready && (!SettingsOpen || storyDialogue?.Current==GraveOpening.Dialogue));
            var council=session.World?.campaign?.council;
            bool attending=council?.Includes(actor)==true && !actor.down && actor.health>0;
            var boarding=session.World?.campaign?.boarding;
            bool embarking=boarding?.Includes(actor)==true;
            bool fading=ready && !SettingsOpen && (attending && council.phase!=CouncilVisit.Phase.Talking ||
                embarking && boarding.phase==ThunderBoarding.Phase.Pulling);
            if(fading && embarking)
            {
                float darkness=session.LevelTime.HasLocal(ThunderBoarding.Level)
                    ?boarding.Darkness(session.LevelTime.ReadSceneTime(ThunderBoarding.Level)):0;
                sceneFade.color=new Color(0,0,0,darkness);
            }
            else if(fading)
            {
                int tick=session.LevelTime.HasLocal(CouncilVisit.Level)?council.Tick(session.LevelTime.ReadSceneTime(CouncilVisit.Level)):0;
                sceneFade.color=new Color(0,0,0,council.Darkness(tick));
            }
            if(sceneFade.gameObject.activeSelf!=fading)sceneFade.gameObject.SetActive(fading);
            bool show=ready && !attending && !embarking && visit is not {tick:MentorVisit.Interlude} && grave is not {tick:<GraveOpening.FirstLine} &&
                !TunnelOpening.Protected(session.World?.campaign,actor);
            float boss=show && session.World?.campaign!=null
                ?BossMeter.Fraction(actorIndex,actor,VisibleRoom?.Invoke(actor.level)):0;
            combatHud.Refresh(actor,show,ReloadRemaining?.Invoke(),session.Sats,boss,session.World?.campaign?.phoenix,session.World);
            reloadBar.Refresh(ReloadClock?.Invoke(),show?LocalActorArtworkBounds:null,show && !actor.down);
            quickActions.SetActive(show);
            status.transform.parent.gameObject.SetActive(show);
        }
        private void Update()
        {
            using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("PrototypeHud.Update");
            var keyboard=Keyboard.current;
            bool focused=Application.isFocused;
            if(ControlSettings.ConsumesKeyboard)
            {if(focused) ControlSettings.ReadKeyboard(keyboard);}
            else if(session.LocalActor==null && focused && inputPreferences.Current.Pressed(keyboard,PlayerBinding.Menu))
            {
                if(modePanel.IsOpen) modePanel.Close();
                else if(Characters!=null || GraphicsSettings.IsOpen) ToggleMenu();
                else if(LanguageSettings.IsOpen) LanguageSettings.Close();
                else if(AudioSettings.IsOpen) AudioSettings.Cancel();
            }
            if(focused && EnvironmentGraphics.Quick && session.LocalActor!=null && !BlocksGameplayInput && !ContainerOpen &&
                inputPreferences.Current.Pressed(keyboard,PlayerBinding.Graphics)) EnvironmentGraphics.Toggle();
            if(debugItems!=null && debugItems.WatchWord(keyboard,PauseMenu.IsOpen && focused && !ControlSettings.ConsumesKeyboard && !LanguageSettings.IsOpen && !GraphicsSettings.IsOpen)) {PauseMenu.Toggle();debugItems.Open();}
            WorldMap.Tick();
            string hint=lessons.Observe(session.World,session.LocalActor,!RoomPresentationPending && !InventoryOpen &&
                !SettingsOpen && !PauseMenu.IsOpen && !WorldMap.IsOpen && !ContainerOpen && debugItems?.IsOpen!=true,out bool skills);
            if((storyDialogue?.IsOpen==true || session.LocalActor?.level!="begin" || skills || InventoryOpen) &&
                notices.DismissLesson(Time.unscaledTime))LayoutNotice();
            if(skills)OpenPipPage(PipShortcut.Skills);
            if(hint!=null)
            {
                var bindings=inputPreferences.Current;
                string text=CampaignText.Read($"txt:{hint}[0]/n[0]");
                notices.ShowLesson(hint==TunnelLessonHints.Walk
                    ?TunnelLessonHints.WalkText(text,bindings.Label(PlayerBinding.Left),bindings.Label(PlayerBinding.Right))
                    :TunnelLessonHints.Format(text,bindings.Label(PlayerBinding.Jump)),Time.unscaledTime);
                LayoutNotice();
            }
            if(InventoryOpen)personalItems?.RefreshEffects();
            RefreshInteractionHint();
            RefreshGameplayHud(session.LocalActor);
            if(notices.Expire(Time.unscaledTime))LayoutNotice();
            message.transform.parent.gameObject.SetActive(session.LocalActor!=null && !RoomPresentationPending && !string.IsNullOrEmpty(notices.Text));
            if(revival==null) return;
            float progress=RevivalProgress?.Invoke() ?? 0;
            revival.text=RevivalPending?.Invoke()==true?Remains.Content.GameLocalization.UiText("source.PrototypeHud.f72bd7697d967d86", "Ожидаем подтверждения поднятия…", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"):
                progress>0?Remains.Content.GameLocalization.Format("source.PrototypeHud.bc0075ceb0c0b8d6", $"Поднимаем союзника: {progress:P0} · удерживайте {inputPreferences.Current.Label(PlayerBinding.Interact)}", "RemainsUnity/Assets/Remains/Presentation/PrototypeHud.cs"):"";
            revival.transform.parent.gameObject.SetActive(!RoomPresentationPending && !string.IsNullOrEmpty(revival.text));
        }
        // Runtime destruction and detached Editor owners share one teardown path.
        // EditMode DestroyImmediate does not promise MonoBehaviour.OnDestroy.
        public void Dispose()
        {
            if(disposed) return;
            disposed=true;enabled=false;
            mainAccess?.Dispose();pauseAccess?.Dispose();
            NetworkLobby?.Dispose();
            LanguageSettings?.Dispose();GameLocalization.Changed-=RefreshLanguage;
            foreach(var label in GetComponentsInChildren<LocalizedUiText>(true))label.Release();
            containerHint?.Dispose();
            if(inputPreferences!=null) inputPreferences.Changed-=RefreshBindingLabels;
            if(session is not null)
            {session.Changed-=Refresh;session.SessionStopped-=RefreshAfterSessionStop;session.Notice-=ShowMessage;}
            if(WorldMap!=null && PauseMenu!=null) WorldMap.StateChanged-=PauseMenu.PublishIntent;
        }
        private void OnDestroy()=>Dispose();
        private void LateUpdate() {using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("PrototypeHud.LateUpdate");containerPanel?.Step(RoomPresentationPending || InventoryOpen || PauseMenu.IsOpen || SettingsOpen || WorldMap.IsOpen);}
        private void RefreshLanguage()
        {
            if(disposed)return;
            statusLevel=null;statusPlayers=-1;displayedConsent=displayedFriendlyFire=null;displayedFriendlyDecision=null;
            combatHud?.RefreshLanguage();
            selectedWorldPanel?.RefreshLanguage();containerHint?.InvalidateLanguage();
            LocalizationFonts.ApplyTree(transform);LanguageSettings.RefreshFonts();Opening?.Redraw();Mentor?.Redraw();Grave?.Redraw();storyDialogue?.Draw();RefreshBindingLabels();Refresh();WorldMap.Refresh();
        }
        private static void ApplyOriginalImage(Image image,string key,bool filled)
        {
            var texture=GameAssets.Load<Texture2D>("Original/Hud/"+key);
            if(texture==null) throw new InvalidOperationException($"Не найдена графика интерфейса: {key}.");
            image.color=Color.white;
            image.sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(0.5f,0.5f));
            image.type=filled?Image.Type.Filled:Image.Type.Simple;
            image.fillMethod=Image.FillMethod.Horizontal;image.fillOrigin=0;
        }

        private GameObject Panel(Transform parent,string title,Vector2 position,Vector2 size)=>elements.Panel(parent,title,position,size);
        private Text Label(Transform parent,string content,Vector2 position,Vector2 size)=>elements.Label(parent,content,position,size);
        private Button Button(Transform parent,string content,Vector2 position,Vector2 size,Action action)=>elements.Button(parent,content,position,size,action);
        private InputField Input(Transform parent,Vector2 position)=>elements.Input(parent,position);
    }
}




