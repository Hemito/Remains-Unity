using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // Load-time repair only. Never search room geometry in the per-frame controller.
    public static class SavedActorPlacement
    {
        public static bool Repair(ActorState actor,RoomLayout room,string context)
        {
            if(actor.id==CampaignFinal.ShipId && ThunderFlight.Of(actor) is {} orbit)
                return orbit.RestorePlacement(actor,room,context);
            bool repaired=ActorPositionRecovery.Repair(actor,room,context);
            var hull=Anatomy.Movement(actor);
            if(ActorTerrainMotion.IsClear(room,hull,actor.Position)) return repaired;
            var origin=actor.Position;
            float half=hull.width*.5f;
            var xs=new SortedSet<float> {origin.x,room.left+half,room.right-half};
            foreach(var surface in RoomSurfaces.All(room))
            {
                // Solid faces and full-footprint support endpoints delimit safe intervals.
                xs.Add(surface.x-half);xs.Add(surface.x+half);
                xs.Add(surface.x+surface.width-half);xs.Add(surface.x+surface.width+half);
            }
            Vector2 best=default;double distance=double.PositiveInfinity;
            // Try nearby columns first. Preserve the old leftmost tie break and
            // original surface order at equal x, without testing the entire factory at every x.
            var columns=new List<float>(xs);
            columns.Sort((a,b)=>
            {
                int order=Math.Abs((double)a-origin.x).CompareTo(Math.Abs((double)b-origin.x));
                return order!=0?order:a.CompareTo(b);
            });
            var heights=new HashSet<float>();
            foreach(float x in columns)
            {
                double dx=(double)x-origin.x;
                if(dx*dx>distance)break;
                heights.Clear();
                foreach(var surface in RoomSurfaces.All(room))
                {
                    float y=RoomSupport.Top(surface,x,hull.width);
                    double dy=(double)y-origin.y;
                    double next=dx*dx+dy*dy;
                    if(next>distance || next==distance && x>=best.x || !heights.Add(y))continue;
                    var candidate=new Vector2(x,y);
                    if(!ActorTerrainMotion.IsClear(room,hull,candidate) || !ActorTerrainMotion.Supported(room,hull,candidate))continue;
                    distance=next;best=candidate;
                }
            }
            if(double.IsPositiveInfinity(distance))
                throw new InvalidOperationException($"Нет свободной опоры для восстановления: actor={actor.id}, anatomy={actor.anatomy}, room={room.id}, position={origin}, hull={hull.width}x{hull.height}, context={context}. Загрузка остановлена без записи исправленного сейва.");
            actor.Position=best;actor.vx=actor.vy=0;actor.revision++;
            ActorPose.Select(actor,actor.down?"down":actor.crouched?"crouch":"idle");
            Debug.LogWarning($"Позиция из сейва пересекает твёрдую геометрию или границы: actor={actor.id}, anatomy={actor.anatomy}, level={actor.level}, room={room.id}, position={origin}, restored={best}, hull={hull.width}x{hull.height}, context={context}. Здоровье, сознание, ранения и предметы сохранены.");
            return true;
        }
    }
}
