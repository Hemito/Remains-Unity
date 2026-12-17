using System.Collections.Generic;

namespace Remains.Domain
{
    // One slot per live support in source order. A slot only changes buckets on a cell crossing.
    internal sealed class BodyTopIndex
    {
        private readonly Dictionary<(int x,int y),List<int>> cells=new();
        private readonly Stack<List<int>> pool=new();
        private readonly List<(int left,int right,int bottom,int top)> ranges=new();
        internal readonly List<RoomSurface> Surfaces=new();

        internal void Place(int slot,RoomSurface surface)
        {
            var range=(RoomSurfaceIndex.Cell(surface.x),RoomSurfaceIndex.Cell(surface.x+surface.width),
                RoomSurfaceIndex.Cell(surface.y),RoomSurfaceIndex.Cell(surface.y+surface.height));
            if(slot<ranges.Count)
            {
                if(ranges[slot]==range)return;
                Change(slot,false);
                ranges[slot]=range;
            }
            else ranges.Add(range);
            Change(slot,true);
        }

        internal void Trim(int count)
        {
            if(count==ranges.Count)return;
            for(int i=ranges.Count-1;i>=count;i--)Change(i,false);
            ranges.RemoveRange(count,ranges.Count-count);
            Surfaces.RemoveRange(count,Surfaces.Count-count);
        }

        private void Change(int slot,bool add)
        {
            var range=ranges[slot];
            for(int x=range.left;x<=range.right;x++)
            for(int y=range.bottom;y<=range.top;y++)
            {
                if(!cells.TryGetValue((x,y),out var bucket))
                    cells.Add((x,y),bucket=pool.Count>0?pool.Pop():new List<int>());
                int pos=bucket.BinarySearch(slot);
                if(add)bucket.Insert(~pos,slot);
                else
                {
                    bucket.RemoveAt(pos);
                    if(bucket.Count==0){cells.Remove((x,y));pool.Push(bucket);}
                }
            }
        }

        // Merge buckets in source order without duplicate visits to wide bodies or shared query scratch.
        internal int Next(int previous,int left,int right,int bottom,int top)
        {
            int best=Surfaces.Count;
            for(int x=left;x<=right;x++)
            for(int y=bottom;y<=top;y++)
                if(cells.TryGetValue((x,y),out var bucket))
                {
                    int pos=bucket.BinarySearch(previous+1);
                    if(pos>=0)return previous+1;
                    pos=~pos;
                    if(pos<bucket.Count && bucket[pos]<best)best=bucket[pos];
                }
            return best;
        }
    }
}
