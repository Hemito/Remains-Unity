using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Remains.Presentation
{
    public partial class PolarDirectLight
    {
        // Only maps used by the active camera. No per-level atlas and no readbacks.
        public const long DetailMapBudget=64L*1024*1024;
        private sealed class DetailMap {public RenderTexture Texture;public LinkedListNode<int> Node;}
        private readonly Dictionary<int,DetailMap> detailMaps=new();
        private readonly Dictionary<int,int> detailVersions=new();
        private readonly LinkedList<int> detailLru=new();
        public long DetailMapBytes {get;private set;}
        public int DetailMapBuilds {get;private set;}
        public long DetailMapHits {get;private set;}
        public long DetailMapMisses {get;private set;}
        public long DetailMapEvictions {get;private set;}
        public long DetailMapInvalidations {get;private set;}
        public int DetailDraws {get;private set;}
        public int DetailEpoch {get;private set;}
        // Scene/emitter version for detailed rendering, independent of the derived coarse sum.
        public long DetailRevision {get;private set;}
        public int DetailVersion(int index)=>detailVersions.TryGetValue(index,out int version)?version:0;
        // Presence only: invalidation removes a stale map. Readiness observation never warms the cache.
        public bool DetailMapReady(int index)
        {
            EnsureAlive();if(index<0 || index>=sources.Count)throw new ArgumentOutOfRangeException(nameof(index));
            return detailMaps.ContainsKey(index);
        }
        private void InvalidateDetailMap(int index)
        {
            DetailRevision++;
            detailVersions[index]=DetailVersion(index)+1;
            if(!detailMaps.Remove(index,out var entry))return;
            DetailMapInvalidations++;
            detailLru.Remove(entry.Node);DetailMapBytes-=(long)entry.Texture.width*entry.Texture.height*entry.Texture.volumeDepth*4;
            LightTextureBudget.Release(entry.Texture);
        }
        private void ReleaseDetailMaps()
        {
            foreach(var entry in detailMaps.Values)LightTextureBudget.Release(entry.Texture);
            detailMaps.Clear();detailLru.Clear();DetailMapBytes=0;DetailEpoch++;DetailRevision++;
        }
        private Texture DetailMapFor(int index)
        {
            using var timing=Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: карта источника");
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: параметры карты")) Configure(index);
            if(detailMaps.TryGetValue(index,out var entry))
            {DetailMapHits++;detailLru.Remove(entry.Node);detailLru.AddLast(entry.Node);return entry.Texture;}
            DetailMapMisses++;
            var source=sources.All[index];int angles=Angles(source),rows=Rows(source);
            long bytes=(long)angles*rows*source.Samples.Length*4;
            if(bytes>DetailMapBudget)throw new InvalidOperationException($"Подробный свет: карта {source.Id} требует {bytes} байт, бюджет={DetailMapBudget}.");
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: освобождение карт"))
            while(DetailMapBytes+bytes>DetailMapBudget)
            {
                int oldest=detailLru.First.Value;var old=detailMaps[oldest];detailLru.RemoveFirst();detailMaps.Remove(oldest);
                DetailMapBytes-=(long)old.Texture.width*old.Texture.height*old.Texture.volumeDepth*4;LightTextureBudget.Release(old.Texture);
                DetailMapEvictions++;
            }
            RenderTexture texture;
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: выделение карты"))
                texture=Target(angles,rows,GraphicsFormat.R32_SFloat,"Подробный свет: карта "+source.Id,source.Samples.Length);
            compute.SetTexture(buildKernel,"_MapOut",texture);
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: отправка построения карты"))
                compute.Dispatch(buildKernel,(angles+63)/64,source.Samples.Length,1);
            compute.SetTexture(buildKernel,"_MapOut",map);
            entry=new DetailMap{Texture=texture,Node=detailLru.AddLast(index)};detailMaps.Add(index,entry);DetailMapBytes+=bytes;DetailMapBuilds++;
            return texture;
        }
        // operation: add, remove, subtract masked source, add unoccluded transient.
        public void DrawDetail(int index,RenderTexture target,Rect world,int operation=0,Texture mask=null,Rect? clip=null)
        {
            EnsureBuilt();if(index<0 || index>=sources.Count)throw new ArgumentOutOfRangeException(nameof(index));
            var source=sources.All[index];var pixels=DetailClip(source,target,world,clip);
            if(pixels.width<=0 || pixels.height<=0)return;
            var prefix=DetailMapFor(index);
            DispatchDetail(source,prefix,samples,offsets[index],target,world,operation,mask,clip,pixelClip:pixels);
        }
        public void DrawDetailTransient(LevelLightSource source,RenderTexture front,RenderTexture back,Rect world,Texture mask)
        {
            using var timing=Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: вспышка");
            EnsureBuilt();
            if(source.Samples.Length>DirectLight.MaximumSamples || source.Reach>maximumRadius)
                throw new ArgumentException("Подробная вспышка вне резерва: "+source.Id);
            Configure(source,null,0);
            compute.SetTexture(buildKernel,"_MapOut",map);
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: отправка transient карты")) compute.Dispatch(buildKernel,(Angles(source)+63)/64,source.Samples.Length,1);
            DispatchDetail(source,map,null,0,front,world,0,mask,null,back);TransientBuilds++;
        }
        public void BuildDetailTransient(LevelLightSource source,RenderTexture target,Rect world)
        {
            using var timing=Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: динамическое поле");
            EnsureBuilt();
            if(source.Samples.Length>DirectLight.MaximumSamples || source.Reach>maximumRadius || source.Reach<OuterPitch)
                throw new ArgumentException("Подробный динамический свет вне резерва: "+source.Id);
            Configure(source,null,0);
            compute.SetTexture(buildKernel,"_MapOut",map);
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: отправка transient карты")) compute.Dispatch(buildKernel,(Angles(source)+63)/64,source.Samples.Length,1);
            var previous=RenderTexture.active;try{RenderTexture.active=target;GL.Clear(false,true,Color.clear);}finally{RenderTexture.active=previous;}
            DispatchDetail(source,map,null,0,target,world,0,null,null);TransientBuilds++;
        }
        private RectInt DetailClip(LevelLightSource source,RenderTexture target,Rect world,Rect? limit)
        {
            float sx=target.width/world.width,sy=target.height/world.height;
            var s=source.Texels;var bounds=new Rect(scene.WorldRect.x+s.x*scene.Texel,scene.WorldRect.y+s.y*scene.Texel,s.width*scene.Texel,s.height*scene.Texel);
            if(limit.HasValue){var r=limit.Value;bounds=Rect.MinMaxRect(Mathf.Max(bounds.xMin,r.xMin),Mathf.Max(bounds.yMin,r.yMin),Mathf.Min(bounds.xMax,r.xMax),Mathf.Min(bounds.yMax,r.yMax));}
            int x0=Mathf.Clamp(Mathf.FloorToInt((bounds.xMin-world.xMin)*sx),0,target.width),y0=Mathf.Clamp(Mathf.FloorToInt((bounds.yMin-world.yMin)*sy),0,target.height);
            int x1=Mathf.Clamp(Mathf.CeilToInt((bounds.xMax-world.xMin)*sx),0,target.width),y1=Mathf.Clamp(Mathf.CeilToInt((bounds.yMax-world.yMin)*sy),0,target.height);
            return new RectInt(x0,y0,Math.Max(0,x1-x0),Math.Max(0,y1-y0));
        }
        private void DispatchDetail(LevelLightSource source,Texture prefix,ComputeBuffer points,int offset,RenderTexture target,Rect world,int operation,Texture mask,Rect? limit,RenderTexture flashBack=null,RectInt? pixelClip=null)
        {
            using var timing=Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: вклад источника");
            var pixels=pixelClip??DetailClip(source,target,world,limit);
            if(pixels.width<=0 || pixels.height<=0)return;
            int x0=pixels.xMin,y0=pixels.yMin,x1=pixels.xMax,y1=pixels.yMax;
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: параметры вклада")) Configure(source,points,offset);
            int kernel=flashBack==null?detailKernel:detailFlashKernel;
            compute.SetTexture(kernel,"_Scene",scene.Texture);compute.SetBuffer(kernel,"_Samples",points??samples);compute.SetBuffer(kernel,"_MarchDistances",marchDistances);
            compute.SetTexture(kernel,"_Map",prefix);compute.SetTexture(kernel,"_DetailOut",target);compute.SetTexture(kernel,"_DetailMask",mask??Texture2D.blackTexture);
            if(flashBack!=null)compute.SetTexture(kernel,"_DetailBack",flashBack);
            compute.SetInts("_DetailSize",target.width,target.height);compute.SetInts("_DetailClip",x0,y0,x1,y1);
            compute.SetVector("_DetailRect",new Vector4(world.x,world.y,world.width,world.height));compute.SetInt("_DetailMode",operation);
            long submitted=System.Diagnostics.Stopwatch.GetTimestamp();
            using(Remains.Diagnostics.FrameHitchLog.Section("Подробный свет: отправка вклада")) compute.Dispatch(kernel,(x1-x0+7)/8,(y1-y0+7)/8,1);
            double submissionMs=(System.Diagnostics.Stopwatch.GetTimestamp()-submitted)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            // Record only blocking submissions; normal frames allocate no diagnostic strings.
            // This is elapsed CPU time, not GPU execution time or attribution to this kernel.
            if(submissionMs>=Remains.Diagnostics.FrameHitchLog.SlowMilliseconds)
                Remains.Diagnostics.FrameHitchLog.Note($"Отправка света {source.Id}: {submissionMs:F1}мс; kernel={kernel}, mode={operation}, samples={source.Samples.Length}, target={target.width}x{target.height}, clip={x0},{y0}..{x1},{y1}, pixels={(long)(x1-x0)*(y1-y0)}, angles={Angles(source)}, rows={Rows(source)}, maps={detailMaps.Count}, mapBytes={DetailMapBytes}, transient={points==null}. Это время CPU-вызова, не GPU-тайминг.");
            DetailDraws++;
        }
    }
}
