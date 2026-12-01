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
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // Explicit full-factory Editor experiment; steps are queue calls, not Player frames.
    public static class DoorLightInterleavingChecks
    {
        private const int Budget=2,MaximumSteps=10000;
        private static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/door-interleaving-20261123"));
        [Serializable] public sealed class Case
        {
            public string name,localDirect,fullDirect,localFill,fullFill;
            public bool pendingAtInterruption,warmPendingAtFirstEvent,directEqual,fillEqual;
            public int events,steps,builds,maxBuildsPerStep,warmQueued;
            public double queueCpuMs,maxStepCpuMs,verificationCpuMs;
        }
        [Serializable] public sealed class Report
        {
            public bool success,editorQueueOnly=true,playerFramesMeasured=false,networkMeasured=false;
            public string utc,detail,limitation,doorA,doorB;
            public int seed=104,sources,doors,containers,sharedSources,directBudget=Budget,fillBudget=Budget;
            public long gpuBefore,gpuAfter;
            public List<Case> cases=new();
        }
        private sealed class Candidate
        {public int at;public HashSet<int> sources;}

        public static void RunBatch()
        {
            try{Run();EditorApplication.Exit(0);}
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static Report Run()
        {
            Directory.CreateDirectory(Output);
            var report=new Report {utc=DateTime.UtcNow.ToString("O"),gpuBefore=LightTextureBudget.Bytes,
                limitation="Editor seed104, настоящие двери с общими источниками, прямые SetDoors и прежние бюджеты Step(2,2). Это не Player FPS и не input/network/audio/collision latency. Полный BuildAll и AsyncGPUReadback выполняются только после завершения локальной очереди для exact проверки, вне CPU стоимости события. Fast-door shortcut намеренно не вызывается: проверяется очередь при ранних и пересекающихся событиях."};
            GameObject visual=null;
            try
            {
                Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
                var world=new WorldState {seed=104,mechanismVersion=1};
                var catalog=AssetDatabase.LoadAssetAtPath<FactoryCatalogAsset>(FactoryCatalogAuthoring.AssetPath);
                Require(catalog!=null,"Нет сохранённого каталога завода.");
                FactoryPreparation.Create(world,catalog,0);FactoryContentSources.Prepare(world,"factory:0");
                var source=RoomAuthoring.Load("factory:0",world);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(source,"factory:0"));
                DoorContentInstaller.Apply(world,RoomDoorContent.Read(source,"factory:0"));
                Require(world.containers.Count>1000 && world.actors.Count>200,"Требуется полный завод с контейнерами и NPC.");
                var room=source.CreateLayout(false);
                visual=AuthoredRoomVisual.Create("factory:0",room,world);
                var view=visual.GetComponent<FactoryLevelView>();Require(view!=null,"Нет FactoryLevelView.");
                view.Synchronize(room,world,1);view.Focus(new Vector2(room.spawnX,room.spawnY));
                var light=view.Light;Require(light!=null && light.UsesGridFill && light.Direct is PolarDirectLight,"Требуются polar direct/grid fill.");
                var polar=(PolarDirectLight)light.Direct;Drain(light,null);
                report.sources=light.Sources.Count;report.doors=light.Scene.Doors.Count;report.containers=world.containers.Count;
                var original=light.Scene.Doors.Values.OrderBy(value=>value.Id,StringComparer.Ordinal).ToArray();
                var nearby=new List<int>();var candidates=new List<Candidate>();
                for(int i=0;i<original.Length;i++)
                {
                    var authored=world.doors.SingleOrDefault(value=>value.id==original[i].Id && value.level=="factory:0");
                    Require(authored!=null,"Дверь без канонического состояния: "+original[i].Id);
                    if(authored.Destroyed)continue;
                    light.Sources.Overlapping(light.Scene.Texels(original[i].Bounds),nearby);
                    var enabled=new HashSet<int>(nearby.Where(index=>light.Sources.All[index].Enabled));
                    if(enabled.Count>0)candidates.Add(new Candidate {at=i,sources=enabled});
                }
                // Diagnostic selection is deliberate: maximum affected-source door, then a real neighbour
                // sharing the most contributors. This does not change the production source of geometry.
                var a=candidates.OrderByDescending(value=>value.sources.Count).ThenBy(value=>original[value.at].Id,StringComparer.Ordinal).First();
                var b=candidates.Where(value=>value.at!=a.at).OrderByDescending(value=>value.sources.Count(a.sources.Contains))
                    .ThenBy(value=>original[value.at].Id,StringComparer.Ordinal).First();
                report.sharedSources=b.sources.Count(a.sources.Contains);
                Require(report.sharedSources>0,"Не найдена настоящая пара дверей с общими источниками.");
                report.doorA=original[a.at].Id;report.doorB=original[b.at].Id;

                for(int scenario=0;scenario<3;scenario++)
                {
                    light.SetDoors(original);Drain(light,null);
                    var states=(LevelLightScene.Door[])original.Clone();
                    var result=new Case {name=new[]{"before-warm-before-step","reverse-during-partial-publication","warm-during-repeated-overlap"}[scenario]};
                    report.cases.Add(result);
                    polar.QueueWarmRegion(light.Scene.Texels(original[a.at].Bounds));result.warmQueued=polar.WarmQueued;
                    Require(polar.HasWarmWork,"Для раннего запроса нужна ещё не обслуженная очередь предподготовки.");
                    result.warmPendingAtFirstEvent=polar.HasWarmWork;
                    // One pinned actor-shadow field must survive optional prefetch and geometry invalidation.
                    int pinnedIndex=a.sources.OrderBy(index=>(long)light.Sources.All[index].Texels.width*light.Sources.All[index].Texels.height).First();
                    var pinnedSource=light.Sources.All[pinnedIndex];
                    Require((long)pinnedSource.Texels.width*pinnedSource.Texels.height*8<=PolarDirectLight.DefaultCacheBytes,
                        "Ни одно поле выбранной двери не помещается для проверки обязательного запроса.");
                    string pinned=pinnedSource.Id;
                    polar.Request(new[]{pinned});
                    if(scenario==2)
                    {
                        long revision=polar.Revision;int adds=polar.Adds,recompositions=polar.Recompositions;
                        polar.StepWarm(1);
                        Require(polar.Revision==revision && polar.Adds==adds && polar.Recompositions==recompositions && !light.HasPendingPublication,
                            "Предподготовка изменила публикацию до события.");
                    }
                    int startBuilds=polar.Builds;
                    var clock=Stopwatch.StartNew();
                    Toggle(a.at); // request arrives while warm queue has not been drained
                    if(scenario==0)
                    {
                        Toggle(b.at);Toggle(a.at); // opposite versions coalesce before any worker step
                    }
                    else
                    {
                        Step(light,result);
                        result.pendingAtInterruption=light.HasPendingPublication;
                        Require(result.pendingAtInterruption,"Выбранная дверь завершилась за один Step: interruption case не воспроизведён.");
                        Toggle(b.at);Toggle(a.at);
                        Step(light,result);
                        Toggle(a.at);Toggle(b.at);
                        if(scenario==2)
                        {
                            long revision=polar.Revision;int adds=polar.Adds,recompositions=polar.Recompositions;
                            polar.StepWarm(1);
                            Require(polar.Revision==revision && polar.Adds==adds && polar.Recompositions==recompositions,
                                "Предподготовка опубликовала незавершённую версию двери.");
                            Toggle(b.at);
                        }
                    }
                    Drain(light,result);result.queueCpuMs=clock.Elapsed.TotalMilliseconds;result.builds=polar.Builds-startBuilds;
                    Require(polar.ReadyOrNone(pinned),"Обязательное поле тени не восстановлено: "+pinned);
                    Require(polar.TryGetField(pinned,out _,out _),"Обязательное поле отсутствует или было отклонено: "+pinned);
                    while(polar.HasWarmWork)
                    {
                        long revision=polar.Revision;int adds=polar.Adds,recompositions=polar.Recompositions;
                        polar.StepWarm(Budget);
                        Require(polar.ReadyOrNone(pinned),"Предподготовка вытеснила обязательное поле: "+pinned);
                        Require(polar.TryGetField(pinned,out _,out _),"Предподготовка потеряла текстуру обязательного поля: "+pinned);
                        Require(polar.Revision==revision && polar.Adds==adds && polar.Recompositions==recompositions && !light.HasPendingPublication,
                            "Предподготовка изменила готовую публикацию.");
                    }
                    Require(polar.CacheBytes<=PolarDirectLight.DefaultCacheBytes,"Кеш превысил прежние 64 МБ.");
                    var verification=Stopwatch.StartNew();
                    result.localDirect=Hash(polar.Sum);result.localFill=Hash(light.Fill.Texture);
                    light.BuildAll();
                    result.fullDirect=Hash(polar.Sum);result.fullFill=Hash(light.Fill.Texture);
                    result.directEqual=result.localDirect==result.fullDirect;result.fillEqual=result.localFill==result.fullFill;
                    result.verificationCpuMs=verification.Elapsed.TotalMilliseconds;
                    Require(result.directEqual,"Direct local!=full: "+result.name);
                    Require(result.fillEqual,"Fill local!=full: "+result.name);
                    polar.Request(Array.Empty<string>());
                    void Toggle(int at)
                    {
                        var before=states[at];states[at]=new LevelLightScene.Door(before.Id,before.Bounds,before.Opacity,!before.Blocks);
                        light.SetDoors(states);result.events++;
                        Require(light.HasPendingPublication,"Событие двери потеряло барьер публикации: "+before.Id);
                    }
                }
                report.success=true;report.detail="PASS — ранние запросы, общие источники двух дверей, отмена частичной очереди, обязательное поле и exact direct/fill local==full.";
                Debug.Log("DoorLightInterleavingChecks: "+report.detail);return report;
            }
            catch(Exception error){report.detail=error.ToString();throw;}
            finally
            {
                if(visual!=null){visual.GetComponent<FactoryLevelView>()?.Release();Object.DestroyImmediate(visual);}
                FactoryContentSources.Clear();report.gpuAfter=LightTextureBudget.Bytes;
                bool leaked=report.gpuAfter!=report.gpuBefore;
                if(leaked){report.success=false;report.detail+=$" GPU-текстуры не освобождены: before={report.gpuBefore}, after={report.gpuAfter}.";}
                File.WriteAllText(Path.Combine(Output,"report.json"),JsonUtility.ToJson(report,true));
                if(leaked)throw new InvalidOperationException(report.detail);
            }
        }
        private static void Drain(LevelLight light,Case result)
        {
            int steps=0;while(light.HasWork)
            {Require(++steps<MaximumSteps,"Очередь не завершилась.");Step(light,result);}
            Require(!light.HasPendingPublication,"После drain осталась незавершённая публикация.");
        }
        private static void Step(LevelLight light,Case result)
        {
            int builds=light.Direct.Builds;var clock=Stopwatch.StartNew();light.Step(Budget,Budget);
            int delta=light.Direct.Builds-builds;Require(delta<=Budget,"Превышен прежний build budget 2.");
            if(result==null)return;
            result.steps++;result.maxBuildsPerStep=Math.Max(result.maxBuildsPerStep,delta);
            result.maxStepCpuMs=Math.Max(result.maxStepCpuMs,clock.Elapsed.TotalMilliseconds);
        }
        private static string Hash(Texture texture)
        {
            var read=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);read.WaitForCompletion();
            Require(!read.hasError,"Ошибка exact GPU readback: "+texture.name);
            var bytes=read.GetData<byte>();using var hash=SHA256.Create();var chunk=new byte[65536];
            for(int offset=0;offset<bytes.Length;offset+=chunk.Length)
            {int count=Math.Min(chunk.Length,bytes.Length-offset);Unity.Collections.NativeArray<byte>.Copy(bytes,offset,chunk,0,count);hash.TransformBlock(chunk,0,count,null,0);}
            hash.TransformFinalBlock(Array.Empty<byte>(),0,0);return BitConverter.ToString(hash.Hash).Replace("-","");
        }
        private static void Require(bool value,string reason)
        {if(!value)throw new InvalidOperationException("Чередование дверного света: "+reason);}
    }
}
