using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Editor
{
    // Runtime preparation may leave coarse work pending forever, but may never present it as a valid sum.
    public static class DetailedRuntimePreparationChecks
    {
        [Serializable] public sealed class Sample
        {
            public string name,fill,fullFill;
            public bool frontExact,backExact,fillExact,acceptedStoragePrecision,coarsePending;
            public int frontHalfUlps,backHalfUlps,coarseBuilds,detailMapBuilds;
        }
        [Serializable] public sealed class Report
        {
            public bool success,sumRejectedBeforeCoarse,defaultBeforeBuildSumPreserved,explicitStepPublishesCoarse,fullBuildRetainsPolicy,fastLampFill;
            public string detail,limitation="GPU Editor exact oracle; no FPS/Player timing. Fast OFF preserves the accepted <=1 FP16 storage ULP path. Constructor coarse sum/scratch allocations remain; execution, not memory, is deferred.";
            public long gpuBefore,gpuAfter;public List<Sample> samples=new();
        }
        private static readonly Rect Area=new(2,2,5,4);
        private static readonly string[] NoIds=Array.Empty<string>();
        private static readonly SpriteEmission[] NoFlashes=Array.Empty<SpriteEmission>();
        private static readonly ProjectedLightShadow[] NoMasks=Array.Empty<ProjectedLightShadow>();
        private static readonly WorldLightEmission[] WorldLights={new("runtime-check-fire",new[]{new Vector4(6,3,1,0)},
            new Rect(5.98f,2.98f,.04f,.04f),new Color(.3f,.1f,.05f),.2f,3,.5f)};
        private static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/detailed-runtime-preparation-20261127"));
        public static void RunBatch()
        {try{Run();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}}
        public static Report Run()
        {
            Directory.CreateDirectory(Output);var report=new Report {gpuBefore=LightTextureBudget.Bytes};
            bool closed=true;var dark=new HashSet<string>();LevelLight runtime=null;LevelLightView view=null;LightShaderContext context=null;
            try
            {
                using(var ordinary=Create())
                {
                    report.defaultBeforeBuildSumPreserved=ordinary.Direct.Sum!=null && !ordinary.PresentationOnly;
                    Require(report.defaultBeforeBuildSumPreserved,"Обычный конструктор потерял прежний контракт Sum до BuildAll.");
                    ordinary.BuildAll();Require(!ordinary.HasPendingPublication && ((PolarDirectLight)ordinary.Direct).CoarseSumAvailable,"Обычный BuildAll не опубликовал сумму.");
                }
                runtime=Create();runtime.BuildPresentation();var polar=(PolarDirectLight)runtime.Direct;
                context=new LightShaderContext();view=new LevelLightView(runtime,context);
                Require(runtime.PresentationOnly && !runtime.HasPendingPresentation && runtime.HasPendingPublication,"Неверная независимость подробной и грубой готовности.");
                Require(!polar.CoarseSumAvailable && polar.Builds==0 && polar.CachedFields==0 && !polar.HasWarmWork && polar.WarmQueued==0,"Подробная подготовка построила/прогрела грубые поля.");
                report.sumRejectedBeforeCoarse=SumRejected();Require(report.sumRejectedBeforeCoarse,"Неинициализированная грубая сумма выдана потребителю.");
                Compare("initial",false,0);

                closed=false;runtime.SetDoors(Doors());DrainPresentation();Compare("door-open",false,0);
                Require(SumRejected() && !polar.CoarseSumAvailable,"Дверное заполнение тайно опубликовало грубую сумму.");

                int fast=runtime.FastLampUpdates;long detail=polar.DetailRevision;
                dark.Add("runtime-lamp-0");runtime.SetDark(dark);
                report.fastLampFill=runtime.FastLampUpdates==fast+1 && !runtime.HasPendingPresentation;
                Require(report.fastLampFill && polar.DetailRevision>detail && polar.FastRemovals==0,"Одиночная лампа не завершила bounded fill независимо от грубой суммы.");
                Compare("single-fast-off",true,0);

                closed=true;runtime.SetDoors(Doors());dark.Clear();runtime.SetDark(dark);
                DrainPresentation();Compare("door-reverse-and-lamp-on",false,0);
                dark.UnionWith(new[]{"runtime-lamp-0","runtime-lamp-1"});runtime.SetDark(dark);
                closed=false;runtime.SetDoors(Doors());DrainPresentation();Compare("two-lamps-and-door",false,0);
                Require(SumRejected() && polar.Builds==0 && !polar.HasWarmWork,"Смешанные runtime события выполнили грубые GPU построения.");

                // An explicit full API is still supported. Its execution is separate from the runtime policy.
                runtime.Step(1,1);
                Require(polar.Builds>0 && !polar.CoarseSumAvailable && SumRejected(),"Неполный explicit Step выдал частичную грубую сумму.");
                int stages=0;while(runtime.HasWork){runtime.Step(1,1);Require(++stages<10000,"Explicit coarse Step не завершился.");}
                report.explicitStepPublishesCoarse=polar.CoarseSumAvailable && !runtime.HasPendingPublication;
                Require(report.explicitStepPublishesCoarse,"Завершённый explicit Step не сделал Sum доступной.");
                CompareCoarse("explicit-step");
                int beforeFull=polar.Builds;runtime.BuildAll();
                report.fullBuildRetainsPolicy=runtime.PresentationOnly && polar.CoarseSumAvailable && polar.Builds>beforeFull;
                Require(report.fullBuildRetainsPolicy,"BuildAll не построил грубый oracle или изменил runtime policy.");
                int publishedBuilds=polar.Builds;closed=true;runtime.SetDoors(Doors());DrainPresentation();
                Compare("runtime-after-explicit-full",false,publishedBuilds);
                Require(runtime.HasPendingPublication && polar.CoarseSumAvailable && runtime.Direct.Sum!=null,"Новая дверь потеряла stale-but-published coarse контракт.");
                while(runtime.HasWork){runtime.Step(2,2);Require(++stages<10000,"Повторная explicit coarse очередь не завершается.");}
                CompareCoarse("explicit-drain-after-runtime");
                report.success=true;report.detail="PASS — presentation preparation/event execution builds0 coarse fields; exact door/mixed camera+fill, accepted fast OFF precision; Sum guard and explicit full API preserved; GPU cleanup.";
                Debug.Log("DetailedRuntimePreparationChecks: "+report.detail);return report;

                LevelLight Create()
                {
                    var scene=new LevelLightScene(new float[501,401],Vector2.zero,10,Array.Empty<LevelLightScene.ObjectSprite>());
                    scene.SetDoors(Doors(),null);var sources=new List<LevelLightSource>();
                    for(int i=0;i<4;i++)
                    {
                        string id="runtime-lamp-"+i;float x=i==3?8.5f:2.5f+i*.25f,y=2.5f+i*.4f;
                        var bounds=new Rect(x-.05f,y-.05f,.1f,.1f);
                        sources.Add(new LevelLightSource(id,LevelLightSourceKind.Lamp,new[]{new Vector4(x,y,1,0)},
                            new Color(.125f,.0625f+i*.015625f,.03125f),.2f,6,bounds,scene.Texels(new Rect(x-6,y-6,12,12)),!dark.Contains(id)));
                    }
                    return new LevelLight(scene,new LevelLightSources(sources,501,401),.2f);
                }
                LevelLightScene.Door[] Doors()=>new[]{new LevelLightScene.Door("runtime-check-door",new Rect(5,1,.2f,6),1,closed)};
                bool SumRejected()
                {try{_ =runtime.Direct.Sum;return false;}catch(InvalidOperationException){return true;}}
                void Present(LevelLightView target,LightShaderContext shader)
                {shader.Activate();target.Present(Area,NoFlashes,NoMasks,NoIds,WorldLights);}
                void DrainPresentation()
                {
                    int count=0;while(runtime.HasPendingPresentation){runtime.StepPresentation(2);Require(++count<10000,"Подробное заполнение не завершается.");}
                    Require(!runtime.StepPresentation(2),"Idle presentation Step считает грубую очередь обязательной.");
                }
                void Compare(string name,bool allowOffStorageUlp,int expectedCoarseBuilds)
                {
                    Require(polar.Builds==expectedCoarseBuilds && !polar.HasWarmWork,"Runtime шаг построил грубые поля: "+name);
                    Present(view,context);var front=Read(Shader.GetGlobalTexture("_RemainsRadiance"));var back=Read(Shader.GetGlobalTexture("_RemainsBackgroundRadiance"));
                    string fill=Hash(runtime.Fill.Texture);
                    using var full=Create();full.BuildAll();var shader=new LightShaderContext();
                    try
                    {
                        using var fullView=new LevelLightView(full,shader);Present(fullView,shader);
                        var otherFront=Read(Shader.GetGlobalTexture("_RemainsRadiance"));var otherBack=Read(Shader.GetGlobalTexture("_RemainsBackgroundRadiance"));
                        var sample=new Sample {name=name,fill=fill,fullFill=Hash(full.Fill.Texture),frontExact=front.SequenceEqual(otherFront),backExact=back.SequenceEqual(otherBack),
                            frontHalfUlps=HalfUlps(front,otherFront),backHalfUlps=HalfUlps(back,otherBack),coarseBuilds=polar.Builds,detailMapBuilds=polar.DetailMapBuilds,coarsePending=runtime.HasPendingPublication};
                        sample.fillExact=sample.fill==sample.fullFill;
                        sample.acceptedStoragePrecision=sample.frontHalfUlps<=(allowOffStorageUlp?1:0) && sample.backHalfUlps<=(allowOffStorageUlp?1:0);
                        report.samples.Add(sample);
                        Require(sample.fillExact && sample.acceptedStoragePrecision && (allowOffStorageUlp || sample.frontExact && sample.backExact),"Runtime/full oracle различаются: "+JsonUtility.ToJson(sample));
                    }
                    finally {shader.Release();}
                }
                void CompareCoarse(string name)
                {
                    using var full=Create();full.BuildAll();
                    Require(Hash(runtime.Direct.Sum)==Hash(full.Direct.Sum),"Explicit coarse sum не равна полной сборке: "+name);
                }
            }
            catch(Exception error){report.detail=error.ToString();throw;}
            finally
            {
                view?.Dispose();context?.Release();runtime?.Dispose();report.gpuAfter=LightTextureBudget.Bytes;
                bool leaked=report.gpuAfter!=report.gpuBefore;if(leaked){report.success=false;report.detail+=$" GPU ownership {report.gpuBefore}→{report.gpuAfter}.";}
                File.WriteAllText(Path.Combine(Output,"report.json"),JsonUtility.ToJson(report,true));
                if(leaked)throw new InvalidOperationException(report.detail);
            }
        }
        private static float[] Read(Texture texture)
        {var read=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);read.WaitForCompletion();Require(!read.hasError,"Ошибка GPU readback.");return read.GetData<float>().ToArray();}
        private static string Hash(Texture texture)
        {var values=Read(texture);var bytes=new byte[values.Length*4];Buffer.BlockCopy(values,0,bytes,0,bytes.Length);using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes));}
        private static int HalfUlps(float[] a,float[] b)
        {
            Require(a.Length==b.Length,"Разные размеры GPU изображения.");int maximum=0;
            for(int i=0;i<a.Length;i++)
            {Require(float.IsFinite(a[i]) && float.IsFinite(b[i]),"Non-finite GPU значение.");maximum=Math.Max(maximum,Math.Abs(Ordered(Mathf.FloatToHalf(a[i]))-Ordered(Mathf.FloatToHalf(b[i]))));}
            return maximum;
        }
        private static int Ordered(ushort value)=>value>=0x8000?0x8000-value:value;
        private static void Require(bool value,string reason){if(!value)throw new InvalidOperationException("Подготовка runtime света: "+reason);}
    }
}
