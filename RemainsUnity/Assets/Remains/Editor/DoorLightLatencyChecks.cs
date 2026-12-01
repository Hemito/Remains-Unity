using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // Explicit Editor experiment. A step is one call with the game's queue budgets, not an observed frame.
    public static class DoorLightLatencyChecks
    {
        private const int DirectBudget=2,FillBudget=2,MaximumSteps=10000;
        private static bool UseFastDoor=>Environment.GetCommandLineArgs().Contains("-door-fast");
        private static bool PrewarmCandidates=>Environment.GetCommandLineArgs().Contains("-door-prewarm");
        private static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/door-latency-20261122"));

        [Serializable] public sealed class StepSample
        {
            public int step,directBuilds;
            public long gridCells;
            public double cpuWallMs;
            public bool directWorkBefore,directPendingAfter,fillPendingAfter,pendingAfter;
        }
        [Serializable] public sealed class DoorCase
        {
            public string door,definition,action,pass;
            public Rect bounds;
            public bool blocks,localEventOnly=true;
            public int overlappingEnabledSources,affectedSources,stepsUntilPublication,remainingCacheSteps,firstFillStep;
            public int directBuilds,directAdds,directRecompositions,directEvictions,reconstructedTiles;
            public long gridCells;
            public double gpuDrainBeforeMs,eventCpuWallMs,stepsCpuWallMs,maxStepCpuWallMs,cpuTotalWallMs,gpuCompletionReadbackMs;
            public bool fastCompleted;
            public double fastCpuMs;
            public string fastResult;
            public string[] builtSourceIds;
            public List<StepSample> steps=new();
        }
        [Serializable] public sealed class FieldHash
        {public string sha256;public long bytes;public double readbackAndHashWallMs;}
        [Serializable] public sealed class Verification
        {
            public string door;
            public bool directEqual,fillEqual;
            public double fullRebuildCpuWallMs;
            public FieldHash localDirect,localFill,fullDirect,fullFill;
        }
        [Serializable] public sealed class Report
        {
            public bool success,editorQueueBaseline=true,stepsAreObservedFrames=false,playerFpsMeasured=false,inputNetworkAudioCollisionLatencyMeasured=false;
            public string detail,limitation,utc,device,graphicsApi,revision,nativeProbeDoorId;
            public bool nativeProbeDoorFound;
            public bool candidateCompositionPrewarmed;
            public int seed=104,directBudget=DirectBudget,fillBudget=FillBudget,sources,doors,containers,props,width,height;
            public double factoryPreparationCpuWallMs,initialGpuCompletionReadbackMs;
            public long gpuOwnedBefore,gpuOwnedAfter;
            public bool warmCacheVerified;
            public int warmQueued,warmBuilds,warmSteps;
            public List<DoorCase> cases=new();
            public Verification verification;
        }
        private sealed class Candidate
        {public LevelLightScene.Door door;public string definition;public int overlapping;}

        public static void RunBatch()
        {
            try {EditorCoarseAbsorptionChecks.Run();Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static Report Run()
        {
            Directory.CreateDirectory(Output);
            var report=new Report {gpuOwnedBefore=LightTextureBudget.Bytes,utc=DateTime.UtcNow.ToString("O"),device=SystemInfo.graphicsDeviceName,
                graphicsApi=SystemInfo.graphicsDeviceType.ToString(),revision=Environment.GetEnvironmentVariable("REMAINS_TEST_REVISION"),nativeProbeDoorId=FactoryLegacyDoorProbe.DoorId,
                limitation="Это Editor baseline очередей полного seed104 при Step(2,2), не задержка ввода/сети/звука/коллизии и не Player FPS. Шаги выполняются подряд без реальных кадров. CPU wall включает внутренние runtime ReadPixels/driver waits; отдельный one-texel AsyncGPUReadback измеряет только дополнительное ожидание завершения после очереди, не чистое GPU kernel time. Actor-shadow Request не добавляется. Полная пересборка выполняется только один раз в конце для проверки local==full и исключена из измерений событий."};
            GameObject visual=null;
            try
            {
                var preparation=Stopwatch.StartNew();
                Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
                var world=new WorldState {seed=104,mechanismVersion=1};
                var catalog=AssetDatabase.LoadAssetAtPath<FactoryCatalogAsset>(FactoryCatalogAuthoring.AssetPath);
                Require(catalog!=null,"Нет сохранённого каталога завода.");
                FactoryPreparation.Create(world,catalog,0);FactoryContentSources.Prepare(world,"factory:0");
                var source=RoomAuthoring.Load("factory:0",world);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(source,"factory:0"));
                Require(world.containers.Count>1000 && world.actors.Count>200,"Для замера требуется полный завод со всеми контейнерами и NPC.");
                DoorContentInstaller.Apply(world,RoomDoorContent.Read(source,"factory:0"));
                var room=source.CreateLayout(false);
                visual=AuthoredRoomVisual.Create("factory:0",room,world);
                var view=visual.GetComponent<FactoryLevelView>();
                Require(view!=null,"Сохранённый завод не создал FactoryLevelView.");
                view.Synchronize(room,world,1);view.Focus(new Vector2(room.spawnX,room.spawnY));
                var light=view.Light;
                Require(light!=null && light.UsesGridFill && light.Direct is PolarDirectLight,"Требуется основной полярный direct и grid fill.");
                Finish(light);report.factoryPreparationCpuWallMs=preparation.Elapsed.TotalMilliseconds;
                report.initialGpuCompletionReadbackMs=Synchronize(light.Fill.Texture);
                report.sources=light.Sources.Count;report.doors=light.Scene.Doors.Count;report.containers=world.containers.Count;
                report.props=world.props.Count;report.width=light.Scene.Width;report.height=light.Scene.Height;
                var states=light.Scene.Doors.Values.OrderBy(door=>door.Id,StringComparer.Ordinal).ToArray();
                var overlap=new List<int>();var candidates=new List<Candidate>();
                foreach(var door in states)
                {
                    var authored=world.doors.SingleOrDefault(value=>value.level=="factory:0" && value.id==door.Id);
                    Require(authored!=null,"Свет содержит дверь без канонического исходного состояния: "+door.Id);
                    light.Sources.Overlapping(light.Scene.Texels(door.Bounds),overlap);
                    int enabled=overlap.Count(index=>light.Sources.All[index].Enabled);
                    if(enabled>0 && !authored.Destroyed) candidates.Add(new Candidate {door=door,definition=authored.definition,overlapping=enabled});
                }
                var ordered=candidates.OrderBy(candidate=>candidate.overlapping).ThenBy(candidate=>candidate.door.Id,StringComparer.Ordinal).ToArray();
                Require(ordered.Length>=3,"Не найдены три настоящие двери с пересекающим их светом.");
                var selected=new List<Candidate>();
                Add(ordered[0]);Add(ordered[ordered.Length/2]);Add(ordered[ordered.Length-1]);
                report.nativeProbeDoorFound=states.Any(door=>door.Id==report.nativeProbeDoorId);
                if(!report.nativeProbeDoorFound)
                    Debug.LogWarning($"Дверь native-пробы не измеряется: id={report.nativeProbeDoorId}; стандартная seed104 fixture не содержит дверь original-fixture FactoryLegacyDoorProbe. Этот отчёт измеряет только настоящие low/median/max двери стандартного завода, не native route.");
                foreach(var candidate in selected)
                {
                    if(PrewarmCandidates)
                    {
                        var prepared=(PolarDirectLight)light.Direct;
                        prepared.QueueWarmRegion(light.Scene.Texels(candidate.door.Bounds));
                        while(prepared.HasWarmWork)prepared.StepWarm(DirectBudget);
                        report.candidateCompositionPrewarmed=true;
                    }
                    for(int pass=0;pass<2;pass++)
                    {
                        report.cases.Add(Measure(light,states,candidate,!candidate.door.Blocks,pass==0?"first":"repeat"));
                        report.cases.Add(Measure(light,states,candidate,candidate.door.Blocks,pass==0?"first":"repeat"));
                    }
                }
                // Editor SyncDoors intentionally drains work synchronously; the measured path calls the same
                // LevelLight.SetDoors directly so the actual production Step(2,2) queue remains observable.
                // Verification independently uses this fixture's explicitly selected maximum-overlap door;
                // it is not a substitute for the unmeasured native original-fixture route.
                var verificationDoor=ordered[ordered.Length-1];
                report.cases.Add(Measure(light,states,verificationDoor,!verificationDoor.door.Blocks,"verification-local"));
                report.verification=new Verification {door=verificationDoor.door.Id,localDirect=ReadHash(light.Direct.Sum),localFill=ReadHash(light.Fill.Texture)};
                var full=Stopwatch.StartNew();light.BuildAll();report.verification.fullRebuildCpuWallMs=full.Elapsed.TotalMilliseconds;
                report.verification.fullDirect=ReadHash(light.Direct.Sum);report.verification.fullFill=ReadHash(light.Fill.Texture);
                report.verification.directEqual=report.verification.localDirect.sha256==report.verification.fullDirect.sha256;
                report.verification.fillEqual=report.verification.localFill.sha256==report.verification.fullFill.sha256;
                Require(report.verification.directEqual,"Локальный direct отличается от полной сборки.");
                Require(report.verification.fillEqual,"Локальное заполнение отличается от полной сборки.");
                var polar=(PolarDirectLight)light.Direct;
                long revision=polar.Revision;int adds=polar.Adds,recompositions=polar.Recompositions;
                int warmBuilds=polar.Builds;
                polar.QueueWarmRegion(new RectInt(0,0,light.Scene.Width,light.Scene.Height));
                report.warmQueued=polar.WarmQueued;
                Require(report.warmQueued<=PolarDirectLight.MaximumWarmFields,"Предподготовка превысила предел источников.");
                while(polar.HasWarmWork)
                {
                    int before=polar.Builds;polar.StepWarm(1);report.warmSteps++;
                    Require(polar.Builds-before<=1,"Предподготовка превысила бюджет одного поля.");
                    Require(!light.HasPendingPublication,"Предподготовка создала барьер публикации.");
                    Require(report.warmSteps<=PolarDirectLight.MaximumWarmFields,"Очередь предподготовки не завершается.");
                }
                report.warmBuilds=polar.Builds-warmBuilds;
                Require(polar.Revision==revision && polar.Adds==adds && polar.Recompositions==recompositions,"Предподготовка изменила опубликованный direct.");
                Require(polar.CacheBytes<=PolarDirectLight.DefaultCacheBytes,"Предподготовка превысила бюджет кеша.");
                Require(ReadHash(polar.Sum).sha256==report.verification.fullDirect.sha256,"Предподготовка изменила пиксели direct.");
                Require(ReadHash(light.Fill.Texture).sha256==report.verification.fullFill.sha256,"Предподготовка изменила пиксели заполнения.");
                report.warmCacheVerified=true;
                report.success=true;report.detail="PASS — несколько настоящих дверей seed104, открытие/закрытие и повтор, отдельные queue/CPU-wall/GPU-completion измерения; local==full direct/fill.";
                Debug.Log("DoorLightLatencyChecks: "+report.detail+" Отчёт: "+Path.Combine(Output,"baseline.json"));
                return report;
                void Add(Candidate candidate) {if(selected.All(value=>value.door.Id!=candidate.door.Id))selected.Add(candidate);}
            }
            catch(Exception error) {report.detail=error.ToString();throw;}
            finally
            {
                if(visual!=null){visual.GetComponent<FactoryLevelView>()?.Release();Object.DestroyImmediate(visual);}
                FactoryContentSources.Clear();
                report.gpuOwnedAfter=LightTextureBudget.Bytes;
                bool leaked=report.success && report.gpuOwnedAfter!=report.gpuOwnedBefore;
                if(leaked){report.success=false;report.detail=$"GPU-владелец пробы не освободил текстуры: before={report.gpuOwnedBefore}, after={report.gpuOwnedAfter}.";}
                File.WriteAllText(Path.Combine(Output,"baseline.json"),JsonUtility.ToJson(report,true));
                if(leaked)throw new InvalidOperationException(report.detail);
            }
        }

        private static DoorCase Measure(LevelLight light,LevelLightScene.Door[] states,Candidate candidate,bool blocks,string pass)
        {
            Require(!light.HasWork && !light.HasPendingPublication,"Новое измерение началось до завершения предыдущей очереди.");
            var direct=(PolarDirectLight)light.Direct;
            var result=new DoorCase {door=candidate.door.Id,definition=candidate.definition,bounds=candidate.door.Bounds,
                blocks=blocks,action=blocks?"close":"open",pass=pass,overlappingEnabledSources=candidate.overlapping};
            int at=Array.FindIndex(states,door=>door.Id==candidate.door.Id);
            Require(at>=0 && states[at].Blocks!=blocks,"Измерение не меняет состояние настоящей двери: "+candidate.door.Id);
            states[at]=new LevelLightScene.Door(candidate.door.Id,candidate.door.Bounds,candidate.door.Opacity,blocks);
            result.gpuDrainBeforeMs=Synchronize(light.Fill.Texture);
            int builds=direct.Builds,adds=direct.Adds,recompositions=direct.Recompositions,evictions=direct.Evictions;
            var total=Stopwatch.StartNew();var clock=Stopwatch.StartNew();
            light.SetDoors(states);
            if(UseFastDoor)
            {
                result.fastCompleted=light.TryCompleteDoorChange();result.fastCpuMs=light.LastDoorCpuMilliseconds;
                result.fastResult=light.LastDoorResult;result.maxStepCpuWallMs=result.fastCpuMs;
            }
            result.eventCpuWallMs=clock.Elapsed.TotalMilliseconds;result.affectedSources=direct.LastAffectedSources;
            while(light.HasPendingPublication)
            {
                Require(result.stepsUntilPublication<MaximumSteps,"Очередь двери не завершилась: "+candidate.door.Id);
                var sample=new StepSample {step=++result.stepsUntilPublication,directWorkBefore=direct.HasWork};
                clock.Restart();light.Step(DirectBudget,FillBudget);sample.cpuWallMs=clock.Elapsed.TotalMilliseconds;
                result.stepsCpuWallMs+=sample.cpuWallMs;result.maxStepCpuWallMs=Math.Max(result.maxStepCpuWallMs,sample.cpuWallMs);
                sample.directBuilds=direct.Builds-builds;sample.gridCells=light.Fill.LastGridCells;
                sample.directPendingAfter=direct.HasPendingPublication;sample.fillPendingAfter=light.Fill.HasWork;sample.pendingAfter=light.HasPendingPublication;
                if(result.firstFillStep==0 && light.Fill.LastGridCells>0)result.firstFillStep=sample.step;
                result.steps.Add(sample);
            }
            result.cpuTotalWallMs=total.Elapsed.TotalMilliseconds;
            result.directBuilds=direct.Builds-builds;result.directAdds=direct.Adds-adds;
            result.directRecompositions=direct.Recompositions-recompositions;result.directEvictions=direct.Evictions-evictions;
            result.gridCells=light.Fill.LastGridCells;result.reconstructedTiles=light.Fill.LastReconstructedTiles;
            result.builtSourceIds=direct.LastBuiltIds.ToArray();
            result.gpuCompletionReadbackMs=Synchronize(light.Fill.Texture);
            while(light.HasWork)
            {
                Require(result.remainingCacheSteps<MaximumSteps,"Остаток запросов кэша не завершился.");
                light.Step(DirectBudget,FillBudget);result.remainingCacheSteps++;
            }
            return result;
        }
        private static void Finish(LevelLight light)
        {int steps=0;while(light.HasWork){light.Step(DirectBudget,FillBudget);Require(++steps<MaximumSteps,"Начальная очередь не завершилась.");}}
        private static double Synchronize(Texture texture)
        {
            var clock=Stopwatch.StartNew();
            var request=AsyncGPUReadback.Request(texture,0,0,1,0,1,0,1,TextureFormat.RGBAFloat);
            request.WaitForCompletion();Require(!request.hasError,"Ошибка контрольного one-texel GPU завершения.");
            return clock.Elapsed.TotalMilliseconds;
        }
        private static FieldHash ReadHash(Texture texture)
        {
            var clock=Stopwatch.StartNew();var request=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);
            request.WaitForCompletion();Require(!request.hasError,"Ошибка GPU-проверки "+texture.name);
            var bytes=request.GetData<byte>();using var hash=SHA256.Create();var chunk=new byte[65536];
            for(int offset=0;offset<bytes.Length;offset+=chunk.Length)
            {
                int count=Math.Min(chunk.Length,bytes.Length-offset);
                Unity.Collections.NativeArray<byte>.Copy(bytes,offset,chunk,0,count);
                hash.TransformBlock(chunk,0,count,null,0);
            }
            hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
            return new FieldHash {sha256=BitConverter.ToString(hash.Hash).Replace("-",""),bytes=bytes.Length,readbackAndHashWallMs=clock.Elapsed.TotalMilliseconds};
        }
        private static void Require(bool value,string reason)
        {if(!value)throw new InvalidOperationException("Базовая очередь света двери: "+reason);}
    }
}
