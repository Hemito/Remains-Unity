using UnityEngine;

namespace Remains.Domain
{
    public readonly struct RoomPortal
    {
        public readonly string Id;
        public readonly Rect Bounds;
        public readonly Vector2 Destination;

        public RoomPortal(string id,Rect bounds,Vector2 destination)
        {
            Id=id;
            Bounds=bounds;
            Destination=destination;
        }

        public static int Contact(RoomLayout room,ActorState actor)
        {
            var hull=Anatomy.Movement(actor);
            var body=new Rect(actor.x-hull.width*.5f,actor.y,hull.width,hull.height);
            for(int i=0;i<room.portals.Length;i++)
                if(room.portals[i].Bounds.Overlaps(body))return i;
            return -1;
        }

        public bool TryEnter(RoomLayout room,ActorState actor)
        {
            if(!actor.player || actor.down || actor.health<=0 ||
                !ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor),Destination))return false;
            actor.Position=Destination;
            actor.vx=actor.vy=actor.jumpSupportRemaining=0;
            actor.climbing=false;
            return true;
        }
    }
}
