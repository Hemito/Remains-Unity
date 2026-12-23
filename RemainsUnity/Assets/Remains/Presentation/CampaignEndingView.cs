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
        public AudioClip GoodMusic;
        public CanvasGroup Shade,Page;
        private AreaMusic music;
        private Action resume;
        private string character;
        private bool good;
        public bool Waiting=>gameObject.activeSelf && Continue.interactable;

        public void Validate()
        {
            if(!Story || !Caption || !Scroll || !Continue || !GoodMusic || !Shade || !Page ||
                !Scroll.verticalScrollbar || Scroll.content!=Story.rectTransform ||
                GoodMusic.name!="music_fall_2" || !Page.TryGetComponent<RawImage>(out var art) ||
                !art.texture || art.texture.width!=1920 || art.texture.height!=1000)
                throw new InvalidOperationException("Не настроены текст, прокрутка, фон или музыка "+AssetKey);
        }
        public void Begin(string name,int reputation,Font font,AreaMusic mixer,Action done)
        {
            character=name;
            good=CampaignFinal.GoodEnding(reputation);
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
            Story.text=CampaignText.Read(good?"gui:end_good[0]/n[0]":"gui:end_norm[0]/n[0]").Replace("@lp",character);
            Story.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Ceil(Story.preferredHeight)+4);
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
            yield return Fade(Shade,1,100f/30);
            yield return new WaitForSecondsRealtime(6-100f/30);
            if(good && music)music.Cinematic(GoodMusic,true);
            yield return Fade(Page,1,1);
            Continue.interactable=true;
            Debug.Log($"Campaign endgame {(good?"end_good":"end_norm")} chars={Story.text.Length} height={Story.rectTransform.rect.height}",this);
        }
        public void Advance()
        {
            if(!Waiting)return;
            Continue.interactable=false;
            StartCoroutine(FadeOut());
        }
        private IEnumerator FadeOut()
        {
            yield return Fade(Page,0,50f/30);
            yield return new WaitForSecondsRealtime(2-50f/30);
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
