using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Gameplay;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class CharacterStatusPanel
    {
        internal enum Page { Overview,Skills,Perks,Effects,Health }
        internal KeyboardBindings Bindings {get;set;}=KeyboardBindings.Defaults;
        private readonly CharacterStatusView view;
        private readonly CoopSession session;
        private readonly InventoryPortrait portrait;
        private readonly Text[] labels;
        private readonly Text purchase;
        private readonly List<string> ids=new();
        private readonly StatusEffects effects=new();
        private readonly CharacterProgression empty=new();
        private readonly Dictionary<string,SkillAllocation> draft=new();
        private int reserved;
        private Page page;
        private int start;
        private string selected;
        public bool Active=>view.gameObject.activeSelf;
        private static string Pip(string key,string ru)=>GameLocalization.Text($"pip:{key}[0]/n[0]",ru,nameof(CharacterStatusPanel));
        private static string ProgressionSkillName(string id)=>ProgressionCatalog.IsMemoryPerk(id)
            ?GameLocalization.UiText("progression."+id+".name",id switch
            {
                ProgressionCatalog.VagueMemory=>"Смутные воспоминания",
                ProgressionCatalog.GoodMemory=>"Хорошая память",
                ProgressionCatalog.PerfectMemory=>"Идеальная память",
                _=>throw new ArgumentOutOfRangeException(nameof(id),id,null)
            },nameof(CharacterStatusPanel))
            :GameLocalization.Text($"eff:{id}[0]/n[0]",id,nameof(CharacterStatusPanel));

        public CharacterStatusPanel(CharacterStatusView view,CoopSession session,Action sound,InventoryPortrait portrait)
        {
            this.view=view;this.session=session;this.portrait=portrait;
            string[] names={"Главное","Навыки","Способности","Эффекты","Здоровье"};
            for(int i=0;i<view.Tabs.Length;i++)
            {
                int index=i;
                LocalizedUiText.Bind(view.Tabs[i].GetComponentInChildren<Text>(true),()=>Pip("stat"+(index+1),names[index]));
                view.Tabs[i].onClick.AddListener(()=>{Select((Page)index);sound?.Invoke();});
            }
            LocalizedUiText.Bind(view.Inventory.GetComponentInChildren<Text>(true),()=>Pip("main2","Инвентарь"));
            labels=new Text[view.Rows.Length];
            for(int i=0;i<labels.Length;i++)
            {
                int row=i;
                labels[i]=view.Rows[i].GetComponentInChildren<Text>(true);
                BindDynamic(labels[i]);BindDynamic(view.Ranks[i]);
                view.Input[i].Preview=()=>Choose(row,0);
                view.Input[i].Undo=()=>Choose(row,-1);
                view.Rows[i].onClick.AddListener(()=>{Choose(row,1);sound?.Invoke();});
            }
            purchase=view.Purchase.GetComponentInChildren<Text>(true);
            BindDynamic(view.RankHeader);BindDynamic(view.Title);BindDynamic(purchase);BindDynamic(view.Summary);BindDynamic(view.Header);BindDynamic(view.Description.Content);
            view.Purchase.onClick.AddListener(()=>
            {
                if(!Active || !view.Purchase.interactable)return;
                if(page==Page.Perks && selected!=null)session.RequestProgressionPurchase(selected,true);
                else if(page==Page.Skills && reserved>0)
                {
                    var batch=new SkillAllocation[draft.Count];
                    draft.Values.CopyTo(batch,0);
                    ResetDraft();
                    session.RequestSkillAllocation(batch);
                    Refresh();
                }
            });
            view.ListScroll.onValueChanged.AddListener(value=>
            {
                if(Active){start=Mathf.RoundToInt(value*Math.Max(0,ids.Count-labels.Length));Refresh();}
            });
        }
        private static void BindDynamic(Text text)=>LocalizedUiText.Bind(text,()=>text.text);
        public void Open()=>Open(Page.Overview);
        internal void Open(Page target){view.gameObject.SetActive(true);Select(target);}
        private void ResetDraft(){draft.Clear();reserved=0;}
        public void Close(){ResetDraft();view.gameObject.SetActive(false);}
        private void Select(Page value)
        {
            if(value!=page)ResetDraft();
            page=value;start=0;selected=null;Refresh();
        }
        private void Choose(int row,int delta)
        {
            if(!Active || start+row>=ids.Count || delta<0 && page!=Page.Skills)return;
            string id=ids[start+row];
            if(delta==0 && selected==id)return;
            selected=id;
            if(page==Page.Skills && delta!=0 && session.LocalActor is {progression:{ } progress,down:false,health:>0})
            {
                if(!draft.TryGetValue(id,out var change))
                    change=new SkillAllocation{id=id,expected=progress.SkillPointsIn(id)};
                if(delta>0 ? reserved<progress.skillPoints && change.expected+change.amount<ProgressionCatalog.Original.MaxSkillPoints(id)
                    : change.amount>0)
                {
                    change.amount+=delta;reserved+=delta;
                    if(change.amount==0)draft.Remove(id);else draft[id]=change;
                }
            }
            Refresh();
        }
        private void ValidateDraft(CharacterProgression progress)
        {
            bool invalid=reserved>progress.skillPoints;
            foreach(var change in draft.Values)
                if(!ids.Contains(change.id) || progress.SkillPointsIn(change.id)!=change.expected)invalid=true;
            if(invalid)ResetDraft();
        }
        public void Move(int amount)
        {
            int index=PipRoller.Move(ids.Count,ids.IndexOf(selected),amount,labels.Length,ref start);
            if(index<0)return;
            selected=ids[index];Refresh();
        }
        public void Scroll(int amount)
        {
            if(page is Page.Skills or Page.Perks or Page.Effects){start+=amount;Refresh();}
        }
        internal void RefreshEffects()
        {
            if(Active && page==Page.Effects && effects.Sync(session.LocalActor?.progression?.stimulants))
                Refresh();
        }
        private void UpdateScroll()
        {
            int last=Math.Max(0,ids.Count-labels.Length);
            start=Mathf.Clamp(start,0,last);
            view.ListScroll.gameObject.SetActive(last>0);
            view.ListScroll.size=Mathf.Min(1,labels.Length/(float)Math.Max(1,ids.Count));
            view.ListScroll.SetValueWithoutNotify(last>0?start/(float)last:0);
        }
        private void ShowEffects(ActorState actor)
        {
            int previous=ids.IndexOf(selected);
            ids.Clear();
            for(int i=0;i<effects.Count;i++)ids.Add(effects[i].Key);
            int index=ids.IndexOf(selected);
            if(index<0)index=Mathf.Clamp(previous,0,ids.Count-1);
            selected=ids[index];
            UpdateScroll();
            view.Layout(true,null,effects:true);
            view.Header.text=Pip("is3","эффект");
            view.RankHeader.text=Pip("is4","время, с");
            for(int i=0;i<labels.Length;i++)
            {
                int current=start+i;
                view.Rows[i].gameObject.SetActive(current<ids.Count);
                if(current>=ids.Count)continue;
                var row=effects[current];
                OriginalButtonStyle.SetSelected(view.Rows[i],current==index);
                view.Gauges[i].gameObject.SetActive(false);
                labels[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,370);
                labels[i].text=row.Addiction?$"{row.Name} · {row.Stage}":row.Name;
                HudElements.Rect(view.Ranks[i].rectTransform,new Vector2(382,0),new Vector2(96,21));
                view.Ranks[i].text=row.Permanent?"∞":row.Seconds.ToString();
            }
            var detail=effects[index];
            view.Title.text=detail.Name;
            view.Description.SetText(detail.Description(Bindings),actor.id,selected,true);
            view.Summary.text="";
            view.Purchase.interactable=false;
        }
        public void Refresh()
        {
            if(!Active)return;
            var actor=session.LocalActor;
            var progress=actor?.progression??empty;
            for(int i=0;i<view.Tabs.Length;i++)OriginalButtonStyle.SetSelected(view.Tabs[i],i==(int)page);
            bool buying=page is Page.Skills or Page.Perks;
            if(page==Page.Effects)effects.Sync(progress.stimulants);
            bool showEffects=page==Page.Effects && effects.Count>0;
            portrait.Refresh(buying || showEffects?null:actor);
            view.Purchase.gameObject.SetActive(page==Page.Perks || page==Page.Skills && progress.skillPoints>0);
            if(showEffects){ShowEffects(actor);return;}
            ids.Clear();
            if(!buying)
            {
                selected=null;
                view.Layout(false,null);
                foreach(var row in view.Rows)row.gameObject.SetActive(false);
                view.ListScroll.gameObject.SetActive(false);
                view.Header.text=Pip("name","Имя")+" · "+actor?.character;
                view.Summary.text=Pip("level","Уровень")+" "+progress.Level;
                var organs=actor?.organs??OrganHealth.FromRanks(progress);
                var health=CombatHud.HealthNumbers(actor?.health??0,actor==null?0:PlayerRadiation.HealthLimit(actor));
                string body=page switch
                {
                    Page.Health=>Pip("hp","Здоровье")+$"   {health.current}/{health.limit}\n"+
                        GameLocalization.Format("source.CombatHud.dedf58aba43f0366",$"Мана  {actor?.mana:0} / 100",nameof(CharacterStatusPanel))+"\n"+
                        Pip("mana","Магическая сила")+$"   {ManaHealth.Current(progress):0}/{ManaHealth.Maximum(progress):0}\n"+Pip("rad","Радиация")+$"   {actor?.radiation:0}\n\n"+
                        Pip("head","Голова")+$"   {organs.head:0}/{OrganHealth.Full}\n"+Pip("tors","Корпус")+$"   {organs.torso:0}/{OrganHealth.Full}\n"+
                        Pip("legs","Ноги")+$"   {organs.legs:0}/{OrganHealth.Full}\n"+Pip("blood","Кровь")+$"   {organs.blood:0}/{OrganHealth.Full}",
                    Page.Effects=>Pip("emptyeff","Нет действующих эффектов"),
                    _=>Pip("expa","Опыт (до следующего уровня)")+$"   {CharacterProgression.ExperienceForNextLevel(progress.Level)-progress.experience}\n\n"+
                        Pip("skillpoint","Свободных очков навыков")+"   "+progress.skillPoints+"\n"+
                        Pip("perkpoint","Доступно способностей")+"   "+progress.perkPoints
                };
                view.Description.SetText(body,actor?.id,page.ToString(),true);
                return;
            }
            var catalog=ProgressionCatalog.Original;
            bool perk=page==Page.Perks;
            ids.AddRange(perk?catalog.VisiblePerkIds(progress):catalog.VisibleSkillIds(progress));
            if(!perk)ValidateDraft(progress);
            if(selected==null || !ids.Contains(selected))selected=ids.Count>0?ids[0]:null;
            var values=perk?progress.perks:progress.skills;
            int points=perk?progress.perkPoints:progress.skillPoints-reserved;
            UpdateScroll();
            view.Header.text=perk?Pip("is5","способность"):Pip("is1","навык");
            view.RankHeader.text=Pip("is2","уровень");
            view.Layout(true,selected);
            view.Title.text=selected==null?"":ProgressionSkillName(selected);
            for(int i=0;i<labels.Length;i++)
            {
                view.Rows[i].gameObject.SetActive(start+i<ids.Count);
                if(start+i>=ids.Count)continue;
                string id=ids[start+i];
                int value=perk?ProgressionCatalog.PerkRank(progress,id):values.GetValueOrDefault(id);
                OriginalButtonStyle.SetSelected(view.Rows[i],id==selected);
                labels[i].text=ProgressionSkillName(id);
                bool advanced=!perk && catalog.IsAdvancedSkill(id);
                view.Gauges[i].gameObject.SetActive(!perk && !advanced);
                labels[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,perk?385:176);
                HudElements.Rect(view.Ranks[i].rectTransform,new Vector2(advanced?191:406,0),new Vector2(advanced?285:70,21));
                if(perk)view.Ranks[i].text=value.ToString();
                else
                {
                    draft.TryGetValue(id,out var change);
                    int total=value+change.amount;
                    int rank=CharacterProgression.RankForPoints(total,advanced);
                    var thresholds=CharacterProgression.AdvancedRanks;
                    view.Gauges[i].Set(value,change.amount);
                    view.Ranks[i].text=advanced
                        ? $"{total}  (+{(rank<thresholds.Count?thresholds[rank]-total:0)})       {Pip("level","Уровень")}: {rank}"
                        : rank.ToString();
                }
            }
            string detail="";
            if(selected!=null)
            {
                int rank=perk?ProgressionCatalog.PerkRank(progress,selected)
                    :catalog.SkillRank(progress,selected);
                detail=ProgressionCatalog.IsMemoryPerk(selected)
                    ?GameLocalization.UiText("progression."+selected+".info",selected switch
                    {
                        ProgressionCatalog.VagueMemory=>"Куда ведёт эта лестница? Ах да, вы ведь уже здесь были! В полумраке проступают размытые чёрно-белые очертания знакомых мест.",
                        ProgressionCatalog.GoodMemory=>"А вот под лестницей стоял ящик! Вы отчётливо помните места и предметы, хотя краски поблекли. А кто там был? Вот этого уже не вспомнить.",
                        ProgressionCatalog.PerfectMemory=>"Вы помните всё в цвете. Даже кто прятался за тем ящиком в последний раз. Только не перепутайте воспоминания с реальностью!",
                        _=>throw new ArgumentOutOfRangeException(nameof(selected),selected,null)
                    },nameof(CharacterStatusPanel))
                    :catalog.FormatDescription(selected,rank,
                    GameLocalization.Text($"eff:{selected}[0]/info[0]","",nameof(CharacterStatusPanel)),Bindings);
                if(perk && ProgressionCatalog.IsPerkEffectPending(selected))
                    detail=GameLocalization.UiText("progression.perk.pending",
                        "Эффект ещё не работает. Покупка временно недоступна.",nameof(CharacterStatusPanel))+"\n\n"+detail;
            }
            string levelLabel=GameLocalization.Text("pip:level[0]/n[0]","Уровень",nameof(CharacterStatusPanel));
            if(perk && selected!=null)
                foreach(var requirement in catalog.NextPerkRequirements(progress,selected))
                {
                    string label=requirement.id switch
                    {
                        "level"=>levelLabel,
                        "guns"=>ProgressionSkillName("smallguns")+" / "+ProgressionSkillName("energy"),
                        _=>ProgressionSkillName(requirement.id)
                    };
                    detail+=$"\n{label} · {requirement.current}/{requirement.required}";
                }
            detail=detail.Replace("[br]","\n");
            string pointsLabel=GameLocalization.Text(perk?"pip:perkpoint[0]/n[0]":"pip:skillpoint[0]/n[0]",
                perk?"Доступно способностей":"Свободных очков навыков",nameof(CharacterStatusPanel));
            view.Summary.text=$"{pointsLabel}: {points}";
            view.Description.SetText(detail,actor?.id,selected,true);
            purchase.text=perk?Pip("choose","Выбрать"):Pip("accept","Принять");
            view.Purchase.interactable=actor is {progression:not null,down:false} && actor.health>0 && selected!=null &&
                (perk?points>0 && catalog.CanBuyPerk(progress,selected):reserved>0);
        }
    }
}
