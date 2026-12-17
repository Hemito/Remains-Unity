using System;
using System.IO;
using Remains.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Experiments
{
    public static class MenuLightChecks
    {
        const string Folder = "Assets/MenuLightLab/";
        const string PathScene = Folder+"MenuLightLab.unity";

        public static void Check()
        {
            var scene = EditorSceneManager.OpenScene(PathScene);
            var lab = Array.Find(scene.GetRootGameObjects(), go => go.GetComponent<MenuLightLab>() != null)
                .GetComponent<MenuLightLab>();
            var material = lab.Background.material;
            if (ShaderUtil.ShaderHasError(material.shader) || lab.Panels.Length != 5)
                throw new InvalidOperationException("Ошибка шейдера или состава меню.");
            var camera = lab.MenuCamera;
            var target = RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var copy = new Material(material);
            lab.Background.material = copy;
            camera.targetTexture = target;
            var image = new Texture2D(1280,720,TextureFormat.RGB24,false);
            Color32[] Frame(string name)
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0,0,1280,720),0,0);
                image.Apply();
                File.WriteAllBytes("Logs/MenuLight-"+name+".png",image.EncodeToPNG());
                return image.GetPixels32();
            }
            try
            {
                Frame("preview");
                const float testPower = CampAnimation.FirePower;
                var atlas = copy.GetTexture("_Flame");
                if (!atlas || atlas.width!=FireCycle.Width*FireCycle.Columns || atlas.height!=FireCycle.Height*FireCycle.Rows)
                    throw new InvalidOperationException($"Некорректный атлас огня: {atlas?.width}×{atlas?.height}.");
                copy.SetFloat("_Shadows",1);
                for (int percent=0; percent<100; percent+=25)
                {
                    copy.SetFloat("_Power",testPower*percent/100f);
                    Frame($"power-{percent}");
                }
                copy.SetFloat("_Power",testPower);
                var shadows = Frame("power-100");
                var ponies = copy.GetTexture("_Ponies");
                if (!ponies)
                    throw new InvalidOperationException("В материале двора отсутствует атлас пони.");
                Debug.Log($"Атлас пони {ponies.width}×{ponies.height}, {ponies.graphicsFormat}, mip: {ponies.mipmapCount}");
                if (ponies.width!=1254 || ponies.height!=1254 || ponies.mipmapCount<2 ||
                    UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsCompressedFormat(ponies.graphicsFormat))
                    throw new InvalidOperationException("Проверьте размер, сжатие и mip-уровни атласа пони.");
                var source = copy.GetVector("_Source");
                var shiftedSource = source + new Vector4(.048f,0,0,0);
                copy.SetVector("_Source",shiftedSource);
                var moved = Frame("moved");
                if (!copy.GetTexture("_Pot")) throw new InvalidOperationException("В материале нет котелка.");
                // Тень котелка при штатном свете перекрывает тень ближней правой пони.
                // Сравниваем кадры пони без котелка, сам котелок проверяем в полной сцене.
                float showPot = copy.GetFloat("_ShowPot");
                copy.SetFloat("_ShowPot",0);
                var poniesMoved = Frame("ponies-moved");
                copy.SetVector("_Source",source);
                var poniesOnly = Frame("ponies-only");
                for (int caster=1;caster<=5;caster++)
                {
                    if (caster==5) copy.SetFloat("_ShowPot",showPot);
                    var baseline = caster==5 ? shadows : poniesOnly;
                    var shiftedBaseline = caster==5 ? moved : poniesMoved;
                    copy.SetFloat("_SkipCaster",caster);
                    copy.SetVector("_Source",source);
                    var without = Frame($"without-{caster}");
                    copy.SetVector("_Source",shiftedSource);
                    var shiftedWithout = Frame($"shifted-without-{caster}");
                    int pixels=0, changed=0;
                    for (int j=0;j<without.Length;j++)
                    {
                        bool a = without[j].r-baseline[j].r>12;
                        bool b = shiftedWithout[j].r-shiftedBaseline[j].r>12;
                        if (a) pixels++;
                        if (a!=b) changed++;
                    }
                    Debug.Log($"Тень объекта {caster}: площадь {pixels}, изменено {changed} пикселей.");
                    if (pixels<100 || changed<50)
                        throw new InvalidOperationException($"Не подтверждена динамическая тень объекта {caster}.");
                }
                copy.SetFloat("_SkipCaster",0);
                copy.SetVector("_Source",source);
                copy.SetVector("_Weather",CampAnimation.WeatherAt(3.065));
                var strike = Frame("lightning");
                copy.SetFloat("_Lightning",0);
                var wet = Frame("rain");
                copy.SetFloat("_Rain",0);
                var dry = Frame("dry");
                int drops=0, leaks=0, cold=0;
                for (int j=0;j<wet.Length;j++)
                {
                    if (wet[j].b-dry[j].b>6)
                    {
                        if (j/1280<270) leaks++;
                        else drops++;
                    }
                    if (j/1280<230 && strike[j].b-wet[j].b>15) cold++;
                }
                Debug.Log($"Дождь: {drops}, в укрытии: {leaks}, подсветка двора: {cold} пикселей.");
                if (drops<500 || leaks>0 || cold<1000)
                    throw new InvalidOperationException("Проверьте границы дождя и освещение от молнии.");
                copy.SetFloat("_Lightning",1);
                copy.SetFloat("_Rain",1);
                copy.SetVector("_Weather",Vector4.zero);
                int hot = 0;
                for (int y=200;y<290;y++)
                    for (int x=430;x<506;x++)
                    {
                        var pixel = shadows[y*1280+x];
                        if (pixel.r>235 && pixel.g>170) hot++;
                    }
                if (hot<100)
                    throw new InvalidOperationException($"Не видно пламя над поленьями: {hot} ярких пикселей.");
                copy.SetFloat("_Shadows",0);
                var plain = Frame("plain");
                copy.SetVector("_Source",shiftedSource);
                var movedPlain = Frame("movedPlain");
                copy.SetFloat("_Shadows",1);
                int dark = 0, shifted = 0;
                for (int i=0;i<plain.Length;i++)
                {
                    bool a = plain[i].r-shadows[i].r>12;
                    bool b = movedPlain[i].r-moved[i].r>12;
                    if (a) dark++;
                    if (a!=b) shifted++;
                }
                if (dark<150 || shifted<150)
                    throw new InvalidOperationException($"Тени не подтверждены: {dark}, изменено {shifted}.");
                Debug.Log($"MenuLight PASS: затемнено {dark}, изменено {shifted} пикселей.");
            }
            finally
            {
                lab.Background.material = material;
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }
    }
}
