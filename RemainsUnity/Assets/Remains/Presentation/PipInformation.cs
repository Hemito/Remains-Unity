using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // Read-only. Never use a travel command, or read unobserved actors out of the world.
    public sealed class PipInformation
    {
        private readonly CoopSession session;
        private readonly PipDeviceView view;
        private readonly Text[] labels;
        private readonly List<(string name,string text)> entries=new();
        private readonly Dictionary<string,string> sightings=new();
        private string world,branch,player,language;
        private readonly Dictionary<string,string> noteTexts=new();
        private readonly HashSet<string> documents=new();
        private string requestedNote;
        private int page,first,selection;
        public bool Active=>view.Info.activeSelf;
        public static string Pip(string id,string source)=>
            GameLocalization.Text($"pip:{id}[0]/n[0]",source,nameof(PipInformation));

        public PipInformation(PipDeviceView device,CoopSession session,Action sound)
        {
            view=device;this.session=session;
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
                view.Rows[i].onClick.AddListener(()=>{selection=first+row;Draw();sound?.Invoke();});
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
            sightings.Clear();noteTexts.Clear();first=selection=0;
        }
        public void Observe(ActorState actor,string analysis)
        {
            if(actor.player || string.IsNullOrWhiteSpace(actor.character))return;
            CheckIdentity();
            sightings[actor.character]=analysis.Trim();
        }
        public void SetMap(Texture map)
        {
            if(view.Map.texture==map)return;
            view.Map.texture=map;
            if(Active && page==0)Draw();
        }
        public void Open(int tab=0,string note=null)
        {
            requestedNote=note;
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
            entries.Clear();
            var state=session.World;
            if(page==1 || page==3)
            {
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
                foreach(var entry in sightings) entries.Add((entry.Key,entry.Value));
            Draw();
        }
        private void Draw()
        {
            for(int i=0;i<view.Tabs.Length;i++)OriginalButtonStyle.SetSelected(view.Tabs[i],i==page);
            view.World.gameObject.SetActive(page==2);
            view.Map.enabled=page==0 && view.Map.texture;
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
