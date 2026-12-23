using UnityEngine;

namespace Remains.Domain
{
    // Видимость места назначения в момент отпускания. Память карты и свет фонарика её не меняют.
    public static class TeleportSight
    {
        const float Minimum=.8f;
        const float Tolerance=1e-6f;

        public static bool Clear(RoomLayout room,ActorState actor,Vector2 target)
        {
            var bounds=InventorySource.BodyBounds(actor);
            var eye=actor.Position+new Vector2(.24f*actor.facing,.753f*bounds.height);
            var (range,waterOpacity)=room.sightAt?.Invoke(actor.Position)??(1f,0f);
            if(range<=0)return false;
            var delta=target-eye;
            float visibility=Mathf.Clamp01((20f-delta.magnitude/range)/14f);
            if(visibility+Tolerance<Minimum)return false;

            // Один отсчёт на клетку вдоль длинной оси. Соседние створки на стыке
            // и вода в той же клетке дают максимум непрозрачности, а не сумму.
            var water=room.water;
            float cell=water?.Cell??.8f;
            float length=Mathf.Max(Mathf.Abs(delta.x),Mathf.Abs(delta.y))/cell;
            int steps=Mathf.Max(1,Mathf.CeilToInt(length));
            System.Span<float> opacity=steps<=64?stackalloc float[steps]:new float[steps];
            opacity.Clear();
            foreach(var surface in RoomSurfaces.Near(room,SurfaceContact.QueryBounds(eye,target)))
            {
                if(surface.oneWay || !SurfaceContact.Interval(surface,eye,target,out float entry,out float end))continue;
                if(!surface.transparentOpening)return false;
                int first=Mathf.Max(1,Mathf.CeilToInt(entry*length-Tolerance));
                int last=Mathf.Max(first,Mathf.CeilToInt(end*length-Tolerance)-1);
                float loss=surface.shotsPassThrough?.1f:.2f;
                for(int i=first;i<=last;i++)opacity[i-1]=Mathf.Max(opacity[i-1],loss);
            }
            for(int i=1;i<=steps;i++)
            {
                float loss=opacity[i-1];
                if(water!=null && waterOpacity>loss && i<=length)
                {
                    var position=eye+delta*(i/length);
                    if(water.Wet(Mathf.FloorToInt(position.x/cell),Mathf.FloorToInt(position.y/cell)))
                        loss=waterOpacity;
                }
                visibility-=loss;
                if(visibility+Tolerance<Minimum)return false;
            }
            return true;
        }
    }
}
