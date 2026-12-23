using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // Read-only. Use confirmed world counters and local observations, never enumerate live actors.
    public sealed class PipInformation
    {
        private readonly CoopSession session;
        private readonly PipDeviceView view;
        private readonly Text[] labels;
        private readonly List<(string name,string text)> entries=new();
        private readonly Dictionary<string,string> sightings=new();
        private readonly HashSet<string> listed=new(StringComparer.Ordinal);
        private readonly OpponentJournal opponents=OpponentJournal.Original;
        private readonly HashSet<string> unknownOpponents=new(StringComparer.Ordinal);
        private Dictionary<string,int> shownDefeats;
        private bool opponentsShown;
        private string world,branch,player,language;
        private readonly Dictionary<string,string> noteTexts=new();
        private readonly HashSet<string> documents=new();
        private string requestedNote;
        internal Remains.Gameplay.KeyboardBindings Bindings {get;set;}=Remains.Gameplay.KeyboardBindings.Defaults;
        internal Action<string> OpenDialogue;
        private readonly Dictionary<int,string> dialogueRows=new();
        private int page,first,selection;
        public bool Active=>view.Info.activeSelf;
        public static string Pip(string id,string source)=>
            GameLocalization.Text($"pip:{id}[0]/n[0]",source,nameof(PipInformation));

        public PipInformation(PipDeviceView device,CoopSession session,Action sound)
        {
            view=device;this.session=session;
            viewport=view.Map.gameObject.AddComponent<PipMapViewport>();
            viewport.Initialize(view.Map);
            string[] titles={"Карта","Задания","Мир","Записи","Противники"};
            for(int i=0;i<titles.Length;i++)
            {
                int index=i;
                LocalizedUiText.Bind(view.Tabs[i].GetComponentInChildren<Text>(true),()=>Pip("info"+(index+1),titles[index]));
                view.Tabs[i].onClick.AddListener(()=>{Open(index);sound?.Invoke();});
            }
            labels=new Text[view.Rows.Length];
            for(int i=0;i<labels.Length;i++)
            {
                int row=i;
                labels[i]=view.Rows[i].GetComponentInChildren<Text>(true);
                LocalizedUiText.Bind(labels[i],()=>labels[row].text);
                view.Rows[i].onClick.AddListener(()=>
                {
                    selection=first+row;Draw();sound?.Invoke();
                    if(dialogueRows.TryGetValue(selection,out string dialogue))OpenDialogue?.Invoke(dialogue);
                });
            }
            LocalizedUiText.Bind(view.Message,()=>view.Message.text);
            LocalizedUiText.Bind(view.Body.Content,()=>view.Body.Content.text);
            view.List.onValueChanged.AddListener(value=>{first=Mathf.RoundToInt(value*Last);Draw();});
        }
        private void CheckIdentity()
        {
            if(world==session.World?.worldId && branch==session.World?.branchId &&
                player==session.LocalActor?.id && language==GameLocalization.CurrentLanguage)return;
            world=session.World?.worldId;branch=session.World?.branchId;
            player=session.LocalActor?.id;language=GameLocalization.CurrentLanguage;
            opponentsShown=false;
            sightings.Clear();noteTexts.Clear();first=selection=0;
        }
        public void Observe(ActorState actor,string analysis)=>Observe(actor,actor.character,analysis);
        internal void Observe(ActorState actor,string title,string analysis)
        {
            if(actor.player || string.IsNullOrWhiteSpace(title))return;
            CheckIdentity();
            opponentsShown=false;
            sightings[title]=analysis.Trim();
        }
        private readonly PipMapViewport viewport;
        internal void SetMap(Texture map,ExplorationField field,bool refreshed)
        {
            bool changed=viewport.Bind(map,field,refreshed);
            if(changed && Active && page==0)Draw();
        }
        public void Open(int tab=0,string note=null)
        {
            requestedNote=note;
            opponentsShown=false;
            page=tab;first=selection=0;
            view.Info.SetActive(true);Refresh();
        }
        public void Close()=>view.Info.SetActive(false);
        private int Last=>Math.Max(0,entries.Count-labels.Length);
        public void Scroll(int delta){first=Mathf.Clamp(first+delta,0,Last);Draw();}
        public void Move(int delta)
        {
            if(entries.Count==0)return;
            selection=PipRoller.Move(entries.Count,selection,delta,labels.Length,ref first);Draw();
        }
        public void Refresh()
        {
            CheckIdentity();
            var state=session.World;
            if(page==4 && opponentsShown && ReferenceEquals(shownDefeats,state?.opponentDefeats))return;
            entries.Clear();dialogueRows.Clear();
            if(page==1 || page==3)
            {
                if(state?.campaign is {} story)
                {
                    void Conversation(string id,bool pending)
                    {
                        dialogueRows.Add(entries.Count,id);
                        entries.Add(((pending?"▶ ":"")+CampaignText.Title(id),
                            CampaignText.Line(id,0,session.LocalActor.character,Bindings)));
                    }
                    if(page==1 && CampaignProgress.Pending(story,session.LocalActor.level) is {} next)Conversation(next,true);
                    foreach(var id in PowerArmorOrder.Journal(story))
                        if(Hydroponics.Visible(story,id) && story.completed.Contains(id)==(page==3))
                            entries.Add((CampaignText.Read($"txt:{id}[0]/n[0]"),CampaignText.Quest(id,story,session.LocalActor)));
                    if(page==3)foreach(var id in story.conversations)Conversation(id,false);
                }
                if(page==3 && session.LocalActor is {} reader)
                {
                    documents.Clear();
                    foreach(var item in reader.inventory)
                    {
                        var id=InventoryNotes.Key(item.definition);
                        if(id==null || item.count<=0 || !documents.Add(id))continue;
                        if(requestedNote==id)selection=first=entries.Count;
                        if(!noteTexts.TryGetValue(id,out string text))noteTexts[id]=text=InventoryNotes.Read(id);
                        entries.Add((ItemTextCatalog.Load().Name(id,nameof(PipInformation)),text));
                    }
                    requestedNote=null;
                }
                if(state?.trials!=null)
                    foreach(var trial in state.trials.Values)
                    {
                        if(trial.completed!=(page==3))continue;
                        var name=TrialInstructions.Title(trial.id);
                        entries.Add((name,trial.completed?TrialInstructions.Completed(name):
                            TrialInstructions.Goal(RoomTrialCatalog.Load().Require(trial.id))));
                    }
            }
            else if(page==2 && state?.factories!=null)
            {
                foreach(var factory in state.factories)
                {
                    if(WorldFactories.TryIndex(factory.level,out int n))
                        entries.Add((WorldMapPanel.FactoryName(n),""));
                    else if(WorldFactories.IsRegion(factory.level))
                        entries.Add((WorldMapPanel.RegionName(factory.level),""));
                }
            }
            else if(page==4)
            {
                AppendOpponents(state);
                shownDefeats=state?.opponentDefeats;
                opponentsShown=true;
                if(selection>=entries.Count)selection=Math.Max(0,entries.Count-1);
                first=Math.Min(first,Last);
            }
            Draw();
        }
        private void AppendOpponents(WorldState state)
        {
            listed.Clear();
            if(state?.opponentDefeats!=null)
            {
                string counter=GameLocalization.Original("pip:frag[0]/n[0]");
                foreach(var pair in state.opponentDefeats)
                {
                    if(!opponents.HasEntry(pair.Key))
                    {
                        if(unknownOpponents.Add(pair.Key))
                            Debug.LogWarning($"Неизвестный вид в справочнике противников {pair.Key}, мир {state.worldId}. Запись пропущена.");
                        continue;
                    }
                    string name=GameLocalization.Text($"unit:{pair.Key}[0]/n[0]",null,nameof(PipInformation));
                    if(string.IsNullOrEmpty(name))continue;
                    string details=counter+" "+pair.Value;
                    if(OpponentJournal.DescriptionKey(pair.Key) is {} key)
                        details+="\n\n"+GameLocalization.Text(key,null,nameof(PipInformation));
                    if(sightings.TryGetValue(name,out var analysis))details+="\n\n"+analysis;
                    listed.Add(name);
                    entries.Add((name,details));
                }
            }
            foreach(var entry in sightings)
                if(!listed.Contains(entry.Key))entries.Add((entry.Key,entry.Value));
        }
        private void Draw()
        {
            for(int i=0;i<view.Tabs.Length;i++)OriginalButtonStyle.SetSelected(view.Tabs[i],i==page);
            view.World.gameObject.SetActive(page==2);
            view.Map.enabled=page==0 && view.Map.texture;
            if(page!=0)viewport.Recenter();
            view.Message.text=page==0 && !view.Map.enabled?Pip("emptymap","Карта недоступна"):
                page==1 && entries.Count==0?Pip("emptytasks","Пока никаких заданий нет"):
                entries.Count==0 && page>=3?"—":"";
            first=Mathf.Clamp(first,0,Last);selection=Mathf.Clamp(selection,0,Math.Max(0,entries.Count-1));
            view.List.gameObject.SetActive(Last>0);
            view.List.size=Mathf.Min(1,labels.Length/(float)Math.Max(1,entries.Count));
            view.List.SetValueWithoutNotify(Last==0?0:first/(float)Last);
            for(int i=0;i<labels.Length;i++)
            {
                int index=first+i;
                var row=view.Rows[i];
                row.gameObject.SetActive(index<entries.Count);
                if(index>=entries.Count)continue;
                labels[i].text=entries[index].name;
                OriginalButtonStyle.SetSelected(row,index==selection);
            }
            bool show=page!=2 && entries.Count>0;
            view.Body.SetText(show?entries[selection].text:"",player,page+"/"+selection,show);
        }
    }
}
