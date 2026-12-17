using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class SatsTarget
    {
        public string id;
        public int generation,lifecycle;
        public float x,y;

        public static int FirstAvailable(System.Collections.Generic.IReadOnlyList<SatsTarget> targets,
            WorldState world,ActorState player,RoomLayout room,float range,out Vector2 point)
        {
            for(int i=0;i<targets.Count;i++)
                if(targets[i].Resolve(world,player,room,range,out point)) return i;
            point=default;
            return -1;
        }

        public static SatsTarget Pick(WorldState world,ActorState player,Vector2 point,RoomLayout room=null)
        {
            var best=UnderCursor(world.actors,player,point,room);
            return best==null?new SatsTarget {x=point.x,y=point.y}:
                new SatsTarget {id=best.id,generation=best.generation,lifecycle=best.lifecycleSequence};
        }

        public static ActorState UnderCursor(System.Collections.Generic.IReadOnlyList<ActorState> candidates,ActorState player,Vector2 point,RoomLayout room=null)
        {
            ActorState best=null;
            float distance=float.PositiveInfinity;
            for(int i=0;i<candidates.Count;i++)
            {
                var actor=candidates[i];
                if(actor.id==player.id || actor.level!=player.level || !ActorPresence.IsPresent(actor) ||
                    ActorPresence.Hidden(actor) || room?.TurretSightScale(actor)<1f || actor.down || actor.health<=0) continue;
                var bounds=InventorySource.BodyBounds(actor);
                if(!bounds.Contains(point)) continue;
                float d=(bounds.center-point).sqrMagnitude;
                if(d<distance) {distance=d;best=actor;}
            }
            return best;
        }

        public bool Resolve(WorldState world,ActorState player,RoomLayout room,float range,out Vector2 point)
        {
            point=new Vector2(x,y);
            if(id!=null)
            {
                var target=world.Find(id);
                if(target==null || target.id==player.id || target.generation!=generation ||
                    target.lifecycleSequence!=lifecycle || target.level!=player.level || !ActorPresence.IsPresent(target) ||
                    ActorPresence.Hidden(target) || room.TurretSightScale(target)<1f || target.down || target.health<=0) return false;
                point=InventorySource.BodyBounds(target).center;
            }
            return Reachable(player,room,range,point);
        }

        public static bool Reachable(ActorState player,RoomLayout room,float range,Vector2 point)
        {
            var start=InventorySource.BodyBounds(player).center;
            return float.IsFinite(point.x) && float.IsFinite(point.y) && (start-point).sqrMagnitude<=range*range &&
                RoomVisibility.Clear(room,start,point);
        }
    }

    public static class SatsPoints
    {
        public static float Limit(ActorState actor)=>ProgressionCatalog.Original.ActionLimit(actor.progression);
        public static float Available(ActorState actor)
        {
            float limit=Limit(actor);
            return Math.Clamp(actor.actionPoints??limit,0,limit);
        }

        public static bool Advance(ActorState actor,float delta,bool reserved)
        {
            if(actor.actionPoints==null) return false;
            float before=actor.actionPoints.Value;
            float limit=Limit(actor);
            float next=Math.Min(limit,before+(reserved || actor.down?0:3*delta));
            actor.actionPoints=next;
            return (int)next!=(int)before || next==limit && before!=next;
        }
    }
}
