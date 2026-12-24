using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal sealed class WorldModePanel
    {
        private readonly GameObject root;
        internal Button Story {get;}
        internal Button Free {get;}
        internal Button SkipIntro {get;}
        public bool IsOpen=>root.activeSelf;
        private static string Label(bool story)=>story
            ? GameLocalization.Ui("ui.mode.story")
            : GameLocalization.Ui("ui.mode.free");
        internal static string WithMode(string name,bool story)=>name+" · "+Label(story);

        private bool readyRoom;
        private readonly Func<bool> playedBefore;
        private readonly Text recommendation;
        private readonly RectTransform panel,cancelRect;
        public WorldModePanel(Transform parent,HudElements ui,Action<WorldMode,bool> start,Func<bool> playedBefore)
        {
            this.playedBefore=playedBefore;
            root=ui.Panel(parent,"Выбор режима",Vector2.zero,Vector2.zero);
            var shade=(RectTransform)root.transform;
            shade.anchorMin=Vector2.zero;shade.anchorMax=Vector2.one;shade.offsetMin=shade.offsetMax=Vector2.zero;
            root.GetComponent<Image>().color=new Color(0,0,0,.68f);
            panel=(RectTransform)ui.Panel(shade,"Режим мира",Vector2.zero,new Vector2(700,364)).transform;
            panel.anchorMin=panel.anchorMax=panel.pivot=Vector2.one*.5f;
            void Fit(Text text,int max)
            {
                text.alignment=TextAnchor.MiddleCenter;
                text.resizeTextForBestFit=true;text.resizeTextMinSize=13;text.resizeTextMaxSize=max;
            }
            Fit(ui.Label(panel,()=>GameLocalization.Ui("ui.mode.title"),
                new Vector2(20,-22),new Vector2(660,40)),26);
            Button Option(int x,WorldMode mode,Func<string> description)
            {
                var button=ui.Button(panel,()=>Label(mode==WorldMode.OriginalStory),new Vector2(x,-82),
                    new Vector2(316,56),()=>{if(!IsOpen)return;Close();start(mode,readyRoom);});
                Fit(button.GetComponentInChildren<Text>(),22);
                Fit(ui.Label(panel,description,new Vector2(x+10,-144),new Vector2(296,76)),17);
                return button;
            }
            Story=Option(24,WorldMode.OriginalStory,()=>GameLocalization.Ui("ui.mode.storyHint"));
            Free=Option(360,WorldMode.FreePlay,()=>GameLocalization.Ui("ui.mode.freeHint"));
            SkipIntro=ui.Button(panel,()=>CampaignText.Read("gui:opt1[0]/n[0]"),new Vector2(24,-224),
                new Vector2(316,42),()=>{if(!IsOpen)return;Close();start(WorldMode.StorySkipIntro,readyRoom);});
            Fit(SkipIntro.GetComponentInChildren<Text>(),17);
            var cancel=ui.Button(panel,()=>GameLocalization.Ui("source.LanguageSettingsPanel.a7a4033657e89fc9"),new Vector2(220,-290),new Vector2(260,48),Close);
            Fit(cancel.GetComponentInChildren<Text>(),18);
            cancelRect=(RectTransform)cancel.transform;
            recommendation=ui.Label(panel,()=>GameLocalization.Ui("ui.mode.newCharacterHint"),
                new Vector2(24,-270),new Vector2(316,62));
            Fit(recommendation,17);
            recommendation.color=new Color(1,.82f,.42f);
            Close();
        }
        public void Open()=>Open(false);
        public void Open(bool gather)
        {
            bool show=playedBefore();
            recommendation.gameObject.SetActive(show);
            panel.sizeDelta=new Vector2(700,show?418:364);
            cancelRect.anchoredPosition=new Vector2(220,show?-344:-290);
            readyRoom=gather;
            root.transform.SetAsLastSibling();
            root.SetActive(true);
        }
        public void Close()=>root.SetActive(false);
    }
}
