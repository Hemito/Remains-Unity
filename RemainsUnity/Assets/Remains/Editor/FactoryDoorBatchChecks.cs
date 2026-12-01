using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // Opt-in real PlayMode queue observation. Explicit light fixture, not input/network/audio/collision.
    [InitializeOnLoad]
    public static class FactoryDoorBatchChecks
    {
        private const string Key="Remains.FactoryDoorBatchChecks";
        private static string Output=>Path.GetFullPath(Remains.Runtime.Seed104CpuBaselineProbe.Argument("-door-batch-output",Path.Combine(Application.dataPath,"../../.reference/door-batch-20261125")));
        private static readonly SpriteEmission[] NoFlashes=Array.Empty<SpriteEmission>();
        private static readonly ProjectedLightShadow[] NoMasks=Array.Empty<ProjectedLightShadow>();
        private static readonly string[] NoIds=Array.Empty<string>();
        [Serializable] public sealed class Frame
        {
            public int unityFrame,afterFrames,fillStepCoarseUpdates,fillStepReconstructionCommands;public long fillStepFineTexels;public double afterMilliseconds;
            public bool coarsePending,presentationPending;public long presented,target;
        }
        [Serializable] public sealed class Event
        {
            public string name;public string[] doors;public bool open,superseded,pendingAtReverse,exactFront,exactBack,exactFill;
            public int requestFrame,publicationFrame=-1,publicationFrames=-1,maxObservedCoarseUpdates,maxObservedReconstructionCommands;public long maxObservedFineTexels;
            public double eventCpuMs,publicationMilliseconds=-1,verificationMilliseconds;
            public bool coarsePendingAtPublication,presentationPendingAtPublication;
            public string localFront,fullFront,localBack,fullBack,localFill,fullFill;
            public long targetRevision;public List<Frame> frames=new();
            [NonSerialized] public double at;
        }
        [Serializable] public sealed class Report
        {
            public bool success,playMode=true,inputMeasured=false,networkMeasured=false,audioMeasured=false,collisionMeasured=false;
            public string detail,limitation;public int seed=104,containers,npcs,sources,doors,sharedSources;
            public bool fourDoorCase;public List<Event> events=new();
        }
        private sealed class Candidate {public DoorState door;public HashSet<int> sources;}
        private sealed class Plan {public string name;public string[] ids;public bool reverse;}
        private static FactoryLevelView view;
        private static GameObject visual;
        private static IDisposable catalog;
        private static WorldState world;
        private static Dictionary<string,bool> original;
        private static readonly List<Plan> plans=new();
        private static Report report;
        private static Event current;
        private static int planIndex,state,lastFrame=-1,settled;
        private static bool closing;
        private static long revision=1;
        static FactoryDoorBatchChecks(){if(SessionState.GetBool(Key,false))EditorApplication.update+=Watch;}
        public static void RunBatch()
        {
            Directory.CreateDirectory(Output);SessionState.SetBool(Key,true);
            SessionState.SetFloat(Key+".deadline",(float)EditorApplication.timeSinceStartup+1200);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            EditorApplication.update-=Watch;EditorApplication.update+=Watch;EditorApplication.EnterPlaymode();
        }
        private static void Watch()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup<=SessionState.GetFloat(Key+".deadline",0),"Таймаут PlayMode batch doors.");
                if(!EditorApplication.isPlaying || Time.frameCount==lastFrame)return;
                lastFrame=Time.frameCount;
                if(view==null){Prepare();return;}
                Require(view.Failure==null,"FactoryLevelView failure: "+view.Failure);
                if(state==0)
                {
                    if(planIndex>=plans.Count){Finish();return;}
                    foreach(var door in world.doors)if(original.TryGetValue(door.id,out bool open))door.open=open;
                    foreach(string id in plans[planIndex].ids){var door=world.doors.Single(d=>d.id==id);door.open=false;door.revision++;}
                    view.SyncDoors(Doors(),++revision);state=1;settled=0;closing=false;return;
                }
                Present();
                if(state==1)
                {
                    if(Busy()){settled=0;return;}
                    if(++settled<2)return;
                    StartEvent(true);
                    if(plans[planIndex].reverse)
                    {
                        Require(view.Light.HasPendingPresentation,"Reverse case не воспроизведён: первая версия уже опубликована.");
                        current.superseded=true;current.pendingAtReverse=true;
                        StartEvent(false);closing=true;
                    }
                    state=2;return;
                }
                if(state==2)
                {
                    Observe();
                    if(current.publicationFrame<0)return;
                    if(Busy()){settled=0;return;}
                    if(++settled<2)return;
                    Verify();
                    if(!closing){closing=true;StartEvent(false);return;}
                    planIndex++;state=0;return;
                }
            }
            catch(Exception error)
            {
                Debug.LogException(error);if(report==null)report=new Report();report.detail=error.ToString();Save();End(1);
            }
        }
        private static DoorState[] Doors()=>world.doors.Where(d=>d.level=="factory:0").ToArray();
        private static bool Busy()=>view.Light.PresentationOnly?view.Light.HasPendingPresentation:
            view.Light.HasWork || ((PolarDirectLight)view.Light.Direct).HasWarmWork;
        private static void Present()
        {
            view.RenderMuzzleFlashes(NoFlashes,NoMasks,NoIds);
            Require(view.Failure==null,"Ошибка RenderMuzzleFlashes: "+view.Failure);
        }
        private static void Prepare()
        {
            catalog=RoomCatalogAsset.AcquireRuntime("FactoryDoorBatchChecks");
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();world=new WorldState{seed=104,mechanismVersion=1};
            FactoryPreparation.Create(world,AssetDatabase.LoadAssetAtPath<FactoryCatalogAsset>(FactoryCatalogAuthoring.AssetPath),0);
            FactoryContentSources.Prepare(world,"factory:0");var source=RoomAuthoring.Load("factory:0",world);
            RoomContentInstaller.Apply(world,RoomContentBatch.Read(source,"factory:0"));
            DoorContentInstaller.Apply(world,RoomDoorContent.Read(source,"factory:0"));var room=source.CreateLayout(false);
            Require(world.containers.Count>1000 && world.actors.Count(a=>!a.player)>200,"Нужен полный seed104 с контейнерами и NPC.");
            visual=AuthoredRoomVisual.Create("factory:0",room,world);view=visual.GetComponent<FactoryLevelView>();
            view.Synchronize(room,world,revision);view.Focus(new Vector2(room.spawnX,room.spawnY));
            Require(view.Light?.Direct is PolarDirectLight && view.Light.UsesGridFill,"Нужен polar/grid backend.");
            original=Doors().ToDictionary(d=>d.id,d=>d.open,StringComparer.Ordinal);
            var candidates=new List<Candidate>();var nearby=new List<int>();
            foreach(var door in Doors().Where(d=>!d.Destroyed && d.CanInteract))
            {
                view.Light.Sources.Overlapping(view.Light.Scene.Texels(door.Bounds),nearby);
                var enabled=new HashSet<int>(nearby.Where(i=>view.Light.Sources.All[i].Enabled));
                if(enabled.Count>0)candidates.Add(new Candidate{door=door,sources=enabled});
            }
            var a=candidates.OrderByDescending(c=>c.sources.Count).ThenBy(c=>c.door.id,StringComparer.Ordinal).First();
            var neighbours=candidates.Where(c=>c!=a).OrderByDescending(c=>c.sources.Count(a.sources.Contains)).ThenBy(c=>c.door.id,StringComparer.Ordinal).ToArray();
            var b=neighbours.First();int shared=b.sources.Count(a.sources.Contains);Require(shared>0,"Нет двух дверей с общими источниками.");
            var pair=new[]{a.door.id,b.door.id};plans.Add(new Plan{name="nearby-2",ids=pair});
            var close=neighbours.Where(c=>c.sources.Count(a.sources.Contains)>0).Take(3).ToArray();
            if(close.Length==3)plans.Add(new Plan{name="nearby-4",ids=new[]{a.door.id}.Concat(close.Select(c=>c.door.id)).ToArray()});
            var reverseIds=close.Length==3?new[]{a.door.id}.Concat(close.Select(c=>c.door.id)).ToArray():pair;
            plans.Add(new Plan{name="reverse-during-pending-"+reverseIds.Length,ids=reverseIds,reverse=true});
            var far=candidates.Where(c=>c!=a && !c.sources.Overlaps(a.sources) && !c.door.Bounds.Overlaps(a.door.Bounds))
                .OrderByDescending(c=>(c.door.Bounds.center-a.door.Bounds.center).sqrMagnitude).FirstOrDefault();
            Require(far!=null,"Нет дальней двери без общих affected источников.");
            plans.Add(new Plan{name="distant-2-disjoint-sources",ids=new[]{a.door.id,far.door.id}});
            var center=a.door.Bounds.center;view.Focus(center);view.SetViewArea(new Rect(center-new Vector2(9,5.25f),new Vector2(18,10.5f)));
            report=new Report{containers=world.containers.Count,npcs=world.actors.Count(a=>!a.player),sources=view.Light.Sources.Count,doors=Doors().Length,sharedSources=shared,fourDoorCase=close.Length==3,
                limitation="Explicit light fixture: real FactoryLevelView coroutine and PlayMode frames, one SyncDoors snapshot per batch. Not production input/network/audio/collision or Player FPS. Event CPU includes SyncDoors only; publication timing excludes full rebuild/readback. Editor scheduling and earlier verification GPU work can affect later wall-clock timing. Per-Step counters are observations of last completed Step (may be retained when no new Step ran); maxima are not sums. Reverse uses four doors when available and must not be compared to the former two-door reverse baseline as identical work. Distant doors retain their own world rectangles; this harness does not union them. Exact local front/back/fill is compared after stabilization against the same owned camera after full BuildAll."};
            state=0;Save();
        }
        private static void StartEvent(bool open)
        {
            var plan=plans[planIndex];
            foreach(string id in plan.ids){var door=world.doors.Single(d=>d.id==id);door.open=open;door.revision++;}
            current=new Event{name=plan.name+(open?"-open":"-close"),doors=plan.ids,open=open,requestFrame=Time.frameCount,targetRevision=++revision,at=Time.realtimeSinceStartupAsDouble};
            report.events.Add(current);settled=0;
            var clock=System.Diagnostics.Stopwatch.StartNew();view.SyncDoors(Doors(),revision);current.eventCpuMs=clock.Elapsed.TotalMilliseconds;
            Present();Observe();
        }
        private static void Observe()
        {
            if(current==null)return;
            var fill=view.Light.Fill;
            Require(fill.LastStepCoarseUpdates<=2,"Превышен fill CPU solve budget 2/Step.");
            Require(fill.LastStepFineTexels<=LevelGridFill.PreparedFineTexelBudget,"Превышен bounded fine GPU budget/Step.");
            current.maxObservedCoarseUpdates=Math.Max(current.maxObservedCoarseUpdates,fill.LastStepCoarseUpdates);
            current.maxObservedReconstructionCommands=Math.Max(current.maxObservedReconstructionCommands,fill.LastStepReconstructionCommands);
            current.maxObservedFineTexels=Math.Max(current.maxObservedFineTexels,fill.LastStepFineTexels);
            current.frames.Add(new Frame{fillStepCoarseUpdates=fill.LastStepCoarseUpdates,fillStepReconstructionCommands=fill.LastStepReconstructionCommands,fillStepFineTexels=fill.LastStepFineTexels,unityFrame=Time.frameCount,afterFrames=Time.frameCount-current.requestFrame,afterMilliseconds=(Time.realtimeSinceStartupAsDouble-current.at)*1000,
                coarsePending=view.Light.HasPendingPublication,presentationPending=view.Light.HasPendingPresentation,presented=view.PresentedDoorRevision,target=current.targetRevision});
            if(current.publicationFrame<0 && view.PresentedDoorRevision>=current.targetRevision)
            {
                current.publicationFrame=Time.frameCount;current.publicationFrames=Time.frameCount-current.requestFrame;
                current.publicationMilliseconds=(Time.realtimeSinceStartupAsDouble-current.at)*1000;
                current.coarsePendingAtPublication=view.Light.HasPendingPublication;current.presentationPendingAtPublication=view.Light.HasPendingPresentation;
                Require(!current.presentationPendingAtPublication,"PresentedDoorRevision пересёк presentation barrier раньше готовности.");
            }
        }
        private static void Verify()
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var owned=(LevelLightView)typeof(FactoryLevelView).GetField("lightView",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(view);
            var front=(Texture)typeof(LevelLightView).GetField("front",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(owned);
            var back=(Texture)typeof(LevelLightView).GetField("back",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(owned);
            Require(Shader.GetGlobalTexture("_RemainsRadiance")==front && Shader.GetGlobalTexture("_RemainsBackgroundRadiance")==back,"Глобальные текстуры принадлежат другой камере.");
            current.localFront=Hash(front);current.localBack=Hash(back);current.localFill=Hash(view.Light.Fill.Texture);
            view.Light.BuildAll();Present();
            Require(Shader.GetGlobalTexture("_RemainsRadiance")==front && Shader.GetGlobalTexture("_RemainsBackgroundRadiance")==back,"Full oracle заменил владельца камеры.");
            current.fullFront=Hash(front);current.fullBack=Hash(back);current.fullFill=Hash(view.Light.Fill.Texture);
            current.exactFront=current.localFront==current.fullFront;current.exactBack=current.localBack==current.fullBack;current.exactFill=current.localFill==current.fullFill;
            current.verificationMilliseconds=clock.Elapsed.TotalMilliseconds;
            Require(current.exactFront && current.exactBack && current.exactFill,"Local != full: "+current.name);Save();
        }
        private static string Hash(Texture texture)
        {
            var request=AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);request.WaitForCompletion();Require(!request.hasError,"Ошибка GPU exact readback.");
            var bytes=request.GetData<byte>();using var hash=SHA256.Create();var chunk=new byte[65536];
            for(int offset=0;offset<bytes.Length;offset+=chunk.Length){int count=Math.Min(chunk.Length,bytes.Length-offset);Unity.Collections.NativeArray<byte>.Copy(bytes,offset,chunk,0,count);hash.TransformBlock(chunk,0,count,null,0);}
            hash.TransformFinalBlock(Array.Empty<byte>(),0,0);return BitConverter.ToString(hash.Hash).Replace("-","");
        }
        private static void Finish()
        {
            Require(report.events.Where(e=>!e.superseded).All(e=>e.publicationFrame>=0 && e.exactFront && e.exactBack && e.exactFill),"Нет всех подтверждений публикации/exact oracle.");
            report.success=true;report.detail="PASS — PlayMode batches2/4 (если доступны), open/close, reverse pending и disjoint distant; exact owned camera front/back/fill local==full.";Save();Debug.Log(report.detail);End(0);
        }
        private static void Save(){if(report!=null)File.WriteAllText(Path.Combine(Output,"report.json"),JsonUtility.ToJson(report,true));}
        private static void End(int code)
        {
            SessionState.SetBool(Key,false);EditorApplication.update-=Watch;
            if(visual!=null){view?.Release();Object.DestroyImmediate(visual);}FactoryContentSources.Clear();catalog?.Dispose();catalog=null;EditorApplication.Exit(code);
        }
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException("Batch дверей: "+message);}
    }
}
