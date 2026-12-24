using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal sealed class TunnelOpeningView
    {
        readonly Image black,strip;
        readonly Text title,line;
        int previous=-2;
        string character;
        internal int Page=>previous;
        internal float Darkness=>black.color.a;

        internal TunnelOpeningView(Transform parent,HudElements ui)
        {
            black=ui.Panel(parent,"Пробуждение",Vector2.zero,Vector2.zero).GetComponent<Image>();
            var rect=black.rectTransform;
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            black.raycastTarget=false;
            strip=ui.Panel(rect,"Слова персонажа",Vector2.zero,new Vector2(740,80)).GetComponent<Image>();
            strip.raycastTarget=false;
            strip.rectTransform.anchorMin=strip.rectTransform.anchorMax=strip.rectTransform.pivot=new Vector2(.5f,0);
            strip.rectTransform.anchoredPosition=new Vector2(0,66);
            title=Caption(rect,36);
            line=Caption(strip.transform,24);
            black.gameObject.SetActive(false);

            Text Caption(Transform owner,int size)
            {
                var label=ui.Label(owner,"",Vector2.zero,Vector2.zero);
                label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=Vector2.one;
                label.rectTransform.offsetMin=new Vector2(20,4);label.rectTransform.offsetMax=new Vector2(-20,-4);
                label.alignment=TextAnchor.MiddleCenter;label.supportRichText=false;
                label.resizeTextForBestFit=true;label.resizeTextMinSize=14;label.resizeTextMaxSize=size;
                LocalizedUiText.Bind(label,()=>label.text);
                return label;
            }
        }

        // До первого пакета с часами держим начальное затемнение.
        internal static int Tick(CoopSession session)=>session.LevelTime.HasLocal("begin")
            ?TunnelOpening.Tick(session.World.campaign.lesson,session.LevelTime.ReadSceneTime("begin")):0;

        internal void Refresh(CoopSession session,bool visible)
        {
            var actor=session.LocalActor;
            if(visible && TunnelFlashlight.For(session.World?.campaign,actor) is {collected:true} lamp &&
                session.LevelTime.HasLocal("begin") && session.LevelTime.ReadSceneTime("begin")-lamp.pickedAt is >=0 and <2.5)
            {
                if(previous==3)return;
                previous=3;
                black.color=Color.clear;
                black.gameObject.SetActive(true);
                title.gameObject.SetActive(false);
                strip.gameObject.SetActive(true);
                Redraw();
                return;
            }
            bool show=visible && TunnelOpening.Playing(session.World?.campaign,actor);
            if(!show)
            {
                if(black.gameObject.activeSelf)black.gameObject.SetActive(false);
                previous=-2;
                return;
            }
            int tick=Tick(session);
            if(!black.gameObject.activeSelf)black.gameObject.SetActive(true);
            float alpha=TunnelOpening.Darkness(tick);
            if(black.color.a!=alpha)black.color=new Color(0,0,0,alpha);
            int page=tick<TunnelOpening.Message?-2:TunnelOpening.Line(tick);
            if(page==previous && character==actor.character && tick>=TunnelOpening.Message)return;
            previous=page;
            character=actor.character;
            title.gameObject.SetActive(page==-1);
            strip.gameObject.SetActive(page>=0);
            Redraw();
        }

        internal void Redraw()
        {
            if(previous==-1)title.text=CampaignText.Read("txt:beginMess[0]/n[0]");
            if(previous==3)line.text=Remains.Content.GameLocalization.Ui("ui.intro.flashlight");
            else if(previous>=0)line.text=CampaignText.Line(TunnelOpening.Dialogue,previous,character);
        }
    }
}
