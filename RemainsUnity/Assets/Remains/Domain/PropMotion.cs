using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    public static class PropMotion
    {
        public static void Step(PropState prop,RoomLayout room,float dt,Vector2? target,IEnumerable<PropState> neighbours=null,PassengerMotionState passenger=null)
        {
            if(dt<=0 || !prop.movable || !prop.hasPhysicalBody) return;
            Step(prop,room,dt,target,neighbours,passenger,new MovementHull());
        }
        // A simulation owner reuses this scratch hull; it never belongs to saved state.
        public static void Step(PropState prop,RoomLayout room,float dt,Vector2? target,IEnumerable<PropState> neighbours,PassengerMotionState passenger,MovementHull hull)
            =>Step(prop,room,dt,target,neighbours,passenger,hull,out _,out _);

        public static void StepHeld(PropState prop,RoomLayout room,float dt,Vector2 target,
            IEnumerable<PropState> neighbours,MovementHull hull,float responseScale,float axisSpeed)
            =>Step(prop,room,dt,target,neighbours,null,hull,out _,out _,responseScale,axisSpeed);

        internal static void Step(PropState prop,RoomLayout room,float dt,Vector2? target,IEnumerable<PropState> neighbours,
            PassengerMotionState passenger,MovementHull hull,out Vector2 origin,out Vector2 corner,
            float responseScale=1f,float axisSpeed=float.PositiveInfinity,ActorState lifter=null)
        {
            origin=corner=prop.Position;
            if(dt<=0 || !prop.movable || !prop.hasPhysicalBody) return;
            var feet=prop.Position-Vector2.up*prop.anchorHeight;
            hull.width=prop.width;hull.height=prop.height;
            feet=PassengerMotion.Carry(room,hull,feet,dt,passenger,!target.HasValue && !prop.held && prop.vy<=0);
            prop.Position=feet+Vector2.up*prop.anchorHeight;
            origin=prop.Position; // Relative velocity excludes the support displacement; no feedback/drift.
            BodySweep sweep;
            if(lifter!=null)
            {
                var displacement=AlicornGrip.Displacement(lifter,feet,new Vector2(prop.vx,prop.vy),dt,false);
                sweep=BodyMotion.Sweep(room,hull,feet,displacement,displacement.y<0,false);
            }
            else if(target.HasValue)
                sweep=BodyMotion.Follow(room,hull,feet,origin,target.Value,dt,HoldMotion.Prop,responseScale,axisSpeed);
            else
            {
                var incoming=new Vector2(prop.vx,prop.vy);
                var delta=BodyMotion.Fall(ref incoming,WorldPhysics.Gravity,dt);
                prop.vy=incoming.y;
                sweep=BodyMotion.Sweep(room,hull,feet,delta,false,false);
            }
            var moved=sweep.Feet;
            corner=sweep.Corner+Vector2.up*prop.anchorHeight;
            bool supportedByProp=PropSupport.Resolve(prop,feet,ref moved,neighbours);
            prop.Position=moved+Vector2.up*prop.anchorHeight;
            var velocity=BodyMotion.Velocity(origin,prop.Position,dt);
            // Slope following updates the support height before the vertical sweep.
            // That correction is not momentum supplied by the holder.
            if(target.HasValue) velocity.y=(moved.y-sweep.Corner.y)/dt;
            prop.vx=velocity.x;prop.vy=velocity.y;
            if(lifter==null && !target.HasValue && (supportedByProp || ActorTerrainMotion.Supported(room,hull,prop.Position-Vector2.up*prop.anchorHeight,bodyTops:false)))
            {prop.vy=0;prop.vx*=Mathf.Exp(-8*dt);prop.impactFriendlyPlayers=false;}
        }
    }
}
