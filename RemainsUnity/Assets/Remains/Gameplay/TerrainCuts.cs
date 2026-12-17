using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // Resolve only the runs that contain a removed cell. Door updates reuse the resulting prefix.
    internal sealed class TerrainCuts
    {
        readonly RoomSurfaceIndex original;
        readonly TerrainDurability terrain;
        HashSet<Vector2Int> holes=new();
        public RoomSurfaceIndex Kept {get;private set;}
        public readonly List<RoomSurface> Pieces=new();

        public TerrainCuts(RoomSurfaceIndex index,TerrainDurability terrain)
        {original=Kept=index;this.terrain=terrain;}

        public bool Refresh(IReadOnlyList<WallBlockState> blocks,string level,List<Rect> broken=null)
        {
            var next=new HashSet<Vector2Int>();
            if(blocks!=null)foreach(var b in blocks)
                if(b.level==level && b.Destroyed && TerrainDurability.Position(b,out var point))next.Add(point);
            if(holes.SetEquals(next))return false;
            float cell=terrain.Cell;
            var removed=new HashSet<int>();
            var indices=new List<int>();
            foreach(var p in next)
            {
                var material=terrain.Material(p.x,p.y);
                indices.Clear();
                original.Collect(new Rect((p.x+.5f)*cell,p.y*cell+.01f,.001f,.001f),indices);
                int i=indices.FindIndex(index=>original.Source[index].texture==material?.Id && !original.Source[index].oneWay);
                if(material==null || i<0)throw new InvalidOperationException($"Нет исходной стены {level} в {p}.");
                removed.Add(indices[i]);
                if(broken!=null && !holes.Contains(p))broken.Add(terrain.Bounds(p));
            }
            Pieces.Clear();
            var ordered=new List<int>(removed);
            ordered.Sort();
            foreach(int index in ordered)
            {
                var run=original.Source[index];
                int x=Mathf.RoundToInt(run.x/cell),end=x+Mathf.RoundToInt(run.width/cell),y=Mathf.RoundToInt(run.y/cell);
                while(x<end)
                {
                    if(next.Contains(new Vector2Int(x,y))){x++;continue;}
                    int start=x++;
                    while(x<end && !next.Contains(new Vector2Int(x,y)))x++;
                    Pieces.Add(new RoomSurface {x=start*cell,y=run.y,width=(x-start)*cell,height=run.height,
                        texture=run.texture,movementSound=run.movementSound,shotsPassThrough=run.shotsPassThrough});
                }
            }
            Kept=original.Without(removed);
            holes=next;
            return true;
        }
    }
}
