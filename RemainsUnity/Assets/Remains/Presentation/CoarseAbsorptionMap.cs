using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    // CPU mirror of the coarse scene's RHalf base plus rectangular door Max blending.
    // The immutable base is the same FloatToHalf upload as LevelLightScene. Bounds are
    // indexed once and maintained by changed IDs; opacity/blocking is always read live by ID.
    public sealed class CoarseAbsorptionMap : IDisposable
    {
        private const int BucketSize=8;
        private readonly LevelLightScene scene;
        private readonly ushort[] baseTexels;
        private readonly Dictionary<int,HashSet<string>> buckets=new();
        private readonly Dictionary<string,Rect> indexedBounds=new(StringComparer.Ordinal);
        private readonly HashSet<string> candidates=new(StringComparer.Ordinal);
        private readonly int columns;
        private long indexedRevision,estimatedIndexBytes,memberships;
        public long CpuBytes=>baseTexels.LongLength*2+estimatedIndexBytes;
        // Managed dictionary/list/hash-set overhead is an estimate, unlike the exact base payload.
        public long EstimatedIndexBytes=>estimatedIndexBytes;
        public int IndexRebuilds {get;private set;}
        public int LastQueriedDoors {get;private set;}
        public int LastPatchedTexels {get;private set;}
        public CoarseAbsorptionMap(LevelLightScene scene,float[] baseAbsorption)
        {
            this.scene=scene??throw new ArgumentNullException(nameof(scene));
            if(baseAbsorption==null || baseAbsorption.Length!=scene.Width*scene.Height)
                throw new ArgumentException("CPU-поглощение: размер базы не совпадает с coarse-сценой.");
            baseTexels=new ushort[baseAbsorption.Length];
            for(int i=0;i<baseTexels.Length;i++)baseTexels[i]=Mathf.FloatToHalf(baseAbsorption[i]);
            columns=(scene.Width+BucketSize-1)/BucketSize;
            foreach(var door in scene.Doors.Values){indexedBounds.Add(door.Id,door.Bounds);Membership(door.Id,door.Bounds,true);}
            indexedRevision=scene.DoorSetRevision;IndexRebuilds=1;AccountIndex();
        }
        public void Patch(float[] absorption,RectInt region)
        {
            if(absorption==null || absorption.Length!=baseTexels.Length || region.width<=0 || region.height<=0 ||
                region.xMin<0 || region.yMin<0 || region.xMax>scene.Width || region.yMax>scene.Height)
                throw new ArgumentException("CPU-поглощение: неверная область или массив участка "+region);
            EnsureIndex();candidates.Clear();
            for(int by=region.yMin/BucketSize;by<=(region.yMax-1)/BucketSize;by++)
                for(int bx=region.xMin/BucketSize;bx<=(region.xMax-1)/BucketSize;bx++)
                    if(buckets.TryGetValue(by*columns+bx,out var ids))foreach(string id in ids)candidates.Add(id);
            LastQueriedDoors=candidates.Count;LastPatchedTexels=region.width*region.height;
            // Raw RHalf first; transform only after every overlapping rectangle has blended.
            for(int y=region.yMin;y<region.yMax;y++)for(int x=region.xMin;x<region.xMax;x++)
                absorption[y*scene.Width+x]=Mathf.HalfToFloat(baseTexels[y*scene.Width+x]);
            foreach(string id in candidates)
            {
                var cut=scene.Doors[id];
                if(!cut.Cut)continue;
                var rect=scene.CutRegion(cut,region);
                for(int y=rect.yMin;y<rect.yMax;y++)
                for(int x=rect.xMin;x<rect.xMax;x++)absorption[y*scene.Width+x]=0;
            }
            foreach(string id in candidates)
            {
                var door=scene.Doors[id];if(!door.Blocks)continue;
                var covered=scene.Texels(door.Bounds);
                int left=Math.Max(region.xMin,covered.xMin),right=Math.Min(region.xMax,covered.xMax);
                int bottom=Math.Max(region.yMin,covered.yMin),top=Math.Min(region.yMax,covered.yMax);
                if(left>=right || bottom>=top)continue;
                float value=LightRules.DoorRHalfAbsorption(door.Opacity,
                    Math.Min(door.Bounds.width,door.Bounds.height)/scene.Texel);
                for(int y=bottom;y<top;y++)for(int x=left;x<right;x++)
                {int i=y*scene.Width+x;absorption[i]=Mathf.Max(absorption[i],value);}
            }
            for(int y=region.yMin;y<region.yMax;y++)for(int x=region.xMin;x<region.xMax;x++)
            {int i=y*scene.Width+x;absorption[i]=GridLightTexture.TransformAbsorption(absorption[i],1);}
        }
        // SetDoors may report an ID twice for a moved door (old and new rectangle).
        // Validate the complete local delta before mutating the index; missing events must not
        // turn into an implicit full-level rebuild or a stale doorway.
        public void DoorsChanged(IReadOnlyList<string> changedIds)
        {
            if(changedIds==null)throw new ArgumentNullException(nameof(changedIds));
            if(indexedRevision==scene.DoorSetRevision)return;
            candidates.Clear();long changes=0;
            foreach(string id in changedIds)
            {
                if(string.IsNullOrEmpty(id))throw new ArgumentException("CPU-поглощение: пустой ID изменения двери.");
                if(!candidates.Add(id))continue;
                bool known=indexedBounds.TryGetValue(id,out var previous),exists=scene.Doors.TryGetValue(id,out var current);
                if(known!=exists || (known && previous!=current.Bounds))changes++;
            }
            if(scene.DoorSetRevision-indexedRevision!=changes)
                throw new InvalidOperationException($"CPU-поглощение: неполное уведомление дверей, revision={indexedRevision}->{scene.DoorSetRevision}, изменений bounds={changes}, ID={changedIds.Count}.");
            foreach(string id in candidates)
            {
                bool known=indexedBounds.TryGetValue(id,out var previous),exists=scene.Doors.TryGetValue(id,out var current);
                if(known && exists && previous==current.Bounds)continue;
                if(known){Membership(id,previous,false);indexedBounds.Remove(id);}
                if(exists){indexedBounds.Add(id,current.Bounds);Membership(id,current.Bounds,true);}
            }
            indexedRevision=scene.DoorSetRevision;AccountIndex();
        }
        private void EnsureIndex()
        {
            if(indexedRevision!=scene.DoorSetRevision)
                throw new InvalidOperationException($"CPU-поглощение: пропущен DoorsChanged, revision={indexedRevision}->{scene.DoorSetRevision}.");
        }
        private void Membership(string id,Rect bounds,bool add)
        {
            var r=scene.Texels(bounds);if(r.width<=0 || r.height<=0)return;
            for(int by=r.yMin/BucketSize;by<=(r.yMax-1)/BucketSize;by++)
                for(int bx=r.xMin/BucketSize;bx<=(r.xMax-1)/BucketSize;bx++)
                {
                    int key=by*columns+bx;
                    if(add)
                    {
                        if(!buckets.TryGetValue(key,out var ids))buckets.Add(key,ids=new HashSet<string>(StringComparer.Ordinal));
                        if(ids.Add(id))memberships++;
                    }
                    else if(buckets.TryGetValue(key,out var ids))
                    {
                        if(ids.Remove(id))memberships--;
                        if(ids.Count==0)buckets.Remove(key);
                    }
                }
        }
        private void AccountIndex()
        {
            // Conservative high-water estimate of managed slots/sets and retained scratch capacity.
            // No enumeration: accounting is proportional to the changed memberships too.
            estimatedIndexBytes=Math.Max(estimatedIndexBytes,256L+buckets.Count*160L+memberships*48L+indexedBounds.Count*112L);
        }
        public void Dispose(){buckets.Clear();indexedBounds.Clear();candidates.Clear();estimatedIndexBytes=0;}
    }
}
