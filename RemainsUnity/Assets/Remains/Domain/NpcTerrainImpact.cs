using System;
using UnityEngine;

namespace Remains.Domain
{
    // Unit.destroyWall and Location.hitTile. X and Y are resolved at separate sweep positions.
    internal static class NpcTerrainImpact
    {
        internal const float MinimumSpeed=10f*30/50;
        const float Epsilon=.0005f;

        internal static void Report(ActorState actor,Vector2 corner,Vector2 impact,
            Action<ActorState,Vector2,Vector2> contact)
        {
            if(Mathf.Abs(impact.x)>MinimumSpeed)contact?.Invoke(actor,corner,new Vector2(impact.x,0));
            if(Mathf.Abs(impact.y)>MinimumSpeed)contact?.Invoke(actor,actor.Position,new Vector2(0,impact.y));
        }

        internal static bool Apply(WorldState world,RoomLayout room,MovementHull hull,Vector2 feet,
            Vector2 speed,float force,string attack)
        {
            if(force<=0 || room.WaterAt(feet,hull.height)==WaterDepth.Swimming ||
                !ActorTerrainMotion.IsClear(room,hull,feet))return false;
            bool horizontal=speed.x!=0;
            // Type 100 contacts skip even a weak threshold unless the force exceeds 50.
            bool unarmoredOnly=speed.y<0 && force<=50;
            if(horizontal && speed.y!=0 || !(Mathf.Abs(horizontal?speed.x:speed.y)>MinimumSpeed))return false;
            float left=feet.x-hull.width*.5f,right=feet.x+hull.width*.5f,top=feet.y+hull.height;
            float face=horizontal?(speed.x>0?right:left):(speed.y>0?top:feet.y);
            var area=horizontal?Rect.MinMaxRect(face-Epsilon,feet.y,face+Epsilon,top):
                Rect.MinMaxRect(left,face-Epsilon,right,face+Epsilon);
            bool changed=false;
            foreach(var surface in RoomSurfaces.NearStatic(room,area))
            {
                if(surface.oneWay || surface.slopeDirection!=0)continue;
                float plane=horizontal?(speed.x>0?surface.x:surface.x+surface.width):
                    (speed.y>0?surface.y:surface.y+surface.height);
                if(Mathf.Abs(plane-face)>Epsilon)continue;
                float low=horizontal?Mathf.Max(feet.y,surface.y):Mathf.Max(left,surface.x);
                float high=horizontal?Mathf.Min(top,surface.y+surface.height):Mathf.Min(right,surface.x+surface.width);
                if(high-low<=Epsilon)continue;
                if(surface.sourceDoorId!=null)
                {
                    if(world.FindDoor(surface.sourceDoorId) is not {Blocks:true,trialSealed:false,integrity:not null} door ||
                        door.level!=room.id)continue;
                    float threshold=CatalogDoorImpactDamage.StrikeThreshold(door.definition);
                    if(force<threshold || unarmoredOnly && threshold>0)continue;
                    var result=DoorDamageOperations.Apply(door,attack,force,out var reason);
                    if(result==DoorChange.Rejected)
                        throw new InvalidOperationException($"Удар NPC по двери {door.id}, атака {attack}: {reason}");
                    if(result==DoorChange.Changed){WorldChanges.Mark(world,door);changed=true;}
                    continue;
                }
                // Floors and ceilings can merge several adjacent cells into a single row.
                float step=horizontal || surface.sourceWallBlockId!=null || room.terrain==null?surface.width:room.terrain.Cell;
                if(step<=0)continue;
                int first=horizontal?0:Mathf.FloorToInt((low+Epsilon-surface.x)/step);
                int end=horizontal?1:Mathf.CeilToInt((high-Epsilon-surface.x)/step);
                for(int i=first;i<end;i++)
                {
                    var point=horizontal?new Vector2(plane,(low+high)*.5f):
                        new Vector2(surface.x+(i+.5f)*step,plane);
                    string id=TerrainDurability.Target(room,surface,point);
                    changed|=TerrainDurability.Damage(world,room,id,attack,force,unarmoredOnly);
                }
            }
            return changed;
        }
    }
}
