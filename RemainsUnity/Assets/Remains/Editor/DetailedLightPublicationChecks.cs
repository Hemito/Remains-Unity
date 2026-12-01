using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // Two independent readiness contracts: runtime detailed camera and derived coarse oracle.
    public static class DetailedLightPublicationChecks
    {
        [Serializable] public sealed class Sample
        {
            public string name,earlyFront,earlyBack,drainedFront,drainedBack,fullFront,fullBack;
            public bool coarsePendingAtPresentation,presentationReady,changedFromPrevious,drainExact,fullExact;
            public int compositionsBeforeDrain,compositionsAfterDrain,worldLightBuilds;
            public int offDetailBuilds,offSourceUpdates;
            public bool offStoragePrecisionValid;
            public long detailRevision,coarseRevisionBeforeDrain,coarseRevisionAfterDrain;
            public Difference offFrontDifference,offBackDifference;
        }
        [Serializable] public sealed class Difference
        {
            public int pixels,changedPixels,changedChannels,nonFiniteChannels,maxFloatUlps,maxHalfUlps;
            public float maxAbsolute,maxRelative;
            public string classification;
        }
        [Serializable] public sealed class Report
        {
            public bool success,editorOnly=true,flashRemovedDuringPending,fastLampOff;
            public bool preparedFlushRejectsGeometry,preparedFlushRejectsAreaWithoutMutation,preparedFlushCompletesFine,runtimePresentationFastPath;
            public string detail,utc;
            public long gpuBefore,gpuAfter;
            public List<Sample> samples=new();
        }
        private static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/detailed-publication-20261123"));
        public static void RunBatch()
        {try{Run();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}}
        public static Report Run()
        {
            Directory.CreateDirectory(Output);
            var report=new Report {utc=DateTime.UtcNow.ToString("O"),gpuBefore=LightTextureBudget.Bytes};
            LevelLight light=null;LevelLightView view=null;LightShaderContext context=null;Sprite sprite=null;Texture2D texture=null;
            try
            {
                // Leave enough empty margin that the bounded fill patch is genuinely local;
                // a tiny whole-scene patch would deliberately reject the production fast-OFF path.
                var scene=new LevelLightScene(new float[301,241],Vector2.zero,10,Array.Empty<LevelLightScene.ObjectSprite>());
                var doors=new[]{new LevelLightScene.Door("detail-check-door",new Rect(5,1,.2f,6),1,true)};
                scene.SetDoors(doors,null);
                var lamps=new List<LevelLightSource>();
                for(int i=0;i<24;i++)
                {
                    float x=2.5f+(i%4)*.2f,y=2.5f+(i/4)*.35f;
                    lamps.Add(new LevelLightSource("detail-check-lamp-"+i,LevelLightSourceKind.Lamp,
                        new[]{new Vector4(x,y,1,0)},new Color(.12f,.08f,.04f),.2f,6,
                        new Rect(x-.05f,y-.05f,.1f,.1f),new RectInt(0,0,101,81),true));
                }
                light=new LevelLight(scene,new LevelLightSources(lamps,301,241),.2f);light.BuildAll();
                var polar=(PolarDirectLight)light.Direct;
                context=new LightShaderContext();context.Activate();view=new LevelLightView(light,context);
                var area=new Rect(2,2,5,4);
                var noFlashes=Array.Empty<SpriteEmission>();var noMasks=Array.Empty<ProjectedLightShadow>();var noIds=Array.Empty<string>();
                var worldLights=new[]{new WorldLightEmission("detail-check-fire",new[]{new Vector4(6,3,1,0)},
                    new Rect(5.98f,2.98f,.04f,.04f),new Color(1,.2f,.05f),.2f,3,.5f)};
                Present();string previous=HashGlobal("_RemainsRadiance");string previousBack=HashGlobal("_RemainsBackgroundRadiance");
                texture=new Texture2D(4,4,TextureFormat.RGBA32,false,true);
                texture.SetPixels(Enumerable.Repeat(new Color(1,.7f,.2f),16).ToArray());texture.Apply();
                sprite=Sprite.Create(texture,new Rect(0,0,4,4),new Vector2(.5f,.5f),20);
                var flash=new SpriteEmission(sprite,Matrix4x4.TRS(new Vector3(4,3,0),Quaternion.identity,Vector3.one),100);
                view.Present(area,new[]{flash},noMasks,new[]{"detail-check-flash"},worldLights);
                Require(HashGlobal("_RemainsRadiance")!=previous,"Контрольная вспышка не изменила кадр.");

                for(int pass=0;pass<2;pass++)
                {
                    long oldDetail=polar.DetailRevision;
                    doors[0]=new LevelLightScene.Door(doors[0].Id,doors[0].Bounds,1,pass!=0);
                    light.SetDoors(doors);
                    Require(polar.DetailRevision!=oldDetail,"Геометрия не изменила DetailRevision.");
                    Require(light.HasPendingPresentation && light.HasPendingPublication,"До заполнения потерян барьер геометрии.");
                    if(pass==0)
                    {
                        Present();
                        report.flashRemovedDuringPending=HashGlobal("_RemainsRadiance")==previous && HashGlobal("_RemainsBackgroundRadiance")==previousBack;
                        Require(report.flashRemovedDuringPending,"Ожидающая дверь оставила однокадровую вспышку или изменила старый baseline.");
                    }
                    if(pass==0)
                    {
                        long fillRevision=light.Fill.Revision;int tiles=light.Fill.LastReconstructedTiles;
                        report.preparedFlushRejectsGeometry=!light.Fill.TryCompletePreparedReconstruction(256*1024);
                        Require(report.preparedFlushRejectsGeometry && light.Fill.Revision==fillRevision && light.Fill.LastReconstructedTiles==tiles,
                            "Prepared flush не отклонил необработанную геометрию без мутации.");
                        light.Fill.Step(1,commitPreparedRegions:false);
                        Require(light.Fill.HasWork,"Fixture не оставила fine tiles после одного coarse stage.");
                        fillRevision=light.Fill.Revision;tiles=light.Fill.LastReconstructedTiles;
                        report.preparedFlushRejectsAreaWithoutMutation=!light.Fill.TryCompletePreparedReconstruction(1) &&
                            light.Fill.Revision==fillRevision && light.Fill.LastReconstructedTiles==tiles && light.Fill.HasWork;
                        Require(report.preparedFlushRejectsAreaWithoutMutation,"Слишком маленький лимит flush изменил очередь/публикацию.");
                        report.preparedFlushCompletesFine=light.Fill.TryCompletePreparedReconstruction(256*1024);
                        Require(report.preparedFlushCompletesFine && !light.Fill.HasWork && light.Fill.Revision==fillRevision+1 &&
                            light.Fill.LastReconstructedTiles==tiles+1,"Prepared flush не завершил fine одной реконструкцией/ревизией.");
                    }
                    else
                    {
                        report.runtimePresentationFastPath=light.TryCompleteDoorChange(presentationOnly:true);
                        Require(report.runtimePresentationFastPath,"Реальный runtime presentation-only fast path не завершился.");
                    }
                    Require(light.Direct.HasPendingPublication,"Fixture не оставила coarse-работу для проверки ранней публикации.");
                    Require(!light.HasPendingPresentation,"Готовое заполнение всё ещё ждёт coarse sum.");
                    int worldBuilds=view.WorldLightBuilds;
                    Present();
                    var sample=new Sample {name=pass==0?"open-before-coarse":"reverse-before-coarse",
                        coarsePendingAtPresentation=light.HasPendingPublication,presentationReady=!light.HasPendingPresentation,
                        detailRevision=polar.DetailRevision,coarseRevisionBeforeDrain=polar.Revision,
                        earlyFront=HashGlobal("_RemainsRadiance"),earlyBack=HashGlobal("_RemainsBackgroundRadiance"),
                        compositionsBeforeDrain=view.Compositions,worldLightBuilds=view.WorldLightBuilds-worldBuilds};
                    report.samples.Add(sample);
                    sample.changedFromPrevious=sample.earlyFront!=previous || sample.earlyBack!=previousBack;
                    Require(sample.changedFromPrevious,"Дверь не изменила подробный кадр до coarse публикации.");
                    Require(sample.worldLightBuilds==1,"Изменение двери не перестроило затронутый динамический источник ровно один раз.");
                    Drain();Present();sample.coarseRevisionAfterDrain=polar.Revision;sample.compositionsAfterDrain=view.Compositions;
                    sample.drainedFront=HashGlobal("_RemainsRadiance");sample.drainedBack=HashGlobal("_RemainsBackgroundRadiance");
                    sample.drainExact=sample.earlyFront==sample.drainedFront && sample.earlyBack==sample.drainedBack;
                    Require(sample.drainExact,"Поздний coarse изменил подробный кадр.");
                    Require(sample.coarseRevisionAfterDrain>sample.coarseRevisionBeforeDrain,"Coarse fixture не опубликовала новую ревизию.");
                    Require(sample.compositionsAfterDrain==sample.compositionsBeforeDrain,"Поздняя coarse Revision вызвала лишнюю композицию камеры.");
                    light.BuildAll();Present();sample.fullFront=HashGlobal("_RemainsRadiance");sample.fullBack=HashGlobal("_RemainsBackgroundRadiance");
                    sample.fullExact=sample.earlyFront==sample.fullFront && sample.earlyBack==sample.fullBack;
                    Require(sample.fullExact,"Ранняя подробная публикация не равна полной сборке.");
                    previous=sample.fullFront;previousBack=sample.fullBack;
                }
                // OFF fast path changes Enabled and coarse sum without SourceChanged; detail must still refresh.
                int fast=light.FastLampUpdates;long beforeOff=polar.DetailRevision;
                light.SetDark(new[]{lamps[0].Id});
                report.fastLampOff=light.FastLampUpdates==fast+1;
                Require(report.fastLampOff,"Fixture не выполнила настоящий fast OFF лампы.");
                Require(polar.DetailRevision!=beforeOff,"Fast OFF не изменил DetailRevision.");
                Require(!light.HasPendingPresentation,"Завершённый fast OFF оставил барьер камеры.");
                int detailBuilds=view.DetailBuilds,sourceUpdates=view.DetailSourceUpdates;
                Present();var off=new Sample {name="lamp-fast-off",earlyFront=HashGlobal("_RemainsRadiance"),earlyBack=HashGlobal("_RemainsBackgroundRadiance"),
                    offDetailBuilds=view.DetailBuilds-detailBuilds,offSourceUpdates=view.DetailSourceUpdates-sourceUpdates,
                    coarsePendingAtPresentation=light.HasPendingPublication,presentationReady=!light.HasPendingPresentation,
                    detailRevision=polar.DetailRevision,coarseRevisionBeforeDrain=polar.Revision};
                report.samples.Add(off);off.changedFromPrevious=off.earlyFront!=previous || off.earlyBack!=previousBack;
                Require(off.changedFromPrevious,"Fast OFF не изменил подробный кадр.");
                var offFront=ReadGlobal("_RemainsRadiance");var offBack=ReadGlobal("_RemainsBackgroundRadiance");
                light.BuildAll();Present();off.fullFront=HashGlobal("_RemainsRadiance");off.fullBack=HashGlobal("_RemainsBackgroundRadiance");
                off.offFrontDifference=Compare(offFront,ReadGlobal("_RemainsRadiance"));
                off.offBackDifference=Compare(offBack,ReadGlobal("_RemainsBackgroundRadiance"));
                off.coarseRevisionAfterDrain=polar.Revision;
                Debug.Log("Fast OFF exact диагностика: front="+JsonUtility.ToJson(off.offFrontDifference)+", back="+JsonUtility.ToJson(off.offBackDifference));
                off.fullExact=off.earlyFront==off.fullFront && off.earlyBack==off.fullBack;
                // Existing incremental FP32 subtraction and a fresh sum use different arithmetic order.
                // Preserve that accepted optimization; its FP16 camera storage may differ by one adjacent code.
                // Door/reverse comparisons above remain bit-exact; fullExact truth is retained independently.
                off.offStoragePrecisionValid=off.offFrontDifference.nonFiniteChannels==0 && off.offBackDifference.nonFiniteChannels==0 &&
                    off.offFrontDifference.maxHalfUlps<=1 && off.offBackDifference.maxHalfUlps<=1;
                Require(off.offDetailBuilds==0 && off.offSourceUpdates==1,"Fast OFF потерял incremental update без полной пересборки камеры.");
                Require(off.offStoragePrecisionValid,"Fast OFF превысил один ULP FP16 хранения или содержит non-finite значения.");
                report.success=true;report.detail="PASS — двери/reverse/world-light exact до coarse sum, late revision cache и flash baseline; существующий fast OFF без rebuild, расхождение не более одного ULP FP16 хранения (fullExact записан отдельно).";
                Debug.Log("DetailedLightPublicationChecks: "+report.detail);return report;
                void Present()=>view.Present(area,noFlashes,noMasks,noIds,worldLights);
                void Drain(){int steps=0;while(light.HasWork){light.Step(2,2);Require(++steps<10000,"Coarse очередь не завершается.");}}
            }
            catch(Exception error){report.detail=error.ToString();throw;}
            finally
            {
                view?.Dispose();light?.Dispose();context?.Release();
                if(sprite!=null)Object.DestroyImmediate(sprite);if(texture!=null)Object.DestroyImmediate(texture);
                report.gpuAfter=LightTextureBudget.Bytes;bool leaked=report.gpuAfter!=report.gpuBefore;
                if(leaked){report.success=false;report.detail+=$" GPU-текстуры не освобождены: {report.gpuBefore}→{report.gpuAfter}.";}
                File.WriteAllText(Path.Combine(Output,"report.json"),JsonUtility.ToJson(report,true));
                if(leaked)throw new InvalidOperationException(report.detail);
            }
        }
        private static string HashGlobal(string name)
        {
            var texture=Shader.GetGlobalTexture(name);Require(texture!=null,"Нет опубликованной текстуры "+name);
            var read=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);read.WaitForCompletion();
            Require(!read.hasError,"Ошибка чтения "+name);var bytes=read.GetData<byte>();using var hash=SHA256.Create();var chunk=new byte[65536];
            for(int offset=0;offset<bytes.Length;offset+=chunk.Length)
            {int count=Math.Min(chunk.Length,bytes.Length-offset);Unity.Collections.NativeArray<byte>.Copy(bytes,offset,chunk,0,count);hash.TransformBlock(chunk,0,count,null,0);}
            hash.TransformFinalBlock(Array.Empty<byte>(),0,0);return BitConverter.ToString(hash.Hash).Replace("-","");
        }
        private static Color[] ReadGlobal(string name)
        {
            var texture=Shader.GetGlobalTexture(name);Require(texture!=null,"Нет текстуры диагностики "+name);
            var read=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);read.WaitForCompletion();
            Require(!read.hasError,"Ошибка чтения диагностики "+name);return read.GetData<Color>().ToArray();
        }
        private static Difference Compare(Color[] before,Color[] after)
        {
            Require(before.Length==after.Length,"Размер диагностических кадров различается.");
            var result=new Difference {pixels=before.Length};
            for(int i=0;i<before.Length;i++)
            {
                bool changed=false;
                for(int channel=0;channel<4;channel++)
                {
                    float a=before[i][channel],b=after[i][channel];
                    if(!float.IsFinite(a) || !float.IsFinite(b))
                    {result.nonFiniteChannels++;if(a!=b){changed=true;result.changedChannels++;}continue;}
                    if(a==b)continue;
                    changed=true;result.changedChannels++;
                    float absolute=Mathf.Abs(a-b);result.maxAbsolute=Mathf.Max(result.maxAbsolute,absolute);
                    result.maxRelative=Mathf.Max(result.maxRelative,absolute/Mathf.Max(1e-30f,Mathf.Max(Mathf.Abs(a),Mathf.Abs(b))));
                    long floatUlps=Math.Abs((long)OrderedFloat(a)-OrderedFloat(b));
                    result.maxFloatUlps=(int)Math.Min(int.MaxValue,Math.Max(result.maxFloatUlps,floatUlps));
                    int halfUlps=Math.Abs(OrderedHalf(Mathf.FloatToHalf(a))-OrderedHalf(Mathf.FloatToHalf(b)));
                    result.maxHalfUlps=Math.Max(result.maxHalfUlps,halfUlps);
                }
                if(changed)result.changedPixels++;
            }
            result.classification=result.nonFiniteChannels>0?"non-finite":result.changedChannels==0?"exact":
                result.maxHalfUlps<=1?"finite differences within one half ULP":"finite differences exceed one half ULP";
            return result;
        }
        private static int OrderedFloat(float value)
        {int bits=BitConverter.SingleToInt32Bits(value);return bits<0?int.MinValue-bits:bits;}
        private static int OrderedHalf(ushort bits)=>bits>=0x8000?0x8000-bits:bits;
        private static void Require(bool value,string reason)
        {if(!value)throw new InvalidOperationException("Подробная публикация света: "+reason);}
    }
}
