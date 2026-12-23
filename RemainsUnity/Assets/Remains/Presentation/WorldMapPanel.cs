using System.Globalization;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class WorldMapPanel
    {
        private readonly CoopSession session;
        private readonly WorldMapView view;
        private readonly System.Collections.Generic.Dictionary<string,UnityEngine.UI.Button> destinations=new();
        private static readonly string[] StoryLands={"nio","raiders","core","garages","mane","mtn","canter","src","minst","mbase","bunker","covert","workshop","hql","post","encl","comm","pi","art","pi_atk","pis","thunder","grave","begin","surf"};
        private readonly LiftView lift;
        private readonly VisitedFactoryButtons visited;
        private TravelPoint source;
        private bool selected,showingPending;
        private string region;
        private void SelectDestination(string land)
        {
            selected=true;
            region=land=="bunker"?BunkerVisits.Destination(session.World):land;
            Refresh();
        }
        public static string RegionName(string land)=>WorldFactories.Stage(land)>0?
            RegionName(WorldFactories.BaseRegion(land))+" · "+(WorldFactories.Stage(land)+1).ToString(CultureInfo.InvariantCulture):
            WorldFactories.IsRegion(land) && land is not (WorldFactories.Sewer or WorldFactories.Stable)?
            CampaignText.Read($"map:{WorldFactories.LandEntry(land)}[0]/n[0]"):GameLocalization.Text($"map:random_{land}[0]/n[0]",
            land==WorldFactories.Sewer?"Канализация":"Заброшенное Стойло","WorldMapPanel");
        private static string RegionInfo(string land)=>land is "pi_atk" or "pis" or "thunder" or "grave"?string.Empty:WorldFactories.IsRegion(land) && land is not (WorldFactories.Sewer or WorldFactories.Stable)?
            CampaignText.Read($"map:{WorldFactories.LandEntry(land)}[0]/info[0]"):GameLocalization.Text($"map:random_{land}[0]/info[0]",
            land==WorldFactories.Sewer?
            "Сточные тоннели, заполненные нечистотами, токсичными и радиоактивными отходами. Здесь находится логово различных монстров, особую опасность среди которых представляют дикие гули. Многие проходы и помещения затоплены.":
            "Жители этого Стойла погибли много лет назад, а оставшиеся в живых превратились в диких гулей. Особую опасность представляют охранные роботы и турели.","WorldMapPanel");
        private void RefreshRegion(UnityEngine.UI.Button button,string land)
        {
            bool available=TravelRules.RegionOnMap(session.World,source,land=="bunker"?BunkerVisits.Destination(session.World):land);
            button.gameObject.SetActive(available);
            if(!available)return;
            OriginalButtonStyle.SetSelected(button,WorldFactories.BaseRegion(region)==land);
        }
        public event System.Action StateChanged;
        public bool IsOpen=>view.gameObject.activeSelf || lift.gameObject.activeSelf;
        internal RectTransform CampaignRect(string land)=>destinations[land].GetComponent<RectTransform>();

        private static void Position(UnityEngine.UI.Button button,int index)
        {
            const float width=242;
            var rect=button.GetComponent<RectTransform>();
            rect.anchoredPosition=new Vector2(30+index/14*252,-75-index%14*37);
            rect.sizeDelta=new Vector2(width,37);
            var label=button.GetComponentInChildren<UnityEngine.UI.Text>(true);
            label.rectTransform.sizeDelta=new Vector2(width-10,35);
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=11;
            label.resizeTextMaxSize=18;
        }
        public RectTransform FactoryRect=>view.Factory.GetComponent<RectTransform>();
        public RectTransform TravelRect=>view.Travel.GetComponent<RectTransform>();
        public bool CanTravel=>view.Travel.interactable;
        public WorldMapPanel(Transform parent,CoopSession session)
        {
            this.session=session;view=WorldMapView.Create(parent);
            int slot=3;
            foreach(string land in StoryLands)
            {
                var button=Object.Instantiate(view.Stable,view.Stable.transform.parent,false);
                // Only one leg of an interrupted introduction is ever available.
                Position(button,WorldFactories.IsTraining(land)?StoryLands.Length+1:slot++);
                LocalizedUiText.Bind(button.GetComponentInChildren<UnityEngine.UI.Text>(true),()=>RegionName(land));
                button.onClick.AddListener(()=>SelectDestination(land));
                destinations.Add(land,button);
            }
            lift=LiftView.Create(parent,session,Close);
            visited=new VisitedFactoryButtons(view);
            // The authored region buttons share the factory button style, not its localization key.
            LocalizedUiText.Bind(view.Sewer.GetComponentInChildren<UnityEngine.UI.Text>(true),()=>RegionName(WorldFactories.Sewer));
            LocalizedUiText.Bind(view.Stable.GetComponentInChildren<UnityEngine.UI.Text>(true),()=>RegionName(WorldFactories.Stable));
            LocalizedUiText.Bind(view.VisitedLabel,()=>GameLocalization.UiText("source.WorldMapPanel.b929e90358965481", "\n\nПосещённые: ", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs").Trim());
            view.Factory.onClick.AddListener(()=>SelectDestination(null));
            view.Sewer.onClick.AddListener(()=>SelectDestination(WorldFactories.Sewer));
            view.Stable.onClick.AddListener(()=>SelectDestination(WorldFactories.Stable));
            view.Close.onClick.AddListener(Close);
            view.Travel.onClick.AddListener(()=>
            {
                if(!selected || source==null)return;
                if(region!=null)session.Travel.RequestRegion(source.id,region);
                else if(TryNumber(out int index))session.Travel.RequestFactory(source.id,index);
            });
            view.Description.resizeTextForBestFit=true;
            view.Description.resizeTextMinSize=12;
            view.Description.resizeTextMaxSize=view.Description.fontSize;
            view.Index.contentType=UnityEngine.UI.InputField.ContentType.IntegerNumber;
            view.Index.onValueChanged.AddListener(_=>Refresh());
            view.Previous.onClick.AddListener(()=>Step(-1));
            view.Next.onClick.AddListener(()=>Step(1));
            view.gameObject.SetActive(false);session.Changed+=WorldChanged;session.Pause.Changed+=Refresh;
        }
        public void Open(TravelPoint point)
        {
            var reason=point.Rejection(session.LocalActor);
            if(reason!=null) {session.ShowNotice(TravelNotice.Localize(reason));return;}
            if(point.kind==TravelPointKind.Lift)
            {
                source=point;
                lift.Open(point);
                Refresh();StateChanged?.Invoke();return;
            }
            if(session.World.campaign!=null)
            {
                Position(view.Factory,0);
                Position(view.Sewer,1);
                Position(view.Stable,2);
            }
            source=point;selected=false;region=null;view.Index.SetTextWithoutNotify("0");view.gameObject.SetActive(true);view.transform.SetAsLastSibling();Refresh();StateChanged?.Invoke();
        }
        public void Close() {if(!IsOpen) return;source=null;view.gameObject.SetActive(false);lift.gameObject.SetActive(false);StateChanged?.Invoke();}
        private void WorldChanged()
        {
            if(session.LastChange.Any(WorldChangeKind.Identity|WorldChangeKind.Factories|WorldChangeKind.Skeleton))
                Refresh();
            else Tick();
        }
        public void Tick()
        {
            if(!IsOpen)return;
            if(source==null || source.Rejection(session.LocalActor)!=null) {Close();return;}
            if(source.kind==TravelPointKind.Lift && !source.CanSelect(session.World,session.LocalActor)){Close();return;}
            if(showingPending!=session.Travel.Pending)Refresh();
        }
        public void Refresh()
        {
            if(!IsOpen) return;
            var actor=session.LocalActor;
            if(source==null || source.Rejection(actor)!=null) {Close();return;}
            if(source.kind==TravelPointKind.Lift)
            {
                showingPending=session.Travel.Pending;
                lift.Refresh(showingPending);
                return;
            }
            if(region!=null && !TravelRules.RegionOnMap(session.World,source,region)){selected=false;region=null;}
            foreach(var pair in destinations)RefreshRegion(pair.Value,pair.Key);
            RefreshRegion(view.Sewer,WorldFactories.Sewer);
            RefreshRegion(view.Stable,WorldFactories.Stable);
            view.Index.gameObject.SetActive(region==null);
            view.NumberLabel.gameObject.SetActive(region==null);
            view.Previous.gameObject.SetActive(region==null || AdjacentStage(-1)!=null);
            view.Next.gameObject.SetActive(region==null || AdjacentStage(1)!=null);
            bool valid=TryNumber(out int index) || region!=null;
            string level=region??(valid?WorldFactories.Level(index):null);
            string rejection=!valid?Remains.Content.GameLocalization.Format("source.WorldMapPanel.710299722d4c2cc8", $"Номер завода — целое число от −{WorldFactories.MaxIndex} до {WorldFactories.MaxIndex}.", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs"):
                TravelNotice.Localize(TravelRules.Rejection(actor,actor.level,level,actor.generation,actor.lifecycleSequence,session.Pause.IsPaused(level),source,session.World));
            view.Travel.interactable=selected && rejection==null && !session.Travel.Pending;
            view.Description.text=!selected?Remains.Content.GameLocalization.UiText("source.WorldMapPanel.02fad132bb0f1292", "Выберите место на карте.", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs"):
                region!=null?RegionName(region)+(region=="nio"?"\n\n"+CampaignText.LevelAdvice(region,actor.progression.Level):"")+
                    "\n\n"+RegionInfo(WorldFactories.BaseRegion(region))+(rejection==null?"":"\n\n"+rejection):
                Describe(valid,index,level)+"\n\n"+(rejection??Remains.Content.GameLocalization.UiText("source.WorldMapPanel.84a992b8f91b615d", "Отправиться ко входу на завод.", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs"));
            showingPending=session.Travel.Pending;
            if(showingPending)view.Description.text+=Remains.Content.GameLocalization.UiText("source.WorldMapPanel.8218d666da6be18a", "\n\nОжидание подтверждения перехода…", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs");
            visited.Refresh(session.World,selected && region==null,valid?index:null);
            OriginalButtonStyle.SetSelected(view.Factory,selected && region==null);
        }
        private bool TryNumber(out int index)=>int.TryParse(view.Index.text,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out index) &&
            System.Math.Abs((long)index)<=WorldFactories.MaxIndex;
        private string AdjacentStage(int delta)
        {
            string land=WorldFactories.BaseRegion(region);
            int next=WorldFactories.Stage(region)+delta;
            if(!WorldFactories.HasStages(land) || next<0 || next>WorldFactories.MaxIndex)return null;
            string target=WorldFactories.StageLevel(land,next);
            return TravelRules.RegionOnMap(session.World,source,target)?target:null;
        }
        private void Step(int delta)
        {
            if(region!=null)
            {
                if(AdjacentStage(delta) is string next)SelectDestination(next);
                return;
            }
            TryNumber(out int index);
            view.Index.text=Mathf.Clamp(index+delta,-WorldFactories.MaxIndex,WorldFactories.MaxIndex).ToString(CultureInfo.InvariantCulture);
        }
        internal static string FactoryName(int index)=>index==0?Remains.Content.GameLocalization.UiText("source.WorldMapPanel.94bb6e3f1bb85658", "Основной завод · 0", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs"):Remains.Content.GameLocalization.UiText("source.WorldMapPanel.215b097420e2edba", "Завод · ", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs")+(index<0?"−"+(-index):index.ToString(CultureInfo.InvariantCulture));
        private string Describe(bool valid,int index,string level)
        {
            if(!valid) return Remains.Content.GameLocalization.UiText("source.WorldMapPanel.375a930de738b8e4", "Завод", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs");
            var world=session.World;
            if(world==null) return FactoryName(index);
            var catalog=FactoryProfileCatalog.Load();
            var saved=WorldFactories.Find(world,level);
            var profile=saved!=null?catalog.Saved(saved):catalog.For(WorldFactories.Seed(world),index);
            string title=GameLocalization.UiText("factory.profile."+profile.id+".title",profile.title,"WorldMapPanel"),
                description=GameLocalization.UiText("factory.profile."+profile.id+".description",profile.description,"WorldMapPanel");
            return $"{FactoryName(index)}\n{title}\n\n{description}"+(saved==null?Remains.Content.GameLocalization.UiText("source.WorldMapPanel.9cf90bffcb9523d9", "\n\nЕщё не посещён: будет создан при первом входе.", "RemainsUnity/Assets/Remains/Presentation/WorldMapPanel.cs"):"");
        }
    }
}
