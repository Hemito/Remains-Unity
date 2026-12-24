using System;
using UnityEngine;

namespace Remains.Domain
{
    public static class DoorOccupancy
    {
        // Disconnected bodies and held objects still occupy physical space.
        public static bool IsOccupied(WorldState world,DoorState door)
            =>IsOccupied(world,door,out _);

        public static bool IsOccupied(WorldState world,DoorState door,out int inspected)
        {
            door.Validate();
            int actors=world.actors.Count,props=world.props.Count;
            int total=actors+props+world.containers.Count;
            int prior=door.occupancySlot;
            inspected=0;
            // A timer retries every tick. Never cache a free opening or rely on the previous occupant's identity.
            if((uint)prior<(uint)total)
            {
                inspected++;
                if(Occupied(prior))return true;
            }
            for(int i=0;i<total;i++)
            {
                if(i==prior)continue;
                inspected++;
                if(!Occupied(i))continue;
                door.occupancySlot=i;
                return true;
            }
            door.occupancySlot=-1;
            return false;

            bool Occupied(int slot)
            {
                if(slot<actors)
                {
                    var actor=world.actors[slot];
                    if(actor.level!=door.level)return false;
                    var hull=Anatomy.Movement(actor);
                    return Intersects(door,new Rect(actor.x-hull.width*.5f,actor.y,hull.width,hull.height),actor.id);
                }
                slot-=actors;
                PropState prop=slot<props?world.props[slot]:world.containers[slot-props];
                return prop.hasPhysicalBody && prop.level==door.level &&
                    Intersects(door,new Rect(prop.x-prop.width*.5f,prop.y-prop.anchorHeight,prop.width,prop.height),prop.id);
            }
        }
        private static bool Intersects(DoorState door,Rect bounds,string id)
        {
            if(!float.IsFinite(bounds.xMin) || !float.IsFinite(bounds.yMin) || !float.IsFinite(bounds.xMax) ||
                !float.IsFinite(bounds.yMax) || bounds.width<=0 || bounds.height<=0)
                throw new InvalidOperationException($"Невозможно проверить проём: дверь={door.id}, объект={id}, границы={bounds}.");
            // The same grid edge may be computed as cell*(row+1) or cell*row+cell.
            // Touching that edge (e.g. a turret resting on a hatch) leaves the opening clear.
            var opening=door.Bounds;
            return opening.Overlaps(bounds) &&
                !Mathf.Approximately(opening.xMin,bounds.xMax) && !Mathf.Approximately(opening.xMax,bounds.xMin) &&
                !Mathf.Approximately(opening.yMin,bounds.yMax) && !Mathf.Approximately(opening.yMax,bounds.yMin);
        }
    }
}
