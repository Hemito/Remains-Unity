using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal class StoryCaptionView
    {
        readonly string key;
        readonly Image black;
        readonly Text caption;
        string character;
        internal string Text=>caption.text;
        internal float Darkness=>black.color.a;
        internal float Opacity=>caption.color.a;

        internal StoryCaptionView(Transform parent,HudElements ui,string title,string key)
        {
            this.key=key;
            black=ui.Panel(parent,title,Vector2.zero,Vector2.zero).GetComponent<Image>();
            var rect=black.rectTransform;
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            black.raycastTarget=false;
            caption=ui.Label(rect,"",Vector2.zero,Vector2.zero);
            caption.rectTransform.anchorMin=Vector2.up;caption.rectTransform.anchorMax=Vector2.one;
            caption.rectTransform.offsetMin=new Vector2(32,-126);
            caption.rectTransform.offsetMax=new Vector2(-32,-50);
            caption.alignment=TextAnchor.UpperCenter;
            caption.resizeTextForBestFit=true;caption.resizeTextMinSize=14;caption.resizeTextMaxSize=30;
            caption.raycastTarget=false;caption.supportRichText=false;
            LocalizedUiText.Bind(caption,()=>caption.text);
            black.gameObject.SetActive(false);
        }

        internal void Hide()
        {
            if(black.gameObject.activeSelf)black.gameObject.SetActive(false);
        }

        // inter/GUI.messText. Общая длительность и скорость появления надписи.
        internal static float Caption(int tick,int message)=>System.Math.Clamp(tick<message+150?
            (tick-message+1)*10:message+249-tick,0,100)/100f;

        internal void Draw(float alpha,float textAlpha,string name)
        {
            if(black.color.a!=alpha)black.color=new Color(0,0,0,alpha);
            var color=caption.color;
            if(color.a!=textAlpha){color.a=textAlpha;caption.color=color;}
            bool visible=alpha>0 || textAlpha>0;
            if(visible!=black.gameObject.activeSelf)black.gameObject.SetActive(visible);
            if(textAlpha>0 && (character!=name || string.IsNullOrEmpty(caption.text)))
            {
                character=name;
                Redraw();
            }
        }

        internal void Redraw()
        {
            if(character!=null)caption.text=CampaignText.Read(key).Replace("@lp",character);
        }
    }
}
