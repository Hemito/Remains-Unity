using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    public static class ActorHoldMotion
    {
        public static void Step(ActorState body,RoomLayout room,float dt)
            =>Step(body,room,dt,null,null);

        public static void Step(ActorState body,RoomLayout room,float dt,ITelekinesisRule rule,ActorState holder)
        {
            if(dt<=0 || !ActorHoldRules.Active(body)) return;
            body.climbing=false;body.jumpSupportRemaining=0;
            var hull=Anatomy.Movement(body);var origin=body.Position;
            var target=body.hold.Target-Vector2.up*(hull.height*.5f);
            target.y=Mathf.Clamp(target.y,room.bottom,room.top-hull.height);
            var limits=TelekinesisFollow.Limits(rule,holder);
            body.Position=BodyMotion.Follow(room,hull,origin,origin,target,dt,HoldMotion.Actor,limits.responseScale,limits.axisSpeed).Feet;
            body.Velocity=BodyMotion.Velocity(origin,body.Position,dt);
            ActorPose.Select(body,ActorSessionRules.IsPassive(body)?"down":"jump");
        }
    }
}
