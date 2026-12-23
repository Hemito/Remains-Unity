using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    public static class ActorHoldMotion
    {
        // The player owner advances either self-levitation or the pull once, after
        // applying input restrictions. Only changes of mode need an immediate publish.
        public static bool StepPlayerPull(ActorState body,ActorState holder,RoomLayout room,MovementSettings settings,
            Vector2 input,bool jumpHeld,float dt)
        {
            if(dt<=0 || !body.player || !ActorHoldRules.Active(body) || !ZombiePull.Holding(body))return false;
            body.spendingMovementMana=false;
            body.climbing=false;
            body.jumpSupportRemaining=0;
            bool hover=jumpHeld && ZombiePull.Valid(holder,body) && MovementMagic.CanCounterPull(body,room) &&
                MovementMagic.Hover(body,room,input.y,dt);
            if(hover)
            {
                body.flightActive=false;
                float walk=ProgressionCatalog.Original.LegTraumaMotion(body.progression).walk*CampaignSuit.Factor(body,"allSpeedMult");
                body.vx=HorizontalMotion.Step(body.vx,input.x,false,false,dt,settings,false,-1,1,walk);
                if(input.x!=0)body.facing=input.x>0?1:-1;
                var sweep=BodyMotion.Sweep(room,Anatomy.Movement(body),body.Position,body.Velocity*dt,body.vy<0,false);
                body.Position=sweep.Feet;
                body.Velocity=sweep.StopBlocked(body.Velocity);
                ActorPose.Select(body,"jump");
            }
            else ZombiePull.Move(body,holder,room,dt);
            if(body.hold.resisting==hover)return false;
            body.hold.resisting=hover;
            body.revision++;
            return true;
        }

        public static void Step(ActorState body,RoomLayout room,float dt)
            =>Step(body,room,dt,null,null);

        public static void Step(ActorState body,RoomLayout room,float dt,ITelekinesisRule rule,ActorState holder)
        {
            if(dt<=0 || !ActorHoldRules.Active(body)) return;
            body.climbing=false;body.jumpSupportRemaining=0;
            var hull=Anatomy.Movement(body);var origin=body.Position;
            if(ZombiePull.Holding(body))
            {
                ZombiePull.Move(body,holder,room,dt);
                return;
            }
            if(AlicornGrip.Holding(body))
            {
                if(holder is not {down:false,health:>0} || holder.level!=body.level)return;
                var delta=AlicornGrip.Displacement(holder,origin,body.Velocity,dt,true);
                body.Position=BodyMotion.Sweep(room,hull,origin,delta,delta.y<0,false).Feet;
                body.Velocity=BodyMotion.Velocity(origin,body.Position,dt);
                ActorPose.Select(body,"jump");
                return;
            }
            var target=body.hold.Target-Vector2.up*(hull.height*.5f);
            target.y=Mathf.Clamp(target.y,room.bottom,room.top-hull.height);
            var limits=TelekinesisFollow.Limits(rule,holder);
            body.Position=BodyMotion.Follow(room,hull,origin,origin,target,dt,HoldMotion.Actor,limits.responseScale,limits.axisSpeed).Feet;
            body.Velocity=BodyMotion.Velocity(origin,body.Position,dt);
            ActorPose.Select(body,ActorSessionRules.IsPassive(body)?"down":"jump");
        }
    }
}
