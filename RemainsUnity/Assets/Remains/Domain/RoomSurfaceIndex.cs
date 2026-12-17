using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // Immutable broad phase, prepared only when authored geometry is published.
    public sealed class RoomSurfaceIndex
    {
        internal const float CellSize=4;
        internal readonly RoomSurface[] Source;
        private readonly Dictionary<(int x,int y),int[]> cells=new();
        private readonly RoomSurfaceIndex prefix;
        // Build diagnostics, not geometry state. Only the appended tail gets new spatial buckets.
        public int IndexedSurfaceCount {get;}
        public int ReusedSurfaceCount=>prefix?.Source.Length??0;
        public float MaximumSlopeGradient {get;}
        public RoomSurfaceIndex(RoomSurface[] surfaces):this(surfaces,null) {}
        // The caller owns this immutable authored prefix and appends surfaces in the same order.
        // Explicit RoomSurfaces.Prepare still replaces the entire index after in-place tool edits.
        internal RoomSurfaceIndex(RoomSurface[] surfaces,RoomSurfaceIndex prefix)
        {
            Source=surfaces??throw new ArgumentNullException(nameof(surfaces));
            if(prefix!=null && (prefix.prefix!=null || prefix.Source.Length>surfaces.Length))
                throw new InvalidOperationException("Индекс поверхностей: некорректная авторская основа составного индекса.");
            this.prefix=prefix;
            int start=prefix?.Source.Length??0;IndexedSurfaceCount=surfaces.Length-start;
            for(int i=0;i<start;i++)
                if(!ReferenceEquals(surfaces[i],prefix.Source[i]))
                    throw new InvalidOperationException($"Индекс поверхностей: нарушен неизменяемый авторский префикс, index={i}.");
            MaximumSlopeGradient=prefix?.MaximumSlopeGradient??0;
            var building=new Dictionary<(int x,int y),List<int>>();
            for(int i=start;i<surfaces.Length;i++)
            {
                var s=surfaces[i];
                if(s==null || !float.IsFinite(s.x) || !float.IsFinite(s.y) || !float.IsFinite(s.width) ||
                    !float.IsFinite(s.height) || s.width<0 || s.height<0)
                    throw new InvalidOperationException($"Некорректная поверхность индекса: index={i}.");
                if(s.slopeDirection!=0 && s.width>0) MaximumSlopeGradient=Mathf.Max(MaximumSlopeGradient,s.height/s.width);
                int left=Cell(s.x),right=Cell(s.x+s.width),bottom=Cell(s.y),top=Cell(s.y+s.height);
                for(int y=bottom;y<=top;y++) for(int x=left;x<=right;x++)
                {
                    if(!building.TryGetValue((x,y),out var bucket)) building.Add((x,y),bucket=new List<int>());
                    bucket.Add(i);
                }
            }
            foreach(var pair in building) cells.Add(pair.Key,pair.Value.ToArray());
        }
        // Compact removed runs by moving the last intact slots into holes. Only changed
        // buckets are copied. Other buckets still point at the same authored indices.
        internal RoomSurfaceIndex Without(HashSet<int> removed)
        {
            if(removed.Count==0)return this;
            var kept=new RoomSurface[Source.Length-removed.Count];
            Array.Copy(Source,kept,kept.Length);
            var swaps=new Dictionary<int,int>();
            var dirty=new HashSet<(int,int)>();
            void Touch(int index)
            {
                var s=Source[index];
                for(int y=Cell(s.y);y<=Cell(s.y+s.height);y++)
                for(int x=Cell(s.x);x<=Cell(s.x+s.width);x++)dirty.Add((x,y));
            }
            int tail=Source.Length-1;
            var ordered=new List<int>(removed);
            ordered.Sort();
            foreach(int i in ordered)
            {
                Touch(i);
                if(i>=kept.Length)continue;
                while(removed.Contains(tail))tail--;
                Touch(tail);
                kept[i]=Source[tail];swaps.Add(tail--,i);
            }
            return new RoomSurfaceIndex(kept,this,dirty,removed,swaps);
        }
        private RoomSurfaceIndex(RoomSurface[] kept,RoomSurfaceIndex original,HashSet<(int,int)> dirty,
            HashSet<int> removed,Dictionary<int,int> swaps)
        {
            Source=kept;MaximumSlopeGradient=original.MaximumSlopeGradient;
            cells=new Dictionary<(int,int),int[]>(original.cells);
            foreach(var key in dirty)
            {
                var bucket=new List<int>();
                foreach(int i in original.cells[key])
                    if(!removed.Contains(i))bucket.Add(swaps.TryGetValue(i,out int to)?to:i);
                bucket.Sort();cells[key]=bucket.ToArray();
            }
        }
        internal static int Cell(float position)=>Mathf.FloorToInt(position/CellSize);
        // A wide viewport needs one pass over its buckets, not one merge per visible surface.
        internal void Collect(Rect bounds,List<int> indices)
        {
            prefix?.Collect(bounds,indices);
            int left=Cell(bounds.xMin),right=Cell(bounds.xMax),bottom=Cell(bounds.yMin),top=Cell(bounds.yMax);
            for(int y=bottom;y<=top;y++) for(int x=left;x<=right;x++)
            {
                if(!cells.TryGetValue((x,y),out var bucket))continue;
                foreach(int i in bucket)
                {
                    var s=Source[i];
                    // Emit a spanning surface in its first overlapping bucket only.
                    if(x!=Math.Max(left,Cell(s.x)) || y!=Math.Max(bottom,Cell(s.y)))continue;
                    if(s.x<=bounds.xMax && s.x+s.width>=bounds.xMin &&
                        s.y<=bounds.yMax && s.y+s.height>=bounds.yMin)indices.Add(i);
                }
            }
        }

        // Merge the sorted buckets without mutable query buffers. The authored order
        // is preserved, duplicates disappear, and nested queries remain independent.
        internal int Next(int after,int left,int right,int bottom,int top)
        {
            int inherited=prefix!=null && after<prefix.Source.Length-1?prefix.Next(after,left,right,bottom,top):-1;
            // Every authored index precedes every appended door index. Exhaust the
            // prefix first rather than querying both cell maps for each authored hit.
            if(inherited>=0 || cells.Count==0)return inherited;
            int next=int.MaxValue;
            for(int y=bottom;y<=top;y++) for(int x=left;x<=right;x++)
            {
                if(!cells.TryGetValue((x,y),out var bucket)) continue;
                int low=0,high=bucket.Length;
                while(low<high) {int middle=(low+high)/2;if(bucket[middle]<=after) low=middle+1;else high=middle;}
                if(low<bucket.Length && bucket[low]<next) next=bucket[low];
            }
            return next==int.MaxValue?-1:next;
        }
    }
}
