using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Remains.Presentation
{
    // Bounded max-path fill on a coarse world grid, reconstructed once into a world-aligned fine texture.
    // A camera only samples Texture. Events update local coarse regions and their fine support; no camera work.
    public sealed class LevelGridFill : IDisposable
    {
        private const int Divisor=2,TileSize=128;
        public const int PreparedFineTexelBudget=256*1024;
        private readonly LevelLightScene fine;
        private readonly LevelLightSources liveSources;
        private readonly HashSet<int> changedSources=new();
        private readonly List<RectInt> changedGeometry=new();
        private readonly Queue<RectInt> coarseWork=new(),fineWork=new();
        private readonly List<RectInt> fastSourceRegions=new(),fastFineRegions=new();
        private readonly List<int> nearbySources=new();
        private readonly Dictionary<string,GridLightSeed[]> seedsBySource;
        private readonly GridFillReconstruction reconstruction;
        private GridLightTexture gridTexture;
        private CoarseAbsorptionMap absorptionMap;
        private long sourceArrayBytes;
        private bool built,disposed,diagnosticsPending;
        private bool localPipelinePrepared;
        public double InitialLocalWarmupMs {get;private set;}
        public LevelLightScene CoarseScene {get;private set;}
        public LevelLightSources Sources {get;private set;}
        public GridLightField Field {get;private set;}
        public GridLightSeeds SeedIndex {get;private set;}
        public float[] Absorption {get;private set;}
        public RenderTexture Texture=>reconstruction.Texture;
        public Texture CoarseTexture=>gridTexture?.Texture;
        public Rect WorldRect=>fine.WorldRect;
        public long Revision {get;private set;}
        public long LastGridCells {get;private set;}
        public int LastReconstructedTiles {get;private set;}
        public RectInt LastChangedRect {get;private set;}
        public RectInt LastReconstructedRect {get;private set;}
        public int FastSourceUpdates {get;private set;}
        public int LastFastSourceCount {get;private set;}
        public long LastFastFineTexels {get;private set;}
        public int LastStepCoarseUpdates {get;private set;}
        public int LastStepReconstructionCommands {get;private set;}
        public long LastStepFineTexels {get;private set;}
        public bool HasWork=>!disposed && (changedSources.Count>0 || changedGeometry.Count>0 || coarseWork.Count>0 || fineWork.Count>0);
        public long GpuBytes=>disposed?0:CoarseScene.Bytes+(gridTexture?.Bytes??0)+(long)fine.Width*fine.Height*8;
        public long CpuBytes=>disposed?0:Field.AllocatedBytes+Absorption.LongLength*4+(absorptionMap?.CpuBytes??0)+sourceArrayBytes+seedsBySource.Values.Sum(s=>s.LongLength*20);

        public LevelGridFill(LevelLightScene scene,LevelLightSources sources)
        {
            fine=scene??throw new ArgumentNullException(nameof(scene));liveSources=sources??throw new ArgumentNullException(nameof(sources));
            if(fine.Resolution<2 || fine.Resolution%Divisor!=0)
                throw new ArgumentException($"Заполнение уровня: разрешение fine={fine.Resolution}/м нельзя разделить на{Divisor}; область={fine.WorldRect}, размер={fine.Width}×{fine.Height}.");
            try
            {
                int width=(fine.Width+Divisor-1)/Divisor,height=(fine.Height+Divisor-1)/Divisor;
                var all=new RectInt(0,0,width,height);
                var baseAbsorption=GridLightTexture.ReadAbsorption(fine,Divisor,all,true);
                var walls=new float[width,height];
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)walls[x,y]=baseAbsorption[y*width+x];
                CoarseScene=new LevelLightScene(walls,fine.WorldRect.position,fine.Resolution/Divisor,Array.Empty<LevelLightScene.ObjectSprite>());
                CoarseScene.SetDoors(fine.Doors.Values.ToArray(),null);
                absorptionMap=new CoarseAbsorptionMap(CoarseScene,baseAbsorption);
                Absorption=new float[width*height];absorptionMap.Patch(Absorption,all);
                var clones=new List<LevelLightSource>(sources.Count);
                foreach(var source in sources.All)
                {
                    var samples=(Vector4[])source.Samples.Clone();sourceArrayBytes+=samples.LongLength*16;
                    int x=source.Texels.xMin/Divisor,y=source.Texels.yMin/Divisor;
                    var rect=new RectInt(x,y,(source.Texels.xMax+Divisor-1)/Divisor-x,(source.Texels.yMax+Divisor-1)/Divisor-y);
                    clones.Add(new LevelLightSource(source.Id,source.Kind,samples,source.Radiance,source.Width,source.Reach,source.Bounds,rect,true));
                }
                Sources=new LevelLightSources(clones,width,height);
                // Disabled lamps need authored seed positions too, for their later activation.
                var placement=GridLightPlacement.Build(CoarseScene,Sources.All,Absorption,1);seedsBySource=placement.BySource;
                SeedIndex=new GridLightSeeds(width,seedsBySource);
                for(int i=0;i<clones.Count;i++){clones[i].Enabled=liveSources.All[i].Enabled;SeedIndex.SetEnabled(clones[i].Id,clones[i].Enabled);}
                Field=new GridLightField(width,height,CoarseScene.Texel,Absorption);
                reconstruction=new GridFillReconstruction(fine.Width,fine.Height,GraphicsFormat.R16G16B16A16_SFloat);
            }
            catch{Dispose();throw;}
        }
        private GridLightSeeds zones;
        internal int ZoneCount {get;private set;}
        internal void SetZones(Dictionary<string,GridLightSeed[]> data)
        {
            if(built || zones!=null)throw new InvalidOperationException("Цветные зоны задаются один раз при подготовке уровня.");
            zones=new GridLightSeeds(Field.Width,data);
            ZoneCount=data.Count;
            sourceArrayBytes+=data.Values.Sum(s=>s.LongLength*20);
        }
        private readonly List<(RectInt sky,Color light)> outdoor=new();
        internal void AddSky(RectInt sky,Color light)
        {
            if(built)throw new InvalidOperationException("Свет неба задаётся при подготовке уровня.");
            outdoor.Add((sky,light));
        }
        private List<GridLightSeed> QuerySeeds(RectInt area)
        {
            var seeds=SeedIndex.Query(area);
            // Keep the masks immutable. Door updates only revisit the affected buckets.
            if(zones!=null)
                foreach(var seed in zones.Query(area))
                {
                    float absorption=Absorption[seed.Index];
                    if(absorption<GridLightField.OpaqueThreshold)
                        seeds.Add(new GridLightSeed(seed.Index,seed.Radiance*(1-absorption)));
                }
            foreach(var (sky,light) in outdoor)
                if(area.Overlaps(sky))SkyLight.Emit(sky,area,light,Field.Width,Absorption,seeds);
            return seeds;
        }
        public IEnumerator BuildAllSteps()
        {
            EnsureAlive();built=false;ResetMetrics();
            ApplyPending();coarseWork.Clear();fineWork.Clear();
            Field.Solve(QuerySeeds(new RectInt(0,0,Field.Width,Field.Height)));
            long solvedCells=Field.RecomputedCells;
            if(gridTexture==null)gridTexture=new GridLightTexture(Field);else gridTexture.Update(Field,new RectInt(0,0,Field.Width,Field.Height));
            PrepareLocalPipeline();
            LastGridCells=solvedCells;LastChangedRect=new RectInt(0,0,Field.Width,Field.Height);
            BeginDiagnostics();EnqueueTiles(new RectInt(0,0,fine.Width,fine.Height));yield return null;
            while(fineWork.Count>0){Reconstruct(fineWork.Dequeue());yield return null;}
            built=true;FinishDiagnostics();Revision++;
        }
        public void BuildAll()
        {var steps=BuildAllSteps();try{while(steps.MoveNext()){}}finally{(steps as IDisposable)?.Dispose();}}
        private void PrepareLocalPipeline()
        {
            if(localPipelinePrepared || CoarseScene.Doors.Count==0)return;
            // Move first-use local-solver/upload work into explicit level preparation.
            // Same geometry and seeds: the published solution remains identical.
            foreach(var door in CoarseScene.Doors.Values)
            {
                var dirty=CoarseScene.Texels(door.Bounds);
                if(dirty.width==0 || dirty.height==0)continue;
                var affected=Field.AffectedRegion(dirty);
                if((long)affected.width*affected.height>32768)continue;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var updated=Field.Update(QuerySeeds(affected),dirty);gridTexture.Update(Field,updated);
                InitialLocalWarmupMs=clock.Elapsed.TotalMilliseconds;localPipelinePrepared=true;break;
            }
        }
        // Enabled has already changed in the live catalog; repeated events collapse to its latest state.
        public void SourceChanged(int index)
        {
            EnsureAlive();if(index<0 || index>=liveSources.Count)throw new ArgumentOutOfRangeException(nameof(index));
            if(!HasWork)ResetMetrics();changedSources.Add(index);
        }
        // Fine scene already contains the new door snapshot. IDs supply diagnostics; only rectangles queue work.
        public void OccludersChanged(IReadOnlyList<string> ids,IReadOnlyList<RectInt> rectangles)
        {
            EnsureAlive();if(ids==null || rectangles==null || ids.Count!=rectangles.Count)throw new ArgumentException("Заполнение уровня: нет согласованных ID/областей геометрии.");
            if(!HasWork)ResetMetrics();
            foreach(var r in rectangles)if(r.width>0 && r.height>0)changedGeometry.Add(r);
        }
        // A small source-only event may complete before publishing its changed sprite. Preflight uses exactly
        // the same seed regions and reconstruction support as Step; refusal leaves all pending work intact.
        public bool CanCompleteSourceChanges(int maximumSources,int maximumFineTexels)
            =>PrepareSourceChanges(maximumSources,maximumFineTexels,out _,out _);
        public bool TryCompleteSourceChanges(int maximumSources,int maximumFineTexels)
        {
            if(!PrepareSourceChanges(maximumSources,maximumFineTexels,out int sourceCount,out long fineTexels))return false;
            if(changedSources.Count==0)return true;
            ResetMetrics();BeginDiagnostics();ApplyPending();
            int localRegions=coarseWork.Count; // At most maximumSources, already preflighted above.
            for(int region=0;region<localRegions;region++)
            {
                var dirty=coarseWork.Dequeue();var affected=Field.Update(QuerySeeds(Field.AffectedRegion(dirty)),dirty);
                gridTexture.Update(Field,affected);LastGridCells+=Field.RecomputedCells;LastChangedRect=Union(LastChangedRect,affected);
            }
            // All source states/coarse fields are final before any fine output dispatch. Each local region is one
            // command, instead of spending several frames draining its initial-preparation 128x128 tile queue.
            foreach(var rect in fastFineRegions)if(rect.width>0 && rect.height>0)Reconstruct(rect);
            FinishDiagnostics();Revision++;FastSourceUpdates++;
            LastFastSourceCount=sourceCount;LastFastFineTexels=fineTexels;return true;
        }
        // Changes only private planning scratch; source state, solver, texture, queues and metrics stay intact.
        private bool PrepareSourceChanges(int maximumSources,int maximumFineTexels,out int sourceCount,out long fineTexels)
        {
            EnsureAlive();
            sourceCount=0;fineTexels=0;
            if(maximumSources<=0)throw new ArgumentOutOfRangeException(nameof(maximumSources));
            if(maximumFineTexels<=0)throw new ArgumentOutOfRangeException(nameof(maximumFineTexels));
            if(!built || changedGeometry.Count>0 || coarseWork.Count>0 || fineWork.Count>0 || changedSources.Count>maximumSources)return false;
            if(changedSources.Count==0)return true;
            fastSourceRegions.Clear();fastFineRegions.Clear();
            foreach(int index in changedSources)
            {
                var source=Sources.All[index];
                if(source.Enabled==liveSources.All[index].Enabled)continue;
                sourceCount++;
                if(!SeedIndex.TryBounds(source.Id,out var dirty))continue;
                // Match QueueCoarse's local coalescing order without changing the real queue.
                int count=fastSourceRegions.Count;
                for(int i=0;i<count;i++)
                {
                    var other=fastSourceRegions[0];fastSourceRegions.RemoveAt(0);
                    if(Touches(other,dirty))dirty=Union(dirty,other);else fastSourceRegions.Add(other);
                }
                fastSourceRegions.Add(dirty);
            }
            long wholeLevelTexels=(long)fine.Width*fine.Height;
            foreach(var dirty in fastSourceRegions)
            {
                var affected=Field.AffectedRegion(dirty);var fineRect=ReconstructionRect(affected);
                long area=(long)fineRect.width*fineRect.height;
                // Do not let an oversized caller budget turn this into a full-level synchronous update.
                if(area>=wholeLevelTexels || fineTexels+area>maximumFineTexels)return false;
                fineTexels+=area;fastFineRegions.Add(fineRect);
            }
            return true;
        }
        public bool DoorWorkFits(string doorId,int maximumCoarseCells,long maximumFineTexels)
        {
            if(!built || changedGeometry.Count!=1 || changedSources.Count>0 || coarseWork.Count>0 || fineWork.Count>0)return false;
            var r=changedGeometry[0];int x=r.xMin/Divisor,y=r.yMin/Divisor;
            var coarse=new RectInt(x,y,(r.xMax+Divisor-1)/Divisor-x,(r.yMax+Divisor-1)/Divisor-y);
            if(!fine.Doors.TryGetValue(doorId,out var door))return false;
            coarse=Union(coarse,CoarseScene.Texels(door.Bounds));
            Sources.Overlapping(coarse,nearbySources);
            var world=new Rect(CoarseScene.WorldRect.x+coarse.x*CoarseScene.Texel,CoarseScene.WorldRect.y+coarse.y*CoarseScene.Texel,coarse.width*CoarseScene.Texel,coarse.height*CoarseScene.Texel);
            var seedRegion=coarse;
            foreach(int index in nearbySources)
            {
                var source=Sources.All[index];var form=source.Bounds;
                form.xMin-=CoarseScene.Texel;form.yMin-=CoarseScene.Texel;form.xMax+=CoarseScene.Texel;form.yMax+=CoarseScene.Texel;
                if(!form.Overlaps(world))continue;
                // GridLightPlacement restricts every new seed to form +/- one coarse cell.
                seedRegion=Union(seedRegion,CoarseScene.Texels(form));
                if(SeedIndex.TryBounds(source.Id,out var old))seedRegion=Union(seedRegion,old);
            }
            var affected=Field.AffectedRegion(seedRegion);if((long)affected.width*affected.height>maximumCoarseCells)return false;
            var fineRect=ReconstructionRect(affected);
            long width=((fineRect.xMax+TileSize-1)/TileSize-fineRect.xMin/TileSize)*(long)TileSize;
            long height=((fineRect.yMax+TileSize-1)/TileSize-fineRect.yMin/TileSize)*(long)TileSize;
            return width*height<=maximumFineTexels;
        }
        // Finish only reconstruction already backed by a complete coarse solution. No solver work,
        // no whole-level update: one bounded region dispatch replaces queued small tile dispatches.
        public bool TryCompletePreparedReconstruction(long maximumFineTexels)
        {
            EnsureAlive();
            if(maximumFineTexels<=0)throw new ArgumentOutOfRangeException(nameof(maximumFineTexels));
            if(!TryPlanPreparedRegion(maximumFineTexels,true,out var region,out int count))return false;
            if(count==0)return true;
            BeginDiagnostics();Reconstruct(region);fineWork.Clear();FinishDiagnostics();Revision++;
            return true;
        }
        private bool TryPlanPreparedRegion(long maximumFineTexels,bool requireAll,out RectInt region,out int count)
        {
            region=default;count=0;
            if(!built || changedGeometry.Count>0 || changedSources.Count>0 || coarseWork.Count>0 || requireAll && fineWork.Count>64)return false;
            foreach(var tile in fineWork)
            {
                if(count==64)break;
                if(!requireAll && count>0 && !Touches(region,tile))break;
                var next=Union(region,tile);long area=(long)next.width*next.height;
                if(area>maximumFineTexels || area>=(long)fine.Width*fine.Height)
                {if(requireAll || count==0)return false;break;}
                region=next;count++;
            }
            return !requireAll || count==fineWork.Count;
        }
        public bool Step(int budget)=>Step(budget,true);
        public bool Step(int budget,bool commitPreparedRegions)
        {
            EnsureAlive();if(!built)throw new InvalidOperationException("Заполнение уровня: шаг до начальной сборки.");
            if(budget<=0)throw new ArgumentOutOfRangeException(nameof(budget));
            LastStepCoarseUpdates=LastStepReconstructionCommands=0;LastStepFineTexels=0;
            if(!HasWork)return false;
            BeginDiagnostics();ApplyPending();
            long fineRemaining=PreparedFineTexelBudget;
            while(budget>0 && coarseWork.Count>0)
            {
                var dirty=coarseWork.Dequeue();var affected=Field.Update(QuerySeeds(Field.AffectedRegion(dirty)),dirty);
                gridTexture.Update(Field,affected);LastGridCells+=Field.RecomputedCells;LastChangedRect=Union(LastChangedRect,affected);
                LastStepCoarseUpdates++;
                var output=ReconstructionRect(affected);long area=(long)output.width*output.height;
                // An intermediate region stays behind HasWork. Later overlapping coarse updates
                // rewrite their entire reconstruction support before the frame can be published.
                if(commitPreparedRegions && area>0 && area<=fineRemaining && area<(long)fine.Width*fine.Height)
                    CommitStepRegion(output,ref fineRemaining);
                else EnqueueTiles(output);
                budget--;
            }
            if(coarseWork.Count==0)while(budget>0 && fineWork.Count>0)
            {
                if(commitPreparedRegions && fineRemaining<=0)break;
                if(commitPreparedRegions && TryPlanPreparedRegion(fineRemaining,false,out var region,out int count) && count>0)
                {
                    CommitStepRegion(region,ref fineRemaining);
                    for(int i=0;i<count;i++)fineWork.Dequeue();
                }
                else
                {
                    var tile=fineWork.Peek();long area=(long)tile.width*tile.height;
                    if(commitPreparedRegions && area>fineRemaining)break;
                    fineWork.Dequeue();CommitStepRegion(tile,ref fineRemaining);
                }
                budget--;
            }
            if(!HasWork){FinishDiagnostics();Revision++;}
            return HasWork;
        }
        private void CommitStepRegion(RectInt region,ref long remaining)
        {
            Reconstruct(region);long area=(long)region.width*region.height;remaining-=area;
            LastStepFineTexels+=area;LastStepReconstructionCommands++;
        }
        private void ApplyPending()
        {
            if(changedGeometry.Count>0)
            {
                var boundsChangedIds=new List<string>();var coarseRects=CoarseScene.SetDoors(fine.Doors.Values.ToArray(),null,boundsChangedIds);
                absorptionMap.DoorsChanged(boundsChangedIds);
                // Include both old/new caller rectangles when a known door moved or was removed.
                foreach(var fineRect in changedGeometry)
                {
                    int x=fineRect.xMin/Divisor,y=fineRect.yMin/Divisor;
                    var coarseRect=new RectInt(x,y,(fineRect.xMax+Divisor-1)/Divisor-x,(fineRect.yMax+Divisor-1)/Divisor-y);
                    if(!coarseRects.Contains(coarseRect))coarseRects.Add(coarseRect);
                }
                foreach(var dirty in coarseRects)
                {
                    absorptionMap.Patch(Absorption,dirty);
                    // A closed door may cover a seed. Re-place only emitting forms touching the changed patch.
                    Sources.Overlapping(dirty,nearbySources);
                    var dirtyWorld=new Rect(CoarseScene.WorldRect.x+dirty.x*CoarseScene.Texel,CoarseScene.WorldRect.y+dirty.y*CoarseScene.Texel,dirty.width*CoarseScene.Texel,dirty.height*CoarseScene.Texel);
                    foreach(int index in nearbySources)
                    {
                        var source=Sources.All[index];var form=source.Bounds;form.xMin-=CoarseScene.Texel;form.yMin-=CoarseScene.Texel;form.xMax+=CoarseScene.Texel;form.yMax+=CoarseScene.Texel;
                        if(!form.Overlaps(dirtyWorld))continue;
                        bool enabled=source.Enabled;source.Enabled=true;GridLightPlacement.Result placement;
                        try{placement=GridLightPlacement.Build(CoarseScene,new[]{source},Absorption,1);}finally{source.Enabled=enabled;}
                        if(SeedIndex.TryBounds(source.Id,out var previous))QueueCoarse(previous);
                        SeedIndex.Replace(source.Id,placement.BySource[source.Id]);
                        if(SeedIndex.TryBounds(source.Id,out var current))QueueCoarse(current);
                    }
                    QueueCoarse(dirty);
                }
                changedGeometry.Clear();
            }
            foreach(int index in changedSources)
            {
                var source=Sources.All[index];bool enabled=liveSources.All[index].Enabled;
                if(source.Enabled==enabled)continue;
                source.Enabled=enabled;SeedIndex.SetEnabled(source.Id,enabled);
                if(SeedIndex.TryBounds(source.Id,out var bounds))QueueCoarse(bounds);
                // Missing placements were diagnosed by GridLightPlacement, and never inject a replacement light.
            }
            changedSources.Clear();
        }
        private void EnqueueTiles(RectInt r)
        {
            for(int y=r.yMin;y<r.yMax;y+=TileSize)for(int x=r.xMin;x<r.xMax;x+=TileSize)
                fineWork.Enqueue(new RectInt(x,y,Math.Min(TileSize,r.xMax-x),Math.Min(TileSize,r.yMax-y)));
        }
        private void QueueCoarse(RectInt r)
        {
            if(r.width<=0 || r.height<=0)return;
            // Coalesce only touching local commands; distant events remain independent work items.
            int count=coarseWork.Count;
            for(int i=0;i<count;i++)
            {
                var other=coarseWork.Dequeue();
                if(Touches(other,r))r=Union(r,other);
                else coarseWork.Enqueue(other);
            }
            coarseWork.Enqueue(r);
        }
        private void Reconstruct(RectInt rect)
        {
            reconstruction.BuildRegion(gridTexture.Texture,CoarseScene.Texture,CoarseScene.WorldRect,fine.Texture,fine.WorldRect,fine.WorldRect,rect);
            LastReconstructedTiles++;LastReconstructedRect=Union(LastReconstructedRect,rect);
        }
        private RectInt ReconstructionRect(RectInt affected)
        {
            float t=CoarseScene.Texel;
            var world=new Rect(CoarseScene.WorldRect.x+affected.x*t-.6f,CoarseScene.WorldRect.y+affected.y*t-.6f,affected.width*t+1.2f,affected.height*t+1.2f);
            return fine.Texels(world);
        }
        private void BeginDiagnostics(){if(diagnosticsPending)return;reconstruction.BeginDiagnostics();diagnosticsPending=true;}
        private void FinishDiagnostics(){if(!diagnosticsPending)return;reconstruction.FinishDiagnostics($"уровень {WorldRect}, revision={Revision+1}, tiles={LastReconstructedTiles}");diagnosticsPending=false;}
        private void ResetMetrics(){LastGridCells=0;LastReconstructedTiles=0;LastChangedRect=LastReconstructedRect=default;LastFastSourceCount=0;LastFastFineTexels=0;}
        private static bool Touches(RectInt a,RectInt b)=>a.xMin<=b.xMax && a.xMax>=b.xMin && a.yMin<=b.yMax && a.yMax>=b.yMin;
        private void EnsureAlive(){if(disposed)throw new ObjectDisposedException(nameof(LevelGridFill));}
        private static RectInt Union(RectInt a,RectInt b)
        {if(a.width<=0 || a.height<=0)return b;if(b.width<=0 || b.height<=0)return a;int x=Math.Min(a.xMin,b.xMin),y=Math.Min(a.yMin,b.yMin);return new RectInt(x,y,Math.Max(a.xMax,b.xMax)-x,Math.Max(a.yMax,b.yMax)-y);}
        public void Dispose()
        {
            if(disposed)return;disposed=true;reconstruction?.Dispose();gridTexture?.Dispose();absorptionMap?.Dispose();CoarseScene?.Dispose();
            coarseWork.Clear();fineWork.Clear();changedSources.Clear();changedGeometry.Clear();
            fastSourceRegions.Clear();fastFineRegions.Clear();
        }
    }
}
