using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Remains.Editor
{
    // GPU command-snapshot check, not a timing benchmark. All transient commands are queued
    // before any readback: reusing the CPU constants must not overwrite earlier dispatches.
    public static class PolarTransientUniformChecks
    {
        private const int Width=101,Height=83,Burst=24;
        [Serializable] public sealed class Case
        {public string name,structured,uniform;public int samples;public bool exact,positive;}
        [Serializable] public sealed class Report
        {
            public bool success;public string detail,utc;
            public int queuedTransientCalls,publicSampleLimit,uniformReserve=16;
            public long gpuBefore,gpuAfter;public List<Case> cases=new();
        }
        private sealed class Pending
        {public string name;public int count;public RenderTexture structured,uniform;}
        private static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/polar-uniform-20261127"));
        public static void RunBatch()
        {try{Run();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}}
        public static Report Run()
        {
            Directory.CreateDirectory(Output);
            var report=new Report {utc=DateTime.UtcNow.ToString("O"),gpuBefore=LightTextureBudget.Bytes,publicSampleLimit=DirectLight.MaximumSamples};
            var targets=new List<RenderTexture>();var pending=new List<Pending>();
            LevelLightScene scene=null;PolarDirectLight polar=null;
            try
            {
                Require(DirectLight.MaximumSamples==8,"Проверка не должна менять публичный предел восьми transient-точек.");
                var absorption=new float[Width,Height];
                for(int y=6;y<Height-6;y++)absorption[51,y]=y>34 && y<43?.35f:1;
                for(int x=18;x<42;x++)absorption[x,58]=.2f;
                scene=new LevelLightScene(absorption,Vector2.zero,10,Array.Empty<LevelLightScene.ObjectSprite>());
                scene.SetDoors(new[]{new LevelLightScene.Door("uniform-partial",new Rect(4.4f,1,.2f,2),.45,true)},null);
                var sources=new List<LevelLightSource>();var counts=new[]{1,8,2,1,7,3};
                for(int i=0;i<Burst;i++)sources.Add(Source(scene,i,counts[i%counts.Length]));
                // A distinct valid static source protects the structured offset and flag reset
                // after many transient dispatches. Both catalog and transient limits stay eight.
                sources.Add(Source(scene,Burst,8));
                polar=new PolarDirectLight(scene,new LevelLightSources(sources,Width,Height));polar.BuildAll();
                var world=scene.WorldRect;
                var untouched=Target("Пустые области света");Clear(untouched,new Color(.125f,.25f,.5f,1));
                string untouchedBefore=Read(untouched,out _);
                int emptyBuilds=polar.DetailMapBuilds,emptyDraws=polar.DetailDraws;long emptyHits=polar.DetailMapHits,emptyMisses=polar.DetailMapMisses;
                polar.DrawDetail(0,untouched,new Rect(100,100,world.width,world.height));
                polar.DrawDetail(0,untouched,world,clip:new Rect(100,100,1,1));
                Require(!polar.DetailMapReady(0) && polar.DetailMapBuilds==emptyBuilds && polar.DetailDraws==emptyDraws &&
                    polar.DetailMapHits==emptyHits && polar.DetailMapMisses==emptyMisses,"Пустая область затронула карту/кеш или отправила вклад.");
                Require(Read(untouched,out _)==untouchedBefore,"Пустая область изменила целевой буфер.");
                var fullClipReference=Target("Полный вклад для проверки clip");Clear(fullClipReference,Color.clear);
                polar.DrawDetail(0,fullClipReference,world);
                var expectedClip=Target("Ожидаемый clip");Clear(expectedClip,Color.clear);
                Graphics.CopyTexture(fullClipReference,0,0,20,10,50,50,expectedClip,0,0,20,10);
                var actualClip=Target("Частичный вклад");Clear(actualClip,Color.clear);
                // Interior quarter-pixel endpoints avoid a test-only float round trip at
                // exact integer boundaries; the production floor/ceil rule is unchanged.
                var clip=new Rect(world.x+20.25f/Width*world.width,world.y+10.25f/Height*world.height,49.5f/Width*world.width,49.5f/Height*world.height);
                Require(Mathf.FloorToInt((clip.xMin-world.x)*Width/world.width)==20 && Mathf.CeilToInt((clip.xMax-world.x)*Width/world.width)==70 &&
                    Mathf.FloorToInt((clip.yMin-world.y)*Height/world.height)==10 && Mathf.CeilToInt((clip.yMax-world.y)*Height/world.height)==60,"Фикстура clip не представляет ожидаемые пиксели.");
                polar.DrawDetail(0,actualClip,world,clip:clip);
                pending.Add(new Pending {name="partial-clip",count=sources[0].Samples.Length,structured=expectedClip,uniform=actualClip});
                var staticBefore=Target("Статический источник8 до uniform");
                Clear(staticBefore,Color.clear);polar.DrawDetail(Burst,staticBefore,world);
                var mask=Target("Неизменяемая полупрозрачная маска");Clear(mask,new Color(0,0,0,.35f));
                for(int i=0;i<Burst;i++)
                {
                    var reference=Target("Structured "+i);Clear(reference,Color.clear);
                    polar.DrawDetail(i,reference,world);
                    var actual=Target("Uniform "+i);polar.BuildDetailTransient(sources[i],actual,world);
                    report.queuedTransientCalls++;
                    pending.Add(new Pending {name="field-"+i,count=sources[i].Samples.Length,structured=reference,uniform=actual});
                    if(i<3)
                    {
                        var rect=sources[i].Texels;
                        Require(polar.TryGetField(sources[i].Id,out var coarse,out var cached) && cached==rect,
                            "Нет независимого structured coarse-поля: "+sources[i].Id);
                        var coarseReference=Target("Structured coarse "+i,rect.width,rect.height,GraphicsFormat.R16G16B16A16_SFloat);
                        Graphics.CopyTexture(coarse,coarseReference);
                        var coarseUniform=Target("Uniform coarse "+i,rect.width,rect.height,GraphicsFormat.R16G16B16A16_SFloat);
                        polar.BuildTransient(sources[i],coarseUniform);report.queuedTransientCalls++;
                        pending.Add(new Pending {name="coarse-field-"+i,count=sources[i].Samples.Length,structured=coarseReference,uniform=coarseUniform});
                    }
                    if(i%3!=0)continue;
                    var front=Target("Uniform вспышка перед "+i);var back=Target("Uniform вспышка фон "+i);
                    Clear(front,Color.clear);Clear(back,Color.clear);
                    polar.DrawDetailTransient(sources[i],front,back,world,mask);report.queuedTransientCalls++;
                    var backReference=Target("Structured маска "+i);Clear(backReference,Color.clear);
                    polar.DrawDetail(i,backReference,world,3,mask);
                    pending.Add(new Pending {name="flash-front-"+i,count=sources[i].Samples.Length,structured=reference,uniform=front});
                    pending.Add(new Pending {name="flash-back-"+i,count=sources[i].Samples.Length,structured=backReference,uniform=back});
                }
                var staticAfter=Target("Статический источник8 после uniform");Clear(staticAfter,Color.clear);
                polar.DrawDetail(Burst,staticAfter,world);
                pending.Add(new Pending {name="structured8-after-transient",count=8,structured=staticBefore,uniform=staticAfter});
                // First fence/readback only here, after >16 different transient parameter sets.
                Require(report.queuedTransientCalls>16,"Не проверено повторное использование параметров в длинной очереди.");
                foreach(var item in pending)
                {
                    string a=Read(item.structured,out bool positiveA),b=Read(item.uniform,out bool positiveB);
                    var result=new Case {name=item.name,samples=item.count,structured=a,uniform=b,exact=a==b,positive=positiveA && positiveB};
                    report.cases.Add(result);
                    Require(result.positive,"Пустой/нечисловой результат: "+item.name);
                    Require(result.exact,"Uniform не совпадает с structured GPU-эталоном: "+item.name);
                }
                report.success=true;report.detail="PASS — uniform/structured exact,1→8→2 точек,35 transient-вызовов без промежуточного readback, detail/coarse, вспышки/маска/поглощение и статический источник8точек.";
                Debug.Log("PolarTransientUniformChecks: "+report.detail);return report;

                RenderTexture Target(string name,int width=Width,int height=Height,GraphicsFormat format=GraphicsFormat.R32G32B32A32_SFloat)
                {
                    var texture=new RenderTexture(width,height,0,format)
                    {name=name,enableRandomWrite=true,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                    try
                    {
                        LightTextureBudget.Track(texture,(long)width*height*(format==GraphicsFormat.R16G16B16A16_SFloat?8:16));
                        if(!texture.Create())throw new InvalidOperationException("Не создана GPU-цель: "+name);
                        targets.Add(texture);return texture;
                    }
                    catch{LightTextureBudget.Release(texture);throw;}
                }
            }
            catch(Exception error){report.detail=error.ToString();throw;}
            finally
            {
                if(targets.Contains(RenderTexture.active) || ReferenceEquals(scene?.Texture,RenderTexture.active))RenderTexture.active=null;
                foreach(var target in targets)LightTextureBudget.Release(target);polar?.Dispose();scene?.Dispose();
                report.gpuAfter=LightTextureBudget.Bytes;bool leaked=report.gpuAfter!=report.gpuBefore;
                if(leaked){report.success=false;report.detail+=$" GPU-текстуры не освобождены: {report.gpuBefore}→{report.gpuAfter}.";}
                File.WriteAllText(Path.Combine(Output,"report.json"),JsonUtility.ToJson(report,true));
                if(leaked)throw new InvalidOperationException(report.detail);
            }
        }
        private static LevelLightSource Source(LevelLightScene scene,int index,int count)
        {
            float x=3.0f+(index%4)*.25f,y=2.7f+(index%5)*.35f;var points=new Vector4[count];
            for(int i=0;i<count;i++)
            {float angle=i*Mathf.PI*2/count;points[i]=new Vector4(x+Mathf.Cos(angle)*.16f,y+Mathf.Sin(angle)*.12f,1f/count,0);}
            float reach=3.4f+(index%3)*.3f;var bounds=new Rect(x-.18f,y-.14f,.36f,.28f);
            var texels=scene.Texels(Rect.MinMaxRect(bounds.xMin-reach,bounds.yMin-reach,bounds.xMax+reach,bounds.yMax+reach));
            return new LevelLightSource("uniform-"+index,LevelLightSourceKind.Screen,points,
                new Color(.1f+(index%3)*.13f,.16f+(index%5)*.07f,.24f+(index%7)*.03f),.3f+(index%2)*.2f,reach,bounds,texels,true);
        }
        private static void Clear(RenderTexture texture,Color color)
        {var old=RenderTexture.active;try{RenderTexture.active=texture;GL.Clear(false,true,color);}finally{RenderTexture.active=old;}}
        private static string Read(Texture texture,out bool positive)
        {
            var request=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);request.WaitForCompletion();
            Require(!request.hasError,"Ошибка чтения GPU-эталона.");var data=request.GetData<float>();positive=false;
            for(int i=0;i<data.Length;i++)
            {Require(float.IsFinite(data[i]),"Нечисловой GPU-результат.");if(i%4!=3 && data[i]>0)positive=true;}
            var native=request.GetData<byte>();var bytes=new byte[native.Length];native.CopyTo(bytes);
            using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
        }
        private static void Require(bool value,string reason)
        {if(!value)throw new InvalidOperationException("Uniform transient: "+reason);}
    }
}
