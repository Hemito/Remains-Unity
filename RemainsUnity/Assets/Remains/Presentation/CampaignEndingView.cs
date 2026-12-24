using System;
using System.Collections;
using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // World.endgame and GameData.endgame. The click continues to dial_endgame.
    public sealed class CampaignEndingView : MonoBehaviour
    {
        public const string AssetKey="Presentation/CampaignEnding";
        public Text Story,Caption;
        public ScrollRect Scroll;
        public Button Continue;
        public Texture2D DefeatArt;
        public AudioClip GoodMusic;
        public CanvasGroup Shade,Page;
        private AreaMusic music;
        private Action resume;
        private string character;
        private bool good,defeat;
        public bool Waiting=>gameObject.activeSelf && Continue.interactable;

        public void Validate()
        {
            if(!Story || !Caption || !Scroll || !Continue || !GoodMusic || !Shade || !Page ||
                !Scroll.verticalScrollbar || Scroll.content!=Story.rectTransform ||
                GoodMusic.name!="music_fall_2" || !Page.TryGetComponent<RawImage>(out var art) ||
                !art.texture || art.texture.width!=1920 || art.texture.height!=1000 ||
                !DefeatArt || DefeatArt==art.texture || DefeatArt.width!=1920 || DefeatArt.height!=1000)
                throw new InvalidOperationException("Не настроены текст, прокрутка, фон или музыка "+AssetKey);
        }
        // visualScene.gameover (955) has the red text above the emblem. Use a
        // separate instance so a later successful ending retains its authored layout.
        internal void ConfigureDefeat()
        {
            defeat=true;
            Page.GetComponent<RawImage>().texture=DefeatArt;
            Story.alignment=TextAnchor.UpperCenter;
            Story.color=new Color(1,.27f,.21f);
            Story.fontSize=15;
            Story.lineSpacing=.95f;
            Story.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,1120);
            Scroll.GetComponent<RectTransform>().SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,1120);
            Scroll.verticalScrollbar.GetComponent<RectTransform>().anchoredPosition=new Vector2(578,0);
            Continue.GetComponent<RectTransform>().anchoredPosition=new Vector2(420,-286);
            foreach(var rect in new[]{Scroll.GetComponent<RectTransform>(),Scroll.verticalScrollbar.GetComponent<RectTransform>()})
            {
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,224);
                rect.anchoredPosition=new Vector2(rect.anchoredPosition.x,217);
            }
        }
        public void Begin(string name,int reputation,Font font,AreaMusic mixer,Action done)
        {
            character=name;
            good=!defeat && CampaignFinal.GoodEnding(reputation);
            music=mixer;
            resume=done;
            Story.font=Caption.font=font;
            Continue.onClick.RemoveListener(Advance);
            Continue.onClick.AddListener(Advance);
            Continue.interactable=false;
            Shade.alpha=Page.alpha=0;
            gameObject.SetActive(true);
            Draw();
            StartCoroutine(FadeIn());
        }
        public void Draw()
        {
            if(!gameObject.activeSelf)return;
            Caption.text=CampaignText.Read("gui:contgame[0]/n[0]");
            string ending=defeat ? CampaignText.Read("gui:end_bad[0]/n[0]") :
                good ? CampaignText.Read("gui:end_good[0]/n[0]") : CampaignText.Read("gui:end_norm[0]/n[0]");
            Story.text=ending.Replace("@lp",character);
            Story.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Ceil(Story.preferredHeight)+4);
            if(defeat)Scroll.verticalScrollbar.gameObject.SetActive(Story.rectTransform.rect.height>Scroll.GetComponent<RectTransform>().rect.height);
            Scroll.StopMovement();
            Scroll.verticalNormalizedPosition=1;
        }
        private static IEnumerator Fade(CanvasGroup layer,float target,float seconds)
        {
            while(layer.alpha!=target)
            {
                layer.alpha=Mathf.MoveTowards(layer.alpha,target,Time.unscaledDeltaTime/seconds);
                yield return null;
            }
        }
        private IEnumerator FadeIn()
        {
            if(defeat)Shade.alpha=1;
            else
            {
                yield return Fade(Shade,1,100f/30);
                yield return new WaitForSecondsRealtime(6-100f/30);
            }
            if(good && music)music.Cinematic(GoodMusic,true);
            yield return Fade(Page,1,1);
            Continue.interactable=true;
            Debug.Log($"Campaign endgame {(defeat?"end_bad":good?"end_good":"end_norm")} chars={Story.text.Length} height={Story.rectTransform.rect.height}",this);
        }
        public void Advance()
        {
            if(!Waiting)return;
            Continue.interactable=false;
            StartCoroutine(FadeOut());
        }
        private IEnumerator FadeOut()
        {
            if(defeat)yield return Fade(Shade,0,.25f);
            else
            {
                yield return Fade(Page,0,50f/30);
                yield return new WaitForSecondsRealtime(2-50f/30);
            }
            var done=resume;
            resume=null;
            done?.Invoke();
        }
        public void End()
        {
            gameObject.SetActive(false);
            resume=null;
            if(good && music)music.Cinematic(null,false);
            music=null;
        }
    }
}
