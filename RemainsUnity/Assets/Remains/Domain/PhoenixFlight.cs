using UnityEngine;

namespace Remains.Domain
{
    // Simulated only by the host. Presentation follows the published flight position.
    internal sealed class PhoenixFlight
    {
        internal const float Size=.76f;
        internal static readonly MovementHull Hull=new() {width=Size,height=Size};
        const float Frame=1f/30;
        Vector2 velocity;
        float remainder;
        public Vector2 Position { get; private set; }
        public float Elapsed { get; private set; }
        public bool Left { get; private set; }
        public bool Perched { get; private set; }
        public bool InWater { get; private set; }
        string supportId;
        bool container;
        float seekAt;

        // UnitPet.getFlyPoint: query the existing actor supports, in placement order.
        static bool Stationary(PropState body,string level)=>body is {hasPhysicalBody:true,held:false} &&
            body.level==level && body.vx==0 && body.vy==0 && body.definition!="loose-item" &&
            body is not ContainerState {presentationItem:not null};
        static Vector2 Top(PropState body)=>new(body.x,body.y-body.anchorHeight+body.height);
        static bool Within(Vector2 top,PropState body,Vector2 point)=>
            Mathf.Abs(top.x-point.x)<body.width*.5f && top.y-point.y is >-.8f and <1.6f;

        bool Approach(WorldState world,RoomLayout room,ActorState owner,ref Vector2 target)
        {
            if(world==null)return false;
            var body=supportId==null?null:world.PerchSupport(supportId,container);
            if(Perched)
            {
                if(Stationary(body,owner.level) && Top(body)==Position && !InWater &&
                    (Position-owner.Position).sqrMagnitude<=16 && ActorTerrainMotion.IsClear(room,Hull,Position))
                {
                    Left=Position.x>owner.x;
                    return true;
                }
                Perched=false;
                supportId=null;
                seekAt=Elapsed+.33f;
                return false;
            }
            if(!Stationary(body,owner.level) || !Within(Top(body),body,target))
            {
                supportId=null;
                if(Elapsed<seekAt)return false;
                seekAt=Elapsed+.33f;
                var area=new Rect(target.x-.01f,target.y-.8f,.02f,2.4f);
                foreach(var surface in RoomSurfaces.NearForActors(room,area))
                {
                    if(surface.supportBody is not {} candidate)continue;
                    body=world.PerchSupport(candidate.id,candidate is ContainerState);
                    if(!Stationary(body,owner.level) || !Within(Top(body),body,target))continue;
                    supportId=body.id;
                    container=body is ContainerState;
                    break;
                }
                if(supportId==null)return false;
            }
            var top=Top(body);
            if((top-owner.Position).sqrMagnitude>16 || room.WaterAt(top,Size)!=WaterDepth.Dry ||
                !ActorTerrainMotion.IsClear(room,Hull,top))return false;
            target=top;
            if((Position-top).sqrMagnitude>=.4f*.4f)return false;
            Position=top;
            velocity=Vector2.zero;
            Left=Position.x>owner.x;
            Perched=true;
            return true;
        }

        public void Start(ActorState owner)
        {
            velocity=Vector2.zero;
            Perched=InWater=false;
            supportId=null;
            seekAt=0;
            Position=owner.Position+Vector2.up*.4f;
            Elapsed=remainder=0;
            Left=owner.facing<0;
        }

        public void Step(ActorState owner,RoomLayout room,float delta,ActorState enemy=null,WorldState world=null)
        {
            remainder+=Mathf.Min(.2f,delta);
            while(remainder>=Frame)
            {
                remainder-=Frame;
                Elapsed+=Frame;
                Move(owner,room,enemy,world);
                InWater=room.WaterAt(Position,Size)!=WaterDepth.Dry;
            }
        }

        void Move(ActorState owner,RoomLayout room,ActorState enemy,WorldState world)
        {
            var origin=owner.Position;
            if((origin-Position).sqrMagnitude>144)
            {
                Start(owner);
                return;
            }
            var bounds=room.BoundsAt(origin);
            var target=new Vector2(Mathf.Clamp(origin.x-owner.facing*2.4f,bounds.xMin+1.2f,bounds.xMax-1.2f),
                Mathf.Clamp(origin.y+1.6f,bounds.yMin+.8f,bounds.yMax-1.6f));
            if(enemy==null && Approach(world,room,owner,ref target))return;
            if(enemy!=null)
            {
                Perched=false;
                supportId=null;
                target=enemy.BodyPosition+Vector2.up*1.6f;
                Vector2 delta=target-Position;
                if(delta.sqrMagnitude<4)
                    target=Position+Vector2.up*.8f+new Vector2(Position.x>target.x?1:-1,0);
                else if(delta.sqrMagnitude<=3.6f*3.6f)target=Position;
            }
            if(!ActorTerrainMotion.IsClear(room,Hull,target))target=origin+Vector2.up*.4f;
            Vector2 distance=target-Position;
            // sprPhoenix, 50 px/m. Acceleration 1.5 px/frame, maximum speed 15 px/frame.
            var goal=Vector2.ClampMagnitude(distance*3,9);
            velocity=Vector2.MoveTowards(velocity,goal,Mathf.Clamp(.9f*distance.magnitude/4,.45f,1.8f));
            if(enemy!=null)Left=enemy.x<Position.x;
            else if(Mathf.Abs(velocity.x)>.3f)Left=velocity.x<0;
            else Left=owner.facing<0;
            var next=Position+velocity*Frame;
            if(ActorTerrainMotion.IsClear(room,Hull,next))Position=next;
            else
            {
                velocity=Vector2.zero;
                if((origin-Position).sqrMagnitude>16)Start(owner);
            }
        }
    }
}
