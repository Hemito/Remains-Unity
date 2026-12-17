using System.Collections;
using System.IO;
using UnityEngine;

namespace Remains.Experiments
{
    // Проверка готового Windows-плеера с графикой при 1280×720.
    static class MenuFireCheck
    {
        public static IEnumerator Run(Camera camera)
        {
            if (Screen.width != 1280 || Screen.height != 720)
            {
                Debug.LogError($"Проверка костра ожидает 1280×720, получено {Screen.width}×{Screen.height}.");
                Application.Quit(1);
                yield break;
            }
            Time.captureFramerate = FireCycle.Fps;
            var target = RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            bool camp = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-captureCamp")>=0;
            var region = camp ? new RectInt(0,0,1280,720) : new RectInt(310,105,320,240);
            var image = new Texture2D(region.width,region.height,TextureFormat.RGB24,false);
            string prefix = camp ? "CampLoop" : "FireLoop";
            Color32[] first = null;
            int flame = 0, ground = 0, bright = 0, seam = 0;
            for (int frame=0; frame<=FireCycle.FrameCount; frame++)
            {
                yield return new WaitForEndOfFrame();
                var previous = RenderTexture.active;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(region.x,region.y,region.width,region.height),0,0);
                RenderTexture.active = previous;
                image.Apply();
                File.WriteAllBytes(Path.Combine(Application.temporaryCachePath,$"{prefix}-{frame:D3}.png"),image.EncodeToPNG());
                var now = image.GetPixels32();
                if (first==null) { first = now; continue; }
                for (int y=0;y<240;y++)
                for (int x=0;x<320;x++)
                {
                    int i = (y+105-region.y)*region.width+x+310-region.x;
                    int change = Mathf.Abs(now[i].r-first[i].r);
                    if (frame==FireCycle.FrameCount && change>2) seam++;
                    if (y>80 && x>=115 && x<=200)
                    {
                        if (change>40) flame++;
                        if (now[i].r>235 && now[i].g>170) bright++;
                    }
                    else if (y<75 && change>4) ground++;
                }
            }
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
            bool ok = flame>100 && ground>100 && bright>100 && seam<10;
            Debug.Log($"MenuFire {(ok ? "PASS" : "FAIL")} огонь={flame}, земля={ground}, яркость={bright}, стык={seam}, кадры={Application.temporaryCachePath}");
            Application.Quit(ok ? 0 : 1);
        }
    }
}
