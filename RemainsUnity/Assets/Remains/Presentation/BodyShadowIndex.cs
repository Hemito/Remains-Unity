using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    // One entry per drawn body. Remote smoothing and sprite changes can move the drawn bounds independently of physics.
    public sealed class BodyShadowIndex
    {
        private sealed class Entry
        {
            public PropView View;
            public WorldVisualKind Kind;
            public string Id;
            public Vector2Int Cell;
            public long Order;
        }
        private readonly Dictionary<PropView,Entry> entries=new();
        private readonly Dictionary<Vector2Int,HashSet<Entry>> cells=new();
        private readonly List<Entry> nearby=new();
        // LightScene unions mask alpha with Max. Distinct poses, sprites or opacity must never merge.
        private readonly HashSet<(int Sprite,Matrix4x4 Matrix,Vector3 Center,float Opacity)> dropped=new();
        private long sequence;
        private float largestExtent;
        private RectInt window;
        private bool valid;
        public int CandidateCount=>nearby.Count;
        private static Vector2Int Cell(Vector2 point)=>Vector2Int.FloorToInt(point/8f);

        public void Track(PropView view,WorldVisualKind kind,string id)
        {
            var bounds=view.ShadowBounds;
            largestExtent=Mathf.Max(largestExtent,Mathf.Max(bounds.extents.x,bounds.extents.y));
            var cell=Cell(bounds.center);
            if(entries.TryGetValue(view,out var entry))
            {
                if(entry.Cell==cell)return;
                Unlink(entry);
            }
            else
            {
                entry=new Entry {View=view,Kind=kind,Id=id,Order=sequence++};
                entries.Add(view,entry);
            }
            entry.Cell=cell;
            if(!cells.TryGetValue(cell,out var bucket))cells.Add(cell,bucket=new HashSet<Entry>());
            bucket.Add(entry);
            if(window.Contains(cell))valid=false;
        }

        private void Unlink(Entry entry)
        {
            var bucket=cells[entry.Cell];
            bucket.Remove(entry);
            if(bucket.Count==0)cells.Remove(entry.Cell);
            if(window.Contains(entry.Cell))valid=false;
        }
        public void Forget(PropView view)
        {
            if(!entries.Remove(view,out var entry))return;
            Unlink(entry);
            if(entries.Count==0){largestExtent=0;nearby.Clear();valid=false;}
        }

        private void Select(Rect area,float maxOffset,float maxScale)
        {
            // Centre must be within one scaled half-extent plus the projection offset of the viewport.
            float reach=Mathf.Max(maxOffset,ActorCastShadowView.WallContactOffset)+
                largestExtent*Mathf.Max(maxScale,1+ActorCastShadowView.WallContactDepth);
            var pad=Vector2.one*reach;
            var min=Cell(area.min-pad);
            var next=new RectInt(min,Cell(area.max+pad)-min+Vector2Int.one);
            if(valid && next.Equals(window))return;
            nearby.Clear();
            window=next;
            foreach(var cell in window.allPositionsWithin)
                if(cells.TryGetValue(cell,out var bucket))
                    foreach(var entry in bucket)nearby.Add(entry);
            nearby.Sort((a,b)=>a.Kind!=b.Kind?((int)a.Kind).CompareTo((int)b.Kind):a.Order.CompareTo(b.Order));
            valid=true;
        }

        public void Collect(Rect area,float maxOffset,float maxScale,
            List<(WorldVisualKind Kind,string Id,Vector2 Center,LightOccluder Shape,bool WallMounted)> output)
        {
            output.Clear();dropped.Clear();
            Select(area,maxOffset,maxScale);
            foreach(var entry in nearby)
            {
                var view=entry.View;
                Append(area,maxOffset,maxScale,output,entry.Kind,entry.Id,view.Artwork,view.ShadowBounds,
                    view.ContainerArtwork?.WallMounted==true,view.IsDroppedArtwork?dropped:null);
            }
        }

        internal static void Append(Rect area,float maxOffset,float maxScale,
            List<(WorldVisualKind Kind,string Id,Vector2 Center,LightOccluder Shape,bool WallMounted)> output,
            WorldVisualKind kind,string id,SpriteRenderer renderer,Bounds bounds,bool wallMounted,
            HashSet<(int Sprite,Matrix4x4 Matrix,Vector3 Center,float Opacity)> dropped=null)
        {
            float extent=Mathf.Max(bounds.extents.x,bounds.extents.y);
            float margin=wallMounted?ActorCastShadowView.WallContactOffset+extent*ActorCastShadowView.WallContactDepth:
                maxOffset+extent*(maxScale-1);
            if(!area.Overlaps(Rect.MinMaxRect(bounds.min.x-margin,bounds.min.y-margin,bounds.max.x+margin,bounds.max.y+margin)))return;
            if(!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy)return;
            var sprite=renderer.sprite;float opacity=renderer.color.a;
            if(sprite==null || opacity<=0)return;
            var matrix=renderer.localToWorldMatrix;
            if(renderer.flipX || renderer.flipY)
                matrix*=Matrix4x4.Scale(new Vector3(renderer.flipX?-1:1,renderer.flipY?-1:1,1));
            if(dropped!=null && !dropped.Add((sprite.GetInstanceID(),matrix,bounds.center,opacity)))return;
            output.Add((kind,id,bounds.center,new LightOccluder(sprite,matrix,opacity),wallMounted));
        }
    }
}
