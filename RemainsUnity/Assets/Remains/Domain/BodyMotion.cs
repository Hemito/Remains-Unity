using UnityEngine;

namespace Remains.Domain
{
    // Transient only. Position, velocity and ownership remain in the existing states.
    public readonly struct BodySweep
    {
        public readonly Vector2 Feet,Corner;
        public readonly bool BlockedX,BlockedY;
        internal BodySweep(Vector2 feet,Vector2 corner,Vector2 expected,float tolerance)
        {
            Feet=feet;Corner=corner;
            // Compare world points before restoring the anchor (PT-20261103-08).
            BlockedX=Mathf.Abs(feet.x-expected.x)>tolerance;
            BlockedY=Mathf.Abs(feet.y-expected.y)>tolerance;
        }
        public Vector2 AtAnchor(float height)=>Feet+Vector2.up*height;
        public Vector2 StopBlocked(Vector2 velocity)=>new(BlockedX?0:velocity.x,BlockedY?0:velocity.y);
        public float NormalSpeed(Vector2 velocity)=>Mathf.Max(BlockedX?Mathf.Abs(velocity.x):0f,BlockedY?Mathf.Abs(velocity.y):0f);
        public Vector2 Bounce(Vector2 velocity,float restitution,float groundRetention)
        {
            if(BlockedX) velocity.x=-velocity.x*restitution;
            if(BlockedY)
            {
                if(velocity.y<0) velocity.x*=groundRetention;
                velocity.y=-velocity.y*restitution;
            }
            return velocity;
        }
    }

    public readonly struct HoldMotion
    {
        public static readonly HoldMotion Actor=new(true,true);
        public static readonly HoldMotion Prop=new(false,true);
        public static readonly HoldMotion Throwable=new(false,true,10f);
        public static readonly HoldMotion Placed=new(false,false,10f);

        internal readonly bool BodyTops,LowerThroughPlatform;
        internal readonly float MaxSpeed;
        public HoldMotion(bool bodyTops,bool lowerThroughPlatform,float maxSpeed=float.PositiveInfinity)
        {
            BodyTops=bodyTops;LowerThroughPlatform=lowerThroughPlatform;MaxSpeed=maxSpeed;
        }
    }

    public static class BodyMotion
    {
        // Open sky has no solid floor. A body is anchored at the centre of its feet.
        public static Vector2 Confine(Rect bounds,MovementHull body,Vector2 feet)=>
            new Vector2(Mathf.Clamp(feet.x,bounds.xMin+body.width*.5f,bounds.xMax-body.width*.5f),
                Mathf.Clamp(feet.y,bounds.yMin,bounds.yMax-body.height));

        // All sweeps use the middle of the bottom edge. The caller owns its hull and anchor.
        public static BodySweep Sweep(RoomLayout room,MovementHull hull,Vector2 feet,Vector2 delta,
            bool ignoreOneWay,bool bodyTops,float tolerance=.0001f,float? droppedSurface=null,bool keepFlatPath=false)
        {
            var moved=ActorTerrainMotion.Move(room,hull,feet,delta,ignoreOneWay,droppedSurface,null,
                bodyTops,keepFlatPath,out var corner);
            return new BodySweep(moved,corner,feet+delta,tolerance);
        }

        public static BodySweep Follow(RoomLayout room,MovementHull hull,Vector2 feet,Vector2 origin,
            Vector2 target,float dt,HoldMotion policy,float responseScale,float axisSpeed,bool direct=false)
        {
            var delta=direct?target-origin:TelekinesisFollow.Displacement(origin,target,dt,responseScale,axisSpeed);
            if(!float.IsPositiveInfinity(policy.MaxSpeed))
                delta=Vector2.ClampMagnitude(delta,policy.MaxSpeed*dt);
            return Sweep(room,hull,feet,delta,policy.LowerThroughPlatform && delta.y<0,policy.BodyTops);
        }

        public static Vector2 Velocity(Vector2 start,Vector2 end,float dt)=>dt>0?(end-start)/dt:Vector2.zero;

        // Step/ledge assists may have moved the actor after the sweep. Only an unassisted
        // contact counts as an impact. For vertical impacts exclude a slope's elevation.
        public static void ResolveActor(ActorState actor,BodySweep sweep,Vector2 start,Vector2 delta)
        {
            bool blockedX=Mathf.Abs(actor.x-start.x-delta.x)>.0001f;
            if(actor.throwImpact!=null && actor.Position==sweep.Feet)
                actor.throwImpact.Observe(actor.Velocity,blockedX,Mathf.Abs(actor.y-sweep.Corner.y-delta.y)>.0001f);
            if(blockedX) actor.vx=0;
            if(Mathf.Abs(actor.y-start.y-delta.y)>.0001f) {actor.vy=0;actor.jumpSupportRemaining=0;}
        }

        // Props use semi-implicit Euler. Free projectiles integrate constant acceleration.
        public static Vector2 Fall(ref Vector2 velocity,float gravity,float dt)
        {
            velocity.y-=gravity*dt;
            return velocity*dt;
        }
        public static Vector2 Ballistic(ref Vector2 velocity,float gravity,float dt)
        {
            var acceleration=Vector2.down*gravity;
            var delta=velocity*dt+acceleration*(.5f*dt*dt);
            velocity+=acceleration*dt;
            return delta;
        }
    }
}
