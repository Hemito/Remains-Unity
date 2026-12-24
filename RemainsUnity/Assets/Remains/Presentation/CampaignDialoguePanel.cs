using System;
using System.Text;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal static class CampaignText
    {
        public static string Read(string key)
        {
            string value=GameLocalization.Text(key,null,nameof(CampaignText));
            if(string.IsNullOrEmpty(value))throw new InvalidOperationException("Отсутствует сюжетная строка "+key);
            return value;
        }
        public static string LevelAdvice(string destination,int level)
        {
            int recommended=(int)FactoryEnemyScaling.Difficulty(destination,0);
            if(recommended<=0)throw new InvalidOperationException("Не задана сложность региона "+destination);
            return Read("pip:recLevel[0]/n[0]")+": ["+recommended+"]\n"+
                Read("pip:isperslvl[0]/n[0]")+": ["+level+"]"+
                (level<recommended?"\n\n"+Read("pip:wrLevel[0]/n[0]"):"");
        }
        public static string Speaker(string id,string who,string name,Func<string,string> read)=>
            who.StartsWith("lp",StringComparison.Ordinal)?name:who switch
            {
                "phoenix"=>read("unit:phoenix[0]/n[0]"),
                "spectre"=>read("unit:spectre[0]/n[0]"),
                "hh" when id=="velvetDial7"=>read("unit:captive[0]/n[0]"),
                "capt" or "capt2"=>read("unit:captive[0]/n[0]"),
                "slaver3" when id==CampaignSearch.SharpDialogue=>read("unit:sharp[0]/n[0]"),
                "slaver1" when id==CampaignSearch.SharpDialogue=>read("unit:slaver5[0]/n[0]"),
                "slaver1" when id==FallsSprings.Overseer=>read("unit:overseer[0]/n[0]"),
                "slaver2" when id==FallsSprings.Butch=>read("unit:buch[0]/n[0]"),
                "pip"=>read("key:keyPip[0]/n[0]"),
                "mtn"=>read("map:mtn[0]/n[0]"),
                "calam"=>read("unit:calam2[0]/n[0]"),
                "term"=>read("obj:term[0]/n[0]"),
                "raider"=>read("unit:raider[0]/n[0]"),
                "raider2"=>read("unit:raider2[0]/n[0]"),
                "al1" or "al2" or "al3"=>read($"unit:alicorn{who[2]}[0]/n[0]"),
                "enc1"=>read("unit:encl2[0]/n[0]"),
                "enc2"=>read("unit:encl3[0]/n[0]"),
                "sc1" or "sc2" or "sc3" or "sc4"=>read($"unit:{who}[0]/n[0]"),
                "men" or "men2"=>read("unit:mentor[0]/n[0]"),
                "vr"=>read("unit:vendor_sr[0]/n[0]"),
                "com"=>read("unit:colonel[0]/n[0]"),
                "wat"=>read("unit:watcher[0]/n[0]"),
                "zira"=>read("unit:patient[0]/n[0]"),
                "vel"=>read("unit:velvet[0]/n[0]"),
                "zeb1" or "zeb2" or "zeb3" or "zeb4"=>read($"unit:{who}[0]/n[0]"),
                "cs"=>read("unit:cold[0]/n[0]"),
                "vs"=>read("unit:vendor_mage[0]/n[0]"),
                "vm"=>read("unit:vendor_mech[0]/n[0]"),
                "vw"=>read("unit:vendor_weapon[0]/n[0]"),
                "va"=>read("unit:vendor_armor[0]/n[0]"),
                "ze1"=>read("unit:askari[0]/n[0]"),
                "ze2"=>read("unit:zebpon[0]/n[0]"),
                "mch"=>read("unit:mchavi[0]/n[0]"),
                "sh"=>read("unit:steel[0]/n[0]"),
                "bm"=>read("unit:bossalicorn[0]/n[0]"),
                "ran1"=>read("unit:ranger[0]/n[0]")+" 1",
                "ran2"=>read("unit:ranger[0]/n[0]")+" 2",
                "main"=>read(CampaignCatalog.TerminalNameKey(id)),
                "vd"=>read("unit:vendor_medic[0]/n[0]"),
                "ve"=>read("unit:vendor_expl[0]/n[0]"),
                "vc"=>read("unit:vendor_cook[0]/n[0]"),
                "vf"=>read("unit:vendor_maps[0]/n[0]"),
                "vb"=>read("unit:vendor_bar[0]/n[0]"),
                "zetr"=>read("unit:vendor_zebr[0]/n[0]"),
                ""=>"",
                _=>throw new InvalidOperationException("Нет имени для диалога "+id+", персонаж "+who)
            };
        public static string Title(string id)=>CampaignCatalog.Load().conversations[id].title
            ? Read($"txt:{id}[0]/n[0]/t[0]") : Read("key:keyPip[0]/n[0]");
        // The original final lesson refers to keyPet. Only whistle actions are available in this version.
        private const string WhistleHint="unity/campaign/whistle";
        internal static string LineKey(string id,int index)
        {
            if(id==PhoenixFriendship.WhistleLesson && index==3)return WhistleHint;
            // The PipBuck plays the last three lines of the intercepted call verbatim.
            // Keep the PipBuck portrait, but reuse the actual recording's translation.
            if(id=="dialRanger1" && index is >=3 and <=5)return $"txt:dialMinst3[0]/n[0]/r[{index+17}]";
            return $"txt:{id}[0]/n[0]/r[{index}]";
        }
        public static string Line(string id,int index,string name,KeyboardBindings keys=null)
        {
            string key=LineKey(id,index);
            string text=GameLocalization.DialogueVariant(Read(key));
            // The numbered fields follow s1...s5 on the original terminal pages.
            if(id=="begDialInvent" && index is 0 or 2)
            {
                if(keys==null)throw new InvalidOperationException($"Нет настроек управления для {id}, страница {index}.");
                return index==0
                    ?text.Replace("@1",keys.Label(PlayerBinding.Inventory)).Replace("@2",keys.Label(PlayerBinding.PipItems))
                    :text.Replace("@1",keys.Label(PlayerBinding.UseItem)).Replace("@2",keys.Label(PlayerBinding.NextItem))
                        .Replace("@3",keys.Label(PlayerBinding.PreviousItem)).Replace("@4",keys.Label(PlayerBinding.Heal))
                        .Replace("@5",keys.Label(PlayerBinding.UseItem));
            }
            return key==WhistleHint
                ?string.Format(text,GameLocalization.Original("item:whistle[0]/n[0]"),PhoenixCompanion.CallDelay)
                :text.Replace("@lp",name);
        }

        internal static string QuestKey(string id,int? step=null)=>$"txt:{id}{step}[0]/n[0]";
        internal static string QuestInfoKey(string id)=>$"txt:{id}[0]/info[0]";

        public static string Quest(string id,CampaignState state,ActorState player)
        {
            // The gear quest has an intentionally empty <info/> in the source.
            if(id==GearHunt.Id)return Read(QuestKey(id,1))+$" {state.tutorialGears}/{GearHunt.Required}";
            var body=new StringBuilder(GameLocalization.DialogueVariant(Read(QuestInfoKey(id))));
            var task=CampaignCatalog.Load().quests[id];
            foreach(var step in task.steps)
            {
                int given=task.delivery?CampaignOrders.Given(state,id,step):0;
                if(step.concealed && given==0 && CampaignOrders.Available(player,step)==0)continue;
                bool done=state.Done(id,step.number) || task.collection && !task.delivery && step.collect!=null &&
                    CampaignOrders.Available(player,step)==step.count;
                bool revealed=id=="storyMain" && state.Done(id,2) && step.number is 3 or 4;
                if(id==CampaignSearch.Quest && step.number is 2 or 3)
                    revealed=state.conversations.Contains(step.number==2?CampaignSearch.CampArrival:"slNote1");
                if(id=="storyFbattle")revealed=step.number==5?state.Done(id,2):state.Done(id,step.number-1);
                if(id==CampaignStorm.Quest && step.number>1)
                    revealed=state.Done(id,step.number==4?2:step.number-1);
                if(id=="storyCanter" && step.number is 2 or 3)revealed=state.Done(id,step.number-1);
                if(id=="storyHome" && step.number>1)revealed=state.Done(id,step.number-1);
                if(id=="storyEncl" && step.number is 2 or 3)revealed=state.Done(id,1);
                if(id==CampaignAllies.Camp && step.number>1)revealed=state.Done(id,step.number-1);
                if(id==CampaignAllies.Community)revealed=step.number switch
                {
                    2=>state.Done(id,1),3 or 4 or 5 or 6=>state.Done(id,2),
                    7=>CampaignAllies.CanReport(state),8=>state.Done(id,7),_=>false
                };
                if(id==CampaignPatient.Id)revealed=step.number==4?state.Done(id,3):state.Done(id,1);
                if(id=="storyRanger")revealed=step.number switch
                {
                    2 or 8=>state.Done(id,1),3=>state.conversations.Contains("dialRanger2"),4=>state.Done(id,3),
                    7=>state.Done(id,4),5=>state.Done(id,7),6=>state.Done(id,5),_=>false
                };
                if(id=="storyMane" && step.number is >=2 and <=4)revealed=state.Done(id,step.number-1);
                if(id=="storyMeet" && state.conversations.Contains("meetDial1"))
                {
                    if(step.number==2)continue;
                    if(step.number==3)revealed=true;
                }
                if(step.hidden && !done && !revealed)continue;
                body.Append("\n\n").Append(done?"[+] ":"[ ] ").Append(Read(QuestKey(id,step.number)));
                if(id==CryoTrial.Id && state.cryo is {} counter && step.number is 4 or 5)
                    body.Append($" · {(step.number==4?counter.grenadeKills:counter.mineKills)}/{step.count}");
                if(id==PhoenixFriendship.Id && step.number==1)body.Append($" · {state.phoenix?.fed.Count??0}/{step.count}");
                if(id==CampaignCaptives.Id)body.Append($" · {state.freedCaptives?.Count??0}/{step.count}");
                if(task.hunt!=null && step.collect!=null)body.Append($" · {CampaignHunts.Count(state,id,task)}/{task.targetCount}");
                if(task.delivery && step.collect!=null)body.Append($" · {given}/{step.count}");
            }
            return body.ToString();
        }
    }

    internal sealed class CampaignDialoguePanel
    {
        private readonly GameObject root;
        private readonly CoopSession session;
        private readonly Text title,body,speaker,count;
        private readonly RawImage portrait;
        private DialoguePortraits portraits;
        private readonly Button previous,next,close;
        private readonly RectTransform panel;
        private readonly ScrollRect scroll;
        private readonly Scrollbar bar;
        private readonly AreaMusic music;
        private CampaignFall fall;
        private CampaignEndingView ending;
        internal CampaignEndingView Defeat {get;private set;}
        internal KeyboardBindings Bindings {get;set;}=KeyboardBindings.Defaults;
        internal CampaignEndingView Ending=>ending;
        private string cinematic;
        private bool descending;
        private float retryDescentAt;
        private string id,world,branch,autoShown;
        private string liveSceneLevel;
        private readonly HashSet<string> advisedRooms=new(StringComparer.Ordinal);
        private string reader,adviceRoom;
        internal string AdviceDestination {get;private set;}
        internal int FallClipsPlayed=>fall?fall.Played:0;
        internal Rect FallFrame=>fall?fall.Screen.rectTransform.rect:default;
        private int index;
        private int stationTick=-1;
        private TunnelLesson.Phase? lessonPhase;
        private TunnelLesson Lesson=>session.LocalActor?.level=="begin" && session.World?.campaign?.lesson is {} scene &&
            scene.dialogue==id && scene.phase!=TunnelLesson.Phase.Granted?scene:null;
        internal int PageIndex=>index;
        private CampaignMeeting Station=>id==TutorialStation.Dialogue && session.LocalActor?.level=="begin"
            ?CampaignMeeting.Find(session.World?.campaign,"begin"):null;
        internal Button Continue=>next;
        internal string Current=>id;
        public bool IsOpen=>root.activeSelf;
        public CampaignDialoguePanel(Transform parent,HudElements ui,CoopSession session,AreaMusic music=null)
        {
            this.music=music;
            this.session=session;
            root=ui.Panel(parent,"Диалог",Vector2.zero,Vector2.zero);
            var shade=(RectTransform)root.transform;
            shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;
            root.GetComponent<Image>().color=new Color(0,0,0,.4f);
            panel=(RectTransform)ui.Panel(shade,"Реплика",new Vector2(0,12),new Vector2(840,220)).transform;
            panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,0);
            panel.GetComponent<Image>().color=new Color(.025f,.061f,.052f,1);
            var border=ui.Panel(panel,"Верхняя граница",Vector2.zero,new Vector2(840,2)).GetComponent<Image>();
            border.color=new Color(.22f,.72f,.45f);border.raycastTarget=false;
            Text Field(int x,int y,int width,int height,int size)
            {
                var field=ui.Label(panel,"",new Vector2(x,-y),new Vector2(width,height));
                field.resizeTextForBestFit=true;field.resizeTextMinSize=12;field.resizeTextMaxSize=size;
                field.supportRichText=false;field.alignment=TextAnchor.MiddleLeft;
                LocalizedUiText.Bind(field,()=>field.text);
                return field;
            }
            portrait=new GameObject("Портрет говорящего",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            portrait.transform.SetParent(panel,false);
            portrait.raycastTarget=false;
            portrait.enabled=false;
            title=Field(28,9,680,32,23);
            count=Field(710,9,100,32,17);count.alignment=TextAnchor.MiddleRight;
            speaker=Field(28,44,780,26,18);speaker.color=new Color(1,.83f,.36f);
            var view=ui.Panel(panel,"Область чтения",new Vector2(28,-74),new Vector2(760,64));
            view.GetComponent<Image>().color=Color.clear;
            view.AddComponent<RectMask2D>();
            scroll=view.AddComponent<ScrollRect>();
            scroll.horizontal=false;scroll.inertia=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity=42;
            body=ui.Label(view.transform,"",Vector2.zero,new Vector2(760,64));
            body.fontSize=20;body.alignment=TextAnchor.UpperLeft;body.supportRichText=false;
            LocalizedUiText.Bind(body,()=>body.text);
            scroll.content=body.rectTransform;
            var track=ui.Panel(panel,"Прокрутка реплики",new Vector2(799,-74),new Vector2(12,64));
            track.GetComponent<Image>().color=new Color(.07f,.18f,.12f);
            var handle=ui.Panel(track.transform,"Ползунок",Vector2.zero,Vector2.zero).GetComponent<Image>();
            handle.rectTransform.pivot=new Vector2(.5f,.5f);
            handle.color=new Color(.34f,.78f,.47f);
            bar=track.AddComponent<Scrollbar>();bar.direction=Scrollbar.Direction.BottomToTop;
            bar.handleRect=handle.rectTransform;bar.targetGraphic=handle;
            scroll.verticalScrollbar=bar;
            previous=ui.Button(panel,"←",new Vector2(28,-282),new Vector2(74,46),()=>{if(index>0){index--;Draw();}});
            next=ui.Button(panel,()=>CampaignText.Read("gui:contgame[0]/n[0]"),new Vector2(544,-282),new Vector2(268,46),Advance);
            close=ui.Button(panel,()=>CampaignText.Read("pip:mainclose[0]/n[0]"),new Vector2(114,-282),new Vector2(195,46),Dismiss);
            Close();
        }
        public void Escape()
        {
            if(Defeat && Defeat.gameObject.activeSelf)Defeat.Advance();
            else if(ending && ending.Waiting)ending.Advance();
            else if(fall && fall.Busy)fall.Skip();
            else Dismiss();
        }
        private void Dismiss()
        {
            if(id is AwaySafe.Dialogue or SpectreState.Dialogue || liveSceneLevel==CouncilVisit.Level && id==CouncilVisit.Dialogue)Finish(id);
            else Close();
        }
        public void Close()
        {
            adviceRoom=AdviceDestination=null;
            liveSceneLevel=null;
            stationTick=-1;
            lessonPhase=null;
            cinematic=null;
            descending=false;
            retryDescentAt=0;
            if(fall)fall.End();
            if(ending)ending.End();
            if(Defeat)Defeat.End();
            root.SetActive(false);
            id=null;
        }
        private CampaignEndingView CreateEnding()
        {
            var prefab=GameAssets.Load<GameObject>(CampaignEndingView.AssetKey);
            if(!prefab)throw new InvalidOperationException("Нет эпилога "+CampaignEndingView.AssetKey);
            var view=UnityEngine.Object.Instantiate(prefab,root.transform,false).GetComponent<CampaignEndingView>();
            view.transform.SetAsFirstSibling();
            view.Validate();
            return view;
        }
        public void Observe(bool ready)
        {
            var actor=session.LocalActor;
            var state=session.World?.campaign;
            if(actor==null || state==null || reader!=actor.id || world!=session.World.worldId || branch!=session.World.branchId)
            {
                advisedRooms.Clear();reader=actor?.id;
                Close();autoShown=null;world=session.World?.worldId;branch=session.World?.branchId;
            }
            if(actor==null || state==null || actor.down || actor.health<=0)
            {
                if(id is AwaySafe.Dialogue or SpectreState.Dialogue || autoShown==CouncilVisit.Dialogue)autoShown=null;
                Close();
                return;
            }
            if(Defeat && Defeat.gameObject.activeSelf)
            {
                if(actor.level=="hub")return;
                Close();
            }
            if(ready && session.TakeCampaignDefeat(actor))
            {
                Close();
                if(!Defeat)
                {
                    Defeat=CreateEnding();
                    Defeat.ConfigureDefeat();
                }
                root.transform.SetAsLastSibling();
                root.SetActive(true);
                panel.gameObject.SetActive(false);
                Defeat.Begin(actor.character,state.reputation,body.font,music,Close);
                return;
            }
            var pending=CampaignProgress.Pending(state,actor.level);
            if(adviceRoom!=null && (actor.level!=adviceRoom || pending!=null))Close();
            // При подтверждении другим игроком освобождаем экран для общей сцены.
            // Чтение старой записи из журнала не зависит от сетевого диалога.
            if(liveSceneLevel!=null && (actor.level!=liveSceneLevel || pending!=id))Close();
            if((id is AwaySafe.Dialogue or SpectreState.Dialogue) && pending!=id)Close();
            if(lessonPhase!=null)
            {
                if(Lesson is not {} lesson)Close();
                else if(lesson.phase!=lessonPhase)
                {
                    index=lesson.Page;
                    Draw();
                }
            }
            if(stationTick>=0)
            {
                if(Station is not {} station)Close();
                else if(station.tick!=stationTick)
                {
                    index=TutorialStation.Page(station.tick);
                    Draw();
                }
            }
            if(ending && ending.gameObject.activeSelf && (actor.level!="grave" || pending!="dial_endgame"))
            {
                Close();
                return;
            }
            // A slower decoder may still be showing the last frames when the other
            // pilot confirms arrival. Let it finish before revealing the cemetery.
            if(descending && fall.Busy && actor.level==GraveOpening.Level)return;
            if(actor.level==CampaignFinal.Reactor && state.descending && pending==CampaignFinal.LastLine)
            {
                // ready excludes an already open dialogue. A cue within this scene
                // replaces the current frame just like the preceding FB7/FB8 cues.
                if(!descending && (cinematic!=null || ready))
                {
                    if(cinematic!=pending)Open(pending);
                    else PlayDescent();
                }
                else if(retryDescentAt>0 && Time.unscaledTime>=retryDescentAt)
                {
                    // Travel can be refused, e.g. while the destination is paused.
                    retryDescentAt=0;
                    Show(pending);
                    index=CampaignCatalog.Load().Length(pending)-1;
                    Draw();
                }
                return;
            }
            // Another party member may have advanced the shared scene, including during playback.
            if(cinematic!=null && (actor.level!=CampaignFinal.Reactor || pending!=cinematic))
            {
                if(actor.level==CampaignFinal.Reactor && pending is ("dialFB8" or "dialFB9"))
                {
                    autoShown=pending;
                    Open(pending);
                }
                else Close();
                return;
            }
            if(!ready || IsOpen)return;
            if(pending==null && FactoryContentSources.LevelAdvice(session.World,actor) is {} advice &&
                CampaignAreas.InArea(actor,advice.Bounds) && advisedRooms.Add(actor.level))
            {
                adviceRoom=actor.level;
                AdviceDestination=advice.Destination;
                root.transform.SetAsLastSibling();
                root.SetActive(true);
                Show(null);
                return;
            }
            if(pending==null && CampaignProgress.Repeatable(autoShown))autoShown=null;
            if(pending!=null && (actor.level==CampRooms.Bar || CampDialogue.Optional(pending) || CampDialogue.SpeakerFor(pending)!=null || pending is RangerOrders.Pickup or PowerArmorOrder.Report or LostPistol.Offer or LostPistol.Report || CampaignOrders.Dialogue(pending) || !pending.StartsWith("vendor_",StringComparison.Ordinal)) && pending!=autoShown)
            {
                autoShown=pending;
                Open(pending);
            }
        }
        public void Open(string dialogue)
        {
            var actor=session.LocalActor;
            var state=session.World?.campaign;
            if(state==null || actor==null || actor.down ||
                (!state.conversations.Contains(dialogue) && CampaignProgress.Pending(state,actor.level)!=dialogue))return;
            adviceRoom=AdviceDestination=null;
            // The ending and the fall own their playback until their next cue.
            liveSceneLevel=null;
            root.transform.SetAsLastSibling();root.SetActive(true);
            if(actor.level=="grave" && dialogue=="dial_endgame" && !state.conversations.Contains(dialogue))
            {
                if(!ending)ending=CreateEnding();
                id=null;
                panel.gameObject.SetActive(false);
                ending.Begin(actor.character,state.reputation,body.font,music,()=>Show(dialogue));
                return;
            }
            if(actor.level==CampaignFinal.Reactor && dialogue is ("dialFB7" or "dialFB8" or "dialFB9") &&
                !state.conversations.Contains(dialogue))
            {
                if(!fall)
                {
                    var prefab=GameAssets.Load<GameObject>(CampaignFall.AssetKey);
                    if(!prefab)throw new InvalidOperationException("Нет постановочной сцены "+CampaignFall.AssetKey);
                    fall=UnityEngine.Object.Instantiate(prefab,root.transform,false).GetComponent<CampaignFall>();
                    fall.transform.SetAsFirstSibling();
                    fall.Validate();
                }
                cinematic=dialogue;
                id=null;
                panel.gameObject.SetActive(false);
                if(state.descending && dialogue==CampaignFinal.LastLine)PlayDescent();
                else fall.Begin(dialogue,false,music,()=>Show(dialogue));
                return;
            }
            // Bind an ordinary live conversation to its authoritative pending line.
            // A completed journal entry stays readable when somebody advances the story.
            if(CampaignProgress.Pending(state,actor.level)==dialogue)liveSceneLevel=actor.level;
            Show(dialogue);
        }
        private void Show(string dialogue)
        {
            id=dialogue;
            index=Station is {} station?TutorialStation.Page(station.tick):Lesson?.Page??0;
            // All three held frames place the characters low in the sky.
            bool above=cinematic!=null;
            panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,above?1:0);
            panel.anchoredPosition=new Vector2(0,above?-12:12);
            panel.gameObject.SetActive(true);
            Draw();
        }
        public void Draw()
        {
            if(Defeat && Defeat.gameObject.activeSelf)Defeat.Draw();
            if(ending && ending.Waiting)ending.Draw();
            if(IsOpen && AdviceDestination!=null)
            {
                title.text=WorldMapPanel.RegionName(AdviceDestination);
                count.text=speaker.text=string.Empty;
                body.text=CampaignText.LevelAdvice(AdviceDestination,session.LocalActor.progression.Level);
                LayoutLine(null);
                previous.interactable=false;
                next.interactable=true;
                return;
            }
            if(!IsOpen || id==null)return;
            var catalog=CampaignCatalog.Load();
            var source=CampaignCatalog.Source(id,index);
            var name=session.LocalActor.character;
            title.text=CampaignText.Title(id);
            count.text=$"{index+1} / {catalog.Length(id)}";
            var who=catalog.conversations[source.id].speakers[source.line];
            speaker.text=CampaignText.Speaker(id,who,name,CampaignText.Read);
            body.text=CampaignText.Line(source.id,source.line,name,Bindings);
            LayoutLine(who);
            stationTick=Station?.tick??-1;
            var lesson=Lesson;
            lessonPhase=lesson?.phase;
            previous.interactable=lesson!=null?lesson.CanClick && index>lesson.Page:stationTick<0?index>0:index>3;
            next.interactable=lesson?.CanClick??(stationTick is -1 or TutorialStation.Third or TutorialStation.Ready);
        }
        private void LayoutLine(string who)
        {
            // Portraits are authored per line, including changes of expression for the same speaker.
            bool show=!string.IsNullOrEmpty(who);
            portrait.enabled=show;
            if(show)
            {
                if(!portraits)portraits=DialoguePortraits.Load();
                portrait.texture=portraits.Texture;
                var uv=portraits.Resolve(who,CampaignSuit.Active(session.LocalActor));
                portrait.uvRect=uv;
                var size=new Vector2(uv.width*portrait.texture.width,uv.height*portrait.texture.height);
                size*=Mathf.Min(136/size.x,116/size.y);
                HudElements.Rect(portrait.rectTransform,new Vector2(84-size.x*.5f,-130+size.y),size);
            }
            int offset=show?144:0,width=760-offset;
            HudElements.Rect(title.rectTransform,new Vector2(28+offset,-9),new Vector2(680-offset,32));
            HudElements.Rect(speaker.rectTransform,new Vector2(28+offset,-44),new Vector2(780-offset,26));
            var view=(RectTransform)scroll.transform;
            view.anchoredPosition=new Vector2(28+offset,-74);
            body.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
            // Keep the controls stationary at the bottom. Short replies leave the scene visible.
            float full=Mathf.Ceil(body.preferredHeight)+4;
            float visible=Mathf.Clamp(full,56,cinematic!=null?164:208);
            panel.sizeDelta=new Vector2(840,74+visible+68);
            body.rectTransform.sizeDelta=new Vector2(width,Mathf.Max(full,visible));
            body.rectTransform.anchoredPosition=Vector2.zero;
            view.sizeDelta=new Vector2(width,visible);
            ((RectTransform)bar.transform).sizeDelta=new Vector2(12,visible);
            scroll.vertical=full>visible;
            bar.gameObject.SetActive(scroll.vertical);
            bar.SetValueWithoutNotify(1);
            void Place(Button button,float x)=>((RectTransform)button.transform).anchoredPosition=new Vector2(x,-84-visible);
            Place(previous,28);Place(close,114);Place(next,544);
        }
        private void Advance()
        {
            if(AdviceDestination!=null){Close();return;}
            if(!IsOpen || id==null)return;
            if(stationTick==TutorialStation.Third)
            {
                session.FinishDialogue(TutorialStation.Confirm);
                return;
            }
            if(!next.interactable)return;
            if(id==TunnelLesson.Exit && index==2 && lessonPhase==TunnelLesson.Phase.First)
            {
                session.FinishDialogue(TunnelLesson.ConfirmExit);
                return;
            }
            if(index+1<CampaignCatalog.Load().Length(id)){index++;Draw();return;}
            var finished=id;
            if(cinematic==CampaignFinal.LastLine)
            {
                if(descending)ConfirmDescent();
                else session.FinishDialogue(CampaignFinal.Descent);
                return;
            }
            Finish(finished);
        }
        private void PlayDescent()
        {
            descending=true;
            autoShown=cinematic=CampaignFinal.LastLine;
            id=null;
            panel.gameObject.SetActive(false);
            fall.Begin(cinematic,true,music,ConfirmDescent);
        }
        private void ConfirmDescent()
        {
            id=null;
            panel.gameObject.SetActive(false);
            if(session.LocalActor?.level!=CampaignFinal.Reactor || session.World?.campaign?.descending!=true)return;
            retryDescentAt=Time.unscaledTime+2;
            session.FinishDialogue(CampaignFinal.LastLine);
        }
        private void Finish(string finished)
        {
            // The destination may be paused. Keep the final page available for a retry
            // until the host confirms travel and Observe closes it for all readers.
            if((liveSceneLevel!=null || finished==CampaignFinal.Ending) && CampaignRoute.Departure(finished)!=null &&
                CampaignProgress.Pending(session.World?.campaign,session.LocalActor?.level)==finished)
            {
                session.FinishDialogue(finished);
                return;
            }
            // Keep the frame and soundtrack until the host confirms the next cue.
            bool waiting=cinematic is "dialFB7" or "dialFB8";
            if(waiting)id=null;
            else Close();
            if(CampaignProgress.Pending(session.World?.campaign,session.LocalActor?.level)==finished)
                session.FinishDialogue(finished);
            else if(waiting)Close();
        }
    }
}
