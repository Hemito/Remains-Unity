using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    public readonly struct ActorShadowSource
    {
        public readonly string Id;
        public readonly Vector2 Position;
        public readonly float Radius,Strength;
        public readonly bool IsTransient;
        public readonly float ProjectionScale;
        public readonly float Coverage;
        // Samples of the actual emitted sprite silhouette: world X/Y and emitted area weight in Z.
        // Null denotes an explicitly point-like source (for example a muzzle flash).
        public readonly IReadOnlyList<Vector3> EmissionPoints;
        // Distance from Position beyond which the source sends no light (its direct field ends); 0 = unlimited.
        public readonly float Reach;
        public ActorShadowSource(string id,Vector2 position,float radius,float strength,bool isTransient=false,float projectionScale=1,
            IReadOnlyList<Vector3> emissionPoints=null,float coverage=1,float reach=0)
        {Id=id;Position=position;Radius=radius;Strength=strength;IsTransient=isTransient;ProjectionScale=projectionScale;EmissionPoints=emissionPoints;Coverage=coverage;Reach=reach;}
    }

    // Prepared once per level light. Select is called explicitly by the actor coordinator,
    // never from Update here; it reads canonical cached terrain and current door rectangles.
    // Configure only swaps references (the terrain array is new per window and never written after; the lamp list
    // is copied), so a Detached copy plus copied dark/door sets can select on a worker thread.
    public sealed class ActorShadowSources
    {
        private float[,] absorption;
        private HashSet<int> openings;
        internal void UpdateOpenings(LevelLightScene scene,IReadOnlyList<LevelLightScene.Door> obstacles)
        {
            HashSet<int> next=null;
            foreach(var cut in obstacles)
            {
                if(!cut.Cut)continue;
                next??=new HashSet<int>();
                var rect=scene.CutRegion(cut,new RectInt(0,0,width,height));
                for(int y=rect.yMin;y<rect.yMax;y++)
                for(int x=rect.xMin;x<rect.xMax;x++)next.Add(y*width+x);
            }
            openings=next;
        }
        private float AbsorptionAt(int x,int y)=>openings!=null && openings.Contains(y*width+x)?0:absorption[x,y];
        private int width,height;   // cached: GetLength is a call per trace step in Mono
        private Vector2 origin;
        private float texel,ambient;
        private Matrix4x4 worldToLevel;
        private IReadOnlyList<ActorShadowSource> lamps;
        public void Clear() {absorption=null;lamps=null;openings=null;}
        public float Visibility(Vector2 from,Vector2 to,IReadOnlyList<(Rect bounds,double opacity)> doors)
        {
            if(absorption==null) return 0;
            Vector2 a=worldToLevel.MultiplyPoint3x4(from),b=worldToLevel.MultiplyPoint3x4(to);
            float transmission=Transmission(a,b);
            foreach(var door in doors)
                if(SegmentIntersects(a,b,door.bounds)) transmission*=(float)(1-door.opacity);
            return transmission;
        }

        public void Configure(float[,] terrain,Vector2 levelOrigin,float texelSize,Matrix4x4 inverseLevel,
            IReadOnlyList<ActorShadowSource> sources,float ambientContribution)
        {
            absorption=terrain??throw new ArgumentNullException(nameof(terrain));
            width=terrain.GetLength(0);height=terrain.GetLength(1);
            if(texelSize<=0 || !float.IsFinite(texelSize)) throw new ArgumentOutOfRangeException(nameof(texelSize));
            if(sources==null) throw new ArgumentNullException(nameof(sources));
            var copy=new ActorShadowSource[sources.Count];for(int i=0;i<copy.Length;i++) copy[i]=sources[i];
            lamps=copy;
            origin=levelOrigin;texel=texelSize;worldToLevel=inverseLevel;ambient=Mathf.Max(0,ambientContribution);
        }

        // An immutable copy of the prepared window for a worker-thread Select.
        public ActorShadowSources Detached()=>new() {openings=openings,absorption=absorption,width=width,height=height,origin=origin,texel=texel,worldToLevel=worldToLevel,lamps=lamps,ambient=ambient};

        public void Select(Vector2 actor,ISet<string> dark,IReadOnlyList<(Rect bounds,double opacity)> doors,
            int maxSources,List<ActorShadowSource> output)
        {
            if(output==null) throw new ArgumentNullException(nameof(output));
            if(maxSources<1 || maxSources>3) throw new ArgumentOutOfRangeException(nameof(maxSources));
            output.Clear();
            if(absorption==null) return; // No level light has been prepared; no sources exist yet.
            float total=ambient;
            foreach(var source in lamps)
            {
                if(dark.Contains(source.Id) || source.Strength<=0) continue;
                if(source.Reach>0 && (actor-source.Position).sqrMagnitude>(source.Reach+source.Radius)*(source.Reach+source.Radius)) continue;
                float strength=0,totalWeight=0;Vector2 position=Vector2.zero;
                int count=source.EmissionPoints?.Count??1;
                if(count==0) throw new InvalidOperationException($"Источник тени {source.Id}: пустой набор излучающих точек.");
                for(int sample=0;sample<count;sample++)
                {
                    Vector2 point=source.EmissionPoints==null?source.Position:(Vector2)source.EmissionPoints[sample];
                    float weight=source.EmissionPoints==null?1:source.EmissionPoints[sample].z;
                    if(weight<=0 || !float.IsFinite(weight))
                        throw new InvalidOperationException($"Источник тени {source.Id}: неверный вес излучающей точки {sample}, {weight}.");
                    totalWeight+=weight;
                    float contribution=weight*Visibility(actor,point,doors)/Mathf.Max(.5f,Vector2.Distance(actor,point));
                    strength+=contribution;position+=point*contribution;
                }
                if(strength<=0) continue;
                position/=strength;
                strength*=source.Strength/totalWeight;
                total+=strength;
                int index=0;
                while(index<output.Count && (output[index].Strength>strength ||
                    output[index].Strength==strength && string.CompareOrdinal(output[index].Id,source.Id)<0)) index++;
                if(index>=maxSources) continue;
                output.Insert(index,new ActorShadowSource(source.Id,position,source.Radius,strength,source.IsTransient,source.ProjectionScale,source.EmissionPoints,source.Coverage));
                if(output.Count>maxSources) output.RemoveAt(maxSources);
            }
            if(total<=0) return;
            for(int i=0;i<output.Count;i++)
            {
                var source=output[i];
                output[i]=new ActorShadowSource(source.Id,source.Position,source.Radius,source.Strength/total,source.IsTransient,source.ProjectionScale,source.EmissionPoints,source.Coverage);
            }
        }

        private float Transmission(Vector2 from,Vector2 to)
        {
            Vector2 a=(from-origin)/texel,b=(to-origin)/texel,delta=b-a;
            int x=Mathf.FloorToInt(a.x),y=Mathf.FloorToInt(a.y);
            int endX=Mathf.FloorToInt(b.x),endY=Mathf.FloorToInt(b.y);
            int sx=delta.x>=0?1:-1,sy=delta.y>=0?1:-1;
            float dx=delta.x==0?float.PositiveInfinity:Mathf.Abs(1/delta.x);
            float dy=delta.y==0?float.PositiveInfinity:Mathf.Abs(1/delta.y);
            float tx=delta.x==0?float.PositiveInfinity:(sx>0?x+1-a.x:a.x-x)*dx;
            float ty=delta.y==0?float.PositiveInfinity:(sy>0?y+1-a.y:a.y-y)*dy;
            float result=1;
            int limit=width+height+1;
            for(int step=0;step<limit;step++)
            {
                if(!Inside(x,y)) return 0;
                // The emitting end texel is not an obstacle to its own outgoing light.
                if(x==endX && y==endY) return result;
                result*=1-AbsorptionAt(x,y);
                if(result<=.0001f) return 0;
                if(Mathf.Abs(tx-ty)<.000001f)
                {
                    if(!Inside(x+sx,y) || !Inside(x,y+sy) ||
                        AbsorptionAt(x+sx,y)>=.99f || AbsorptionAt(x,y+sy)>=.99f) return 0;
                    x+=sx;y+=sy;tx+=dx;ty+=dy;
                }
                else if(tx<ty) {x+=sx;tx+=dx;}
                else {y+=sy;ty+=dy;}
            }
            throw new InvalidOperationException("Выбор источников тени: трассировка не достигла лампы в границах кешированной сетки.");
        }
        private bool Inside(int x,int y)=>x>=0 && y>=0 && x<width && y<height;

        private static bool SegmentIntersects(Vector2 a,Vector2 b,Rect rect)
        {
            Vector2 delta=b-a;
            float lo=0,hi=1;
            return Clip(a.x,delta.x,rect.xMin,rect.xMax,ref lo,ref hi) &&
                Clip(a.y,delta.y,rect.yMin,rect.yMax,ref lo,ref hi);
        }
        private static bool Clip(float start,float delta,float min,float max,ref float lo,ref float hi)
        {
            if(delta==0) return start>=min && start<=max;
            float a=(min-start)/delta,b=(max-start)/delta;
            if(a>b) (a,b)=(b,a);
            lo=Mathf.Max(lo,a);hi=Mathf.Min(hi,b);
            return hi>=lo;
        }
    }
}
