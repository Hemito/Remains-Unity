using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // Keep authored order for overlapping seams and equal distances in gaps.
    public sealed class RoomWindowIndex
    {
        private readonly struct Node
        {
            public readonly Vector2 Min,Max;
            public Node(Vector2 min,Vector2 max){Min=min;Max=max;}
            public float DistanceSquared(Vector2 point)
            {
                float dx=Mathf.Max(0,Mathf.Max(Min.x-point.x,point.x-Max.x));
                float dy=Mathf.Max(0,Mathf.Max(Min.y-point.y,point.y-Max.y));
                return dx*dx+dy*dy;
            }
        }

        private readonly Node[] nodes;
        private readonly IReadOnlyList<TemplateLevelRoom> rooms;
        private readonly int width,height;
        private readonly float cell;
        private readonly Dictionary<(int,int),int> indices=new();
        public RoomWindowIndex(IReadOnlyList<TemplateLevelRoom> rooms,float cell)
        {
            if(rooms.Count==0 || !float.IsFinite(cell) || cell<=0)
                throw new ArgumentException($"Окно уровня: комнат {rooms.Count}, размер клетки {cell}.");
            this.rooms=rooms;this.cell=cell;
            nodes=new Node[2*rooms.Count-1];
            for(int i=0;i<rooms.Count;i++)
            {
                var r=rooms[i];
                if(!indices.TryAdd((r.X,r.Y),i))
                    throw new ArgumentException($"Повтор координат комнаты ({r.X},{r.Y}), индексы {indices[(r.X,r.Y)]} и {i}.");
                width=Math.Max(width,r.X+1);height=Math.Max(height,r.Y+1);
            }
            Build(0,0,rooms.Count,cell);
        }

        // Preorder. A subtree with n leaves occupies exactly 2*n-1 slots.
        private Node Build(int slot,int start,int count,float cell)
        {
            if(count==1)
            {
                var r=rooms[start];
                // Enclose rounding of offset + size. Only the exact room calculation decides ties.
                var size=new Vector2(r.Cells.width*cell,r.Cells.height*cell);
                var end=r.Offset+size;
                end.x+=Mathf.Max(1f,Mathf.Abs(end.x))*2e-7f;end.y+=Mathf.Max(1f,Mathf.Abs(end.y))*2e-7f;
                return nodes[slot]=new Node(r.Offset,end);
            }
            int half=count/2;
            var a=Build(slot+1,start,half,cell);
            var b=Build(slot+2*half,start+half,count-half,cell);
            return nodes[slot]=new Node(Vector2.Min(a.Min,b.Min),Vector2.Max(a.Max,b.Max));
        }

        private void Search(Vector2 point,int slot,int start,int count,float distance,ref int nearest,ref float best)
        {
            if(distance>best || distance==best && start>=nearest)return;
            if(count==1)
            {
                var r=rooms[start];
                float w=r.Cells.width*cell,h=r.Cells.height*cell;
                float dx=Mathf.Max(0,Mathf.Max(r.Offset.x-point.x,point.x-(r.Offset.x+w)));
                float dy=Mathf.Max(0,Mathf.Max(r.Offset.y-point.y,point.y-(r.Offset.y+h)));
                float exact=dx*dx+dy*dy;
                if(exact<best || exact==best && start<nearest){best=exact;nearest=start;}
                return;
            }
            int half=count/2,left=slot+1,right=slot+2*half;
            float a=nodes[left].DistanceSquared(point),b=nodes[right].DistanceSquared(point);
            if(a<=b)Search(point,left,start,half,a,ref nearest,ref best);
            Search(point,right,start+half,count-half,b,ref nearest,ref best);
            if(a>b)Search(point,left,start,half,a,ref nearest,ref best);
        }

        internal int Nearest(Vector2 point)
        {
            int nearest=0;
            float best=float.PositiveInfinity;
            Search(point,0,0,rooms.Count,0,ref nearest,ref best);
            return nearest;
        }

        public RectInt WindowFor(Vector2 point)
        {
            var r=rooms[Nearest(point)];
            const int size=FactoryLevelView.WindowRooms;
            int w=Math.Min(size,width),h=Math.Min(size,height);
            return new RectInt(Mathf.Clamp(r.X-size/2,0,width-w),Mathf.Clamp(r.Y-size/2,0,height-h),w,h);
        }

        public void Collect(RectInt window,List<int> result)
        {
            result.Clear();
            for(int y=window.yMin;y<window.yMax;y++)
            for(int x=window.xMin;x<window.xMax;x++)
                if(indices.TryGetValue((x,y),out int i))result.Add(i);
            result.Sort();
        }
    }
}
