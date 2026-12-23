using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Remains.Presentation
{
    // The hidden item menu: DEBUG typed while the Esc menu is open (user 2026-11-03; physical keys, any layout) opens it.
    // A click gives one, Shift + click ten; a weapon is always one. The rows are built on the first opening, filtering
    // only switches them.
    public sealed class DebugItemsPanel
    {
        private DebugItemRow maps,fog,memory,perks,skills;
        private int displayedPerks=-1,displayedSkills=-1;
        public bool FogEnabled {get;private set;}=true;
        private readonly MemoryAppearance memoryStyle;
        public bool SketchMemory=>memoryStyle.IsSketch;
        private string MemoryLabel()=>SketchMemory
            ?Remains.Content.GameLocalization.UiText("debug.memoryImage","Вернуть обычную память",nameof(DebugItemsPanel))
            :Remains.Content.GameLocalization.UiText("debug.memorySketch","Включить контуры памяти",nameof(DebugItemsPanel));
        private string FogLabel()=>FogEnabled
            ?Remains.Content.GameLocalization.UiText("debug.hideFog","Выключить туман войны",nameof(DebugItemsPanel))
            :Remains.Content.GameLocalization.UiText("debug.showFog","Включить туман войны",nameof(DebugItemsPanel));
        private const int ShiftCount=DebugItems.ShiftCount;
        private static readonly (char letter,Key key)[] Letters={('D',Key.D),('E',Key.E),('B',Key.B),('U',Key.U),('G',Key.G)};
        private sealed class Entry {public DebugItem item;public string search;public DebugItemRow row;}
        private readonly DebugItemsView view;private readonly CoopSession session;
        private readonly InventoryArtwork artwork;private readonly Func<string,string> itemName;private readonly Action changed;
        private readonly SecretWord word=new("DEBUG");
        private readonly List<Entry> entries=new();
        private string category,indexedLanguage;
        public bool IsOpen=>view.Panel.activeSelf;

        public DebugItemsPanel(DebugItemsView view,CoopSession session,InventoryArtwork artwork,Func<string,string> itemName,Action changed,MemoryAppearance memoryStyle)
        {
            this.memoryStyle=memoryStyle??throw new ArgumentNullException(nameof(memoryStyle));
            this.view=view;this.session=session;this.artwork=artwork;this.itemName=itemName;this.changed=changed;
            view.Validate();view.Row.gameObject.SetActive(false);view.Panel.SetActive(false);
            view.Close.onClick.AddListener(Close);
            view.Search.onValueChanged.AddListener(_=>Filter());
            for(int i=0;i<view.Tabs.Length;i++)
            {
                string tab=i==0?null:DebugItems.Categories[i-1];
                view.Tabs[i].onClick.AddListener(()=>{category=tab;Filter();});
            }
        }
        // While the Esc menu is open: true when the word has just been completed.
        public bool WatchWord(Keyboard keyboard,bool menuOpen)
        {
            if(!menuOpen || keyboard==null) {word.Reset();return false;}
            if(!keyboard.anyKey.wasPressedThisFrame) return false;
            char pressed='\0';
            foreach(var (letter,key) in Letters) if(keyboard[key].wasPressedThisFrame) pressed=letter;
            return word.Feed(pressed);
        }
        public void Open()
        {
            if(maps==null) Build();
            string language=Remains.Content.GameLocalization.CurrentLanguage;
            if(indexedLanguage!=language)
            {
                foreach(var entry in entries)
                {
                    string title=itemName(entry.item.id);
                    entry.row.Name.text=title;
                    entry.search=(title+" "+entry.item.id).ToLowerInvariant();
                }
                indexedLanguage=language;
            }
            session.Changed-=RefreshPoints;
            session.Changed+=RefreshPoints;
            memoryStyle.Changed-=RefreshMemory;
            memoryStyle.Changed+=RefreshMemory;
            RefreshPoints();
            view.Panel.SetActive(true);view.transform.SetAsLastSibling();Filter();changed();
        }
        public void Close()
        {
            memoryStyle.Changed-=RefreshMemory;
            session.Changed-=RefreshPoints;
            view.Panel.SetActive(false);
            changed();
        }
        private void RefreshMemory()
        {
            memory.Name.text=MemoryLabel();
            Filter();
        }

        private DebugItemRow PointRow(string id)
        {
            var row=UnityEngine.Object.Instantiate(view.Row,view.Content);
            row.name=id;
            row.Icon.enabled=false;
            LocalizedUiText.Bind(row.Name,()=>PointLabel(id));
            row.Button.onClick.AddListener(()=>Grant(id));
            return row;
        }
        private string PointLabel(string id)
        {
            var progress=session.LocalActor?.progression;
            bool perk=id==DebugItems.PerkPoints;
            string label=perk
                ?Remains.Content.GameLocalization.Text("pip:perkpoint[0]/n[0]","Доступно способностей",nameof(DebugItemsPanel))
                :Remains.Content.GameLocalization.Text("pip:skillpoint[0]/n[0]","Свободных очков навыков",nameof(DebugItemsPanel));
            return $"+  {label}: {(perk?progress?.perkPoints:progress?.skillPoints)??0}";
        }
        private void RefreshPoints()
        {
            if(view==null) {session.Changed-=RefreshPoints;return;}
            var progress=session.LocalActor?.progression;
            int perkPoints=progress?.perkPoints??0,skillPoints=progress?.skillPoints??0;
            if(displayedPerks!=perkPoints) perks.Name.text=PointLabel(DebugItems.PerkPoints);
            if(displayedSkills!=skillPoints) skills.Name.text=PointLabel(DebugItems.SkillPoints);
            displayedPerks=perkPoints;
            displayedSkills=skillPoints;
        }
        private void Build()
        {
            fog=UnityEngine.Object.Instantiate(view.Row,view.Content);
            fog.name="ToggleFog";
            fog.Icon.enabled=false;
            LocalizedUiText.Bind(fog.Name,FogLabel);
            fog.Button.onClick.AddListener(()=>
            {
                FogEnabled=!FogEnabled;
                fog.Name.text=FogLabel();
                Filter();
            });
            memory=UnityEngine.Object.Instantiate(view.Row,view.Content);
            memory.name="ToggleMemorySketch";
            memory.Icon.enabled=false;
            LocalizedUiText.Bind(memory.Name,MemoryLabel);
            memory.Button.onClick.AddListener(()=>memoryStyle.Select(SketchMemory?MemoryAppearance.Picture:MemoryAppearance.Sketch));
            maps=UnityEngine.Object.Instantiate(view.Row,view.Content);
            maps.name="OpenRegions";
            maps.Icon.enabled=false;
            LocalizedUiText.Bind(maps.Name,()=>Remains.Content.GameLocalization.UiText("debug.openMaps","Открыть все карты",nameof(DebugItemsPanel)));
            LocalizedUiText.Bind(view.Status,()=>view.Status.text);
            maps.Button.onClick.AddListener(()=>
            {
                if(session.ServerWorld==null)return;
                if(Remains.Content.FactoryPreparation.OpenDebugRegions(session.ServerWorld))session.CommitWorld();
                Filter();
            });
            perks=PointRow(DebugItems.PerkPoints);
            skills=PointRow(DebugItems.SkillPoints);
            foreach(var item in DebugItems.Build())
            {
                var row=UnityEngine.Object.Instantiate(view.Row,view.Content);row.gameObject.SetActive(true);
                LocalizedUiText.Bind(row.Name,()=>row.Name.text);artwork.Set(row.Icon,item.id);row.name=item.id;
                string id=item.id;row.Button.onClick.AddListener(()=>Grant(id));
                entries.Add(new Entry {item=item,row=row});
            }
        }
        private void Filter()
        {
            if(maps==null)return;
            string text=view.Search.text?.Trim().ToLowerInvariant();int shown=0;
            var host=session.ServerWorld;

            fog.gameObject.SetActive(category==null && (string.IsNullOrEmpty(text) || FogLabel().ToLowerInvariant().Contains(text)));
            memory.gameObject.SetActive(category==null && (string.IsNullOrEmpty(text) || MemoryLabel().ToLowerInvariant().Contains(text)));
            memory.Button.interactable=FogEnabled;
            maps.gameObject.SetActive(host!=null && category==null && (string.IsNullOrEmpty(text) || maps.Name.text.ToLowerInvariant().Contains(text)));
            maps.Button.interactable=host!=null && (WorldFactories.Find(host,WorldFactories.Sewer)==null ||
                WorldFactories.Find(host,WorldFactories.Stable)==null);
            perks.gameObject.SetActive(category==null && (string.IsNullOrEmpty(text) || perks.Name.text.ToLowerInvariant().Contains(text)));
            skills.gameObject.SetActive(category==null && (string.IsNullOrEmpty(text) || skills.Name.text.ToLowerInvariant().Contains(text)));
            foreach(var entry in entries)
            {
                bool show=(category==null || entry.item.category==category) && (string.IsNullOrEmpty(text) || entry.search.Contains(text));
                if(entry.row.gameObject.activeSelf!=show) entry.row.gameObject.SetActive(show);
                if(show) shown++;
            }
            view.Status.text=Remains.Content.GameLocalization.Format("source.DebugItemsPanel.ecda614c12acc97b", $"Показано {shown} из {entries.Count} · ЛКМ — 1 · Shift+ЛКМ — {ShiftCount}", "RemainsUnity/Assets/Remains/Presentation/DebugItemsPanel.cs");
        }
        private void Grant(string id)=>session.RequestDebugGrant(id,Keyboard.current?.shiftKey.isPressed==true?ShiftCount:1);
    }
}
