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

namespace Remains.Editor
{
    public static class PreparedRegionBatchChecks
    {
        private const int Budget=2,Width=801,Height=601;
        private const long FineBudget=256*1024;
        [Serializable] public sealed class Case
        {
            public string name,local,full;
            public bool exact,interruptedFinePending,usedTileFallback;
            public int steps,maxCoarseUpdates,maxCommands;
            public long maxFineTexels;
        }
        [Serializable] public sealed class Report
        {
            public bool success,editorOnly=true;
            public string detail,utc;
            public long gpuBefore,gpuAfter;
            public List<Case> cases=new();
        }
        private static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/prepared-region-batch-20261125"));
        public static void RunBatch()
        {try{Run();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}}
        public static Report Run()
        {
            Directory.CreateDirectory(Output);var report=new Report {utc=DateTime.UtcNow.ToString("O"),gpuBefore=LightTextureBudget.Bytes};
            LevelLight light=null;
            try
            {
                var scene=new LevelLightScene(new float[Width,Height],Vector2.zero,10,Array.Empty<LevelLightScene.ObjectSprite>());
                var doors=new[]{Door("a",20,15,.3f,10),Door("b",30,15,.3f,10),Door("distant",65,15,.3f,10),Door("wide",20,20,40,20)};
                scene.SetDoors(doors,null);
                var sources=new[]{Source("red",15,20,Color.red,true),Source("blue",25,20,Color.blue,true),
                    Source("new-green",35,20,Color.green,false),Source("yellow",65,20,Color.yellow,true)};
                light=new LevelLight(scene,new LevelLightSources(sources,Width,Height),.2f);light.BuildAll();

                var overlap=Add("overlap-new-hue-remove-source");
                Change(0,true);Change(1,true);
                light.SetDark(new[]{"red"}); // removes red and enables previously absent green chromaticity
                Drain(overlap);Verify(overlap);

                var distant=Add("distant-regions-no-global-union");
                Change(0,false);Change(2,true);
                Step(distant);
                Require(distant.maxCoarseUpdates==2,"Distant fixture не обработала две независимые coarse области в одном Step.");
                Drain(distant);Verify(distant);

                var interrupted=Add("interrupted-prepared-fine-new-geometry");
                Change(0,true);light.Fill.Step(1,commitPreparedRegions:false);
                interrupted.interruptedFinePending=light.Fill.HasWork;
                Require(interrupted.interruptedFinePending && light.Fill.LastStepReconstructionCommands==0,
                    "Не воспроизведена очередь fine после coarse-only stage.");
                long revision=light.Fill.Revision;
                Change(0,false);Change(1,false);
                Require(light.Fill.HasWork && light.HasPendingPresentation,"Новая геометрия потеряла общий барьер при старой fine очереди.");
                Drain(interrupted);Require(light.Fill.Revision==revision+1,"Прерванная очередь опубликовала промежуточную ревизию.");Verify(interrupted);

                // Wide changed region plus reconstruction support exceeds 256K. It must tile,
                // remain pending across stages, and finish without a whole-level reconstruction.
                var fallback=Add("oversized-region-tile-fallback-and-cap-remainder");
                Change(3,true);Step(fallback);
                fallback.usedTileFallback=light.Fill.HasWork && light.Fill.LastStepCoarseUpdates>0;
                Require(fallback.usedTileFallback,"Большая область не воспроизвела deferred tile fallback.");
                Require(light.HasPendingPresentation,"Неполная fine очередь перестала блокировать публикацию.");
                Drain(fallback);Verify(fallback);
                report.success=true;report.detail="PASS — overlap/new hue/remove source, distant regions, interrupted prepared fine, oversized fallback; exact local fill==full, <=2 solves и <=256K fine texels за Step.";
                Debug.Log("PreparedRegionBatchChecks: "+report.detail);return report;

                Case Add(string name){var value=new Case {name=name};report.cases.Add(value);return value;}
                void Change(int index,bool blocks)
                {var door=doors[index];doors[index]=new LevelLightScene.Door(door.Id,door.Bounds,door.Opacity,blocks);light.SetDoors(doors);}
                void Step(Case value)
                {
                    long revision=light.Fill.Revision;light.Fill.Step(Budget);
                    value.steps++;value.maxCoarseUpdates=Math.Max(value.maxCoarseUpdates,light.Fill.LastStepCoarseUpdates);
                    value.maxCommands=Math.Max(value.maxCommands,light.Fill.LastStepReconstructionCommands);
                    value.maxFineTexels=Math.Max(value.maxFineTexels,light.Fill.LastStepFineTexels);
                    Require(light.Fill.LastStepCoarseUpdates<=Budget,"Больше двух CPU solver обновлений за Step.");
                    Require(light.Fill.LastStepFineTexels<=FineBudget,"Aggregate fine GPU budget превышает 256K.");
                    Require(light.Fill.LastStepReconstructionCommands<=Budget,"Больше двух reconstruction dispatch за Step.");
                    if(light.Fill.HasWork)Require(light.Fill.Revision==revision && light.HasPendingPresentation,"Частичный fill опубликовался до завершения очереди.");
                }
                void Drain(Case value)
                {int steps=0;while(light.Fill.HasWork){Require(++steps<10000,"Fill очередь не завершается.");Step(value);}Require(!light.HasPendingPresentation,"Fill завершён, presentation barrier остался.");}
                void Verify(Case value)
                {
                    value.local=Hash(light.Fill.Texture);
                    // Oracle excluded from all per-step counters; it is intentionally a full initial solve.
                    light.BuildAll();value.full=Hash(light.Fill.Texture);value.exact=value.local==value.full;
                    Require(value.exact,"Local fill != full: "+value.name);
                }
            }
            catch(Exception error){report.detail=error.ToString();throw;}
            finally
            {
                light?.Dispose();report.gpuAfter=LightTextureBudget.Bytes;bool leaked=report.gpuAfter!=report.gpuBefore;
                if(leaked){report.success=false;report.detail+=$" GPU-текстуры не освобождены: {report.gpuBefore}→{report.gpuAfter}.";}
                File.WriteAllText(Path.Combine(Output,"report.json"),JsonUtility.ToJson(report,true));
                if(leaked)throw new InvalidOperationException(report.detail);
            }
        }
        private static LevelLightScene.Door Door(string id,float x,float y,float width,float height)
            =>new LevelLightScene.Door("prepared-"+id,new Rect(x,y,width,height),1,false);
        private static LevelLightSource Source(string id,float x,float y,Color radiance,bool enabled)
        {
            var rect=new RectInt(Mathf.RoundToInt((x-12)*10),Mathf.RoundToInt((y-12)*10),241,241);
            return new LevelLightSource(id,LevelLightSourceKind.Lamp,new[]{new Vector4(x,y,1,0)},radiance,.2f,12,
                new Rect(x-.05f,y-.05f,.1f,.1f),rect,enabled);
        }
        private static string Hash(Texture texture)
        {
            var read=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);read.WaitForCompletion();
            Require(!read.hasError,"Ошибка GPU exact readback.");var bytes=read.GetData<byte>();using var hash=SHA256.Create();var chunk=new byte[65536];
            for(int offset=0;offset<bytes.Length;offset+=chunk.Length)
            {int count=Math.Min(chunk.Length,bytes.Length-offset);Unity.Collections.NativeArray<byte>.Copy(bytes,offset,chunk,0,count);hash.TransformBlock(chunk,0,count,null,0);}
            hash.TransformFinalBlock(Array.Empty<byte>(),0,0);return BitConverter.ToString(hash.Hash).Replace("-","");
        }
        private static void Require(bool value,string reason)
        {if(!value)throw new InvalidOperationException("Atomic coarse/fine регионы: "+reason);}
    }
}
