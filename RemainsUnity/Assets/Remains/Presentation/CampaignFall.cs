using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Remains.Presentation
{
    // GameData.lp_fall. The dialogue, not the clip clock, advances the campaign.
    public sealed class CampaignFall : MonoBehaviour
    {
        public const string AssetKey="Presentation/CampaignFall";
        public VideoPlayer Player;
        public RawImage Screen;
        public VideoClip Escape,Ship,Rescue,Descent;
        public AudioClip First,Second;
        private AreaMusic music;
        private Action ready;
        private bool failed;
        public int Played {get;private set;}
        public bool Busy=>ready!=null;

        public void Validate()
        {
            if(!Player || !Screen || Player.playOnAwake || Player.isLooping ||
                Player.renderMode!=VideoRenderMode.APIOnly || Player.audioOutputMode!=VideoAudioOutputMode.None ||
                !First || !Second || First.name!="music_fall_1" || Second.name!="music_fall_2")
                throw new InvalidOperationException("Не настроены проигрыватель, экран или музыка "+AssetKey);
            if(!Screen.TryGetComponent<AspectRatioFitter>(out var fit) ||
                fit.aspectMode!=AspectRatioFitter.AspectMode.FitInParent || !Mathf.Approximately(fit.aspectRatio,1.92f))
                throw new InvalidOperationException("Неверные пропорции экрана lp_fall, ожидаются 1920×1000.");
            Check(Escape,420);Check(Ship,240);Check(Rescue,78);Check(Descent,210);
            static void Check(VideoClip clip,ulong frames)
            {
                if(!clip || clip.width!=1920 || clip.height!=1000 || clip.frameCount!=frames || Math.Abs(clip.frameRate-30)>.01)
                    throw new InvalidOperationException($"Неверная запись {clip}, требуются 1920×1000, 30 кадров/с и {frames} кадров.");
            }
        }

        public void Begin(string dialogue,bool after,AreaMusic mixer,Action onReady)
        {
            if(after && dialogue!="dialFB9")throw new ArgumentException(dialogue);
            var clip=dialogue switch
            {
                "dialFB7"=>Escape,"dialFB8"=>Ship,"dialFB9"=>after?Descent:Rescue,
                _=>throw new ArgumentException(dialogue)
            };
            StopAllCoroutines();
            Player.errorReceived-=Error;
            gameObject.SetActive(true);
            music=mixer;
            music?.Cinematic(clip==Escape?First:Second,clip!=Escape);
            ready=onReady;
            failed=false;
            StartCoroutine(Play(clip));
        }
        private IEnumerator Play(VideoClip clip)
        {
            Screen.enabled=false;
            Player.Stop();
            Player.clip=clip;
            Player.errorReceived+=Error;
            Player.Play();
            float limit=Time.realtimeSinceStartup+12+(float)clip.length;
            // Each clip includes one extra second of still frames; pause before end-of-stream.
            long hold=(long)clip.frameCount-31;
            while(!failed && Player.frame<hold && Time.realtimeSinceStartup<limit)
            {
                if(!Screen.enabled && Player.frame>=0 && Player.texture)
                {
                    Screen.texture=Player.texture;
                    Screen.enabled=true;
                }
                // The last 18 frames of thunder3 (3..50) run under dialFB9.
                if(clip==Rescue && Player.frame>=29 && Busy)Reveal();
                yield return null;
            }
            if(!failed && (Player.frame<hold || !Screen.enabled))
            {
                Debug.LogWarning($"Сцена lp_fall, {clip.name} остановилась на кадре {Player.frame}/{hold}. Продолжаем диалог.",this);
                failed=true;
            }
            if(failed)Screen.enabled=false;
            else
            {
                Player.Pause();
                Played++;
                Debug.Log($"Campaign lp_fall {clip.name} frame={Player.frame}, track={music?.CurrentTrack}",this);
            }
            Player.errorReceived-=Error;
            Reveal();
        }
        private void Error(VideoPlayer player,string error)
        {
            failed=true;
            Debug.LogWarning($"Ошибка lp_fall, {player.clip.name}, кадр {player.frame}. {error}. Продолжаем диалог.",this);
        }
        private void Reveal()
        {
            var action=ready;
            ready=null;
            action?.Invoke();
        }
        public void Skip()
        {
            StopAllCoroutines();
            Player.errorReceived-=Error;
            Player.Pause();
            Reveal();
        }
        public void End()
        {
            if(!gameObject.activeSelf)return;
            gameObject.SetActive(false);
            Player.errorReceived-=Error;
            Player.Stop();
            Screen.texture=null;
            Screen.enabled=false;
            ready=null;
            if(music)music.Cinematic(null,false);
            music=null;
        }
    }
}
