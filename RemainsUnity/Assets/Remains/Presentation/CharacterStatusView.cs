using System;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class CharacterStatusView : MonoBehaviour
    {
        public Button Inventory,Purchase;
        public Button[] Tabs,Rows;
        public PipSkillGauge[] Gauges;
        public Text[] Ranks;
        public Text Summary,Header,RankHeader,Title;
        [Serializable]
        public struct SkillImage
        {
            public string id;
            public Texture2D texture;
            public Rect uv;
            public Texture2D thought;
        }
        public RawImage Illustration,ThoughtTop,ThoughtBottom;
        public SkillImage[] Artwork;
        public PipSkillInput[] Input;

        private bool layoutReady,showingList,showingEffects;
        private string displayedId;
        public void Layout(bool list,string skill,bool effects=false)
        {
            if(layoutReady && list==showingList && skill==displayedId && showingEffects==effects)return;
            layoutReady=true;showingList=list;displayedId=skill;showingEffects=effects;
            bool art=false;
            Texture2D thought=null;
            if(skill!=null)
                foreach(var entry in Artwork)
                    if(entry.id==skill)
                    {
                        thought=entry.thought;
                        Illustration.texture=entry.texture;
                        Illustration.uvRect=entry.uv;
                        float ratio=(entry.uv.width*entry.texture.width)/(entry.uv.height*entry.texture.height);
                        float artHeight=Mathf.Min(164,280/ratio);
                        float width=artHeight*ratio;
                        HudElements.Rect(Illustration.rectTransform,new Vector2((thought?718.5f:680.5f)-width/2,-169+artHeight/2),
                            new Vector2(width,artHeight));
                        art=true;
                        break;
                    }
            if(thought)
            {
                ThoughtTop.texture=ThoughtBottom.texture=thought;
                float alpha=skill==Content.ProgressionCatalog.VagueMemory ? .35f : 1f;
                ThoughtTop.color=ThoughtBottom.color=new Color(1f,1f,1f,alpha);
            }
            ThoughtTop.gameObject.SetActive(thought);
            ThoughtBottom.gameObject.SetActive(thought);
            RankHeader.gameObject.SetActive(list);
            if(list)
            {
                HudElements.Rect(RankHeader.rectTransform,new Vector2(effects?400:210,-53),new Vector2(effects?108:226,23));
            }
            Title.gameObject.SetActive(list);
            Illustration.gameObject.SetActive(art);
            float top=art?250:list?94:112;
            float height=(art?461:464)-top;
            HudElements.Rect(Description.Rect,new Vector2(list?534:468,-top),new Vector2(list?293:329,height));
            HudElements.Rect(Description.Viewport,Vector2.zero,new Vector2(Description.Rect.sizeDelta.x-13,height));
            HudElements.Rect((RectTransform)Description.Scrollbar.transform,
                new Vector2(Description.Rect.sizeDelta.x-9,0),new Vector2(9,height));
        }
        public Scrollbar ListScroll;
        public InventoryDescriptionView Description;

        public void Validate()
        {
            if(!Inventory || !Purchase || !Summary || !Header || !ListScroll || !Description ||
                Tabs==null || Tabs.Length!=5 || Array.Exists(Tabs,t=>!t) ||
                Rows==null || Rows.Length==0 || Array.Exists(Rows,r=>!r || !r.transform.IsChildOf(transform)))
                throw new InvalidOperationException("Статус персонажа: проверьте вкладки, список, описание и действия.");
            var ids=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            if(Artwork==null || Artwork.Length==0 || Array.Exists(Artwork,entry=>
                string.IsNullOrWhiteSpace(entry.id) || !ids.Add(entry.id) || !entry.texture ||
                entry.uv.width<=0 || entry.uv.height<=0 || entry.uv.xMin<0 || entry.uv.yMin<0 ||
                entry.uv.xMax>1 || entry.uv.yMax>1))
                throw new InvalidOperationException("Статус: проверьте ID, текстуры и границы иллюстраций навыков.");
            if(!Title || !RankHeader || !Illustration || !Illustration.texture ||
                Input==null || Input.Length!=Rows.Length || Array.Exists(Input,i=>!i) ||
                Gauges==null || Ranks==null || Gauges.Length!=Rows.Length || Ranks.Length!=Rows.Length ||
                Array.Exists(Gauges,g=>!g) || Array.Exists(Ranks,t=>!t))
                throw new InvalidOperationException("Статус: не назначены шкалы и уровни навыков.");
            if(!ThoughtTop || !ThoughtBottom || ThoughtTop==ThoughtBottom ||
                ThoughtTop.transform.parent!=Illustration.transform || ThoughtBottom.transform.parent!=Illustration.transform)
                throw new InvalidOperationException("Статус: проверьте обе части облачка воспоминаний у иллюстрации.");
            Description.Validate(14);
        }
    }
}
