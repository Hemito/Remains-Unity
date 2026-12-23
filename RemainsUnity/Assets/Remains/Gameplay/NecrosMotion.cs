using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // UnitNecros. Направление пересчитывается раз в десять кадров, ускорение действует постоянно.
    internal static class NecrosMotion
    {
        public static bool Step(ActorState actor,CreatureMotionSettings motion,NpcCreatureState state,
            ActorState target,Vector2? known,RoomLayout room,float dt,System.Random random)
        {
            var hull=Anatomy.Movement(actor);
            var center=actor.Position+Vector2.up*(hull.height*.5f);
            var bounds=room.BoundsAt(center);
            bool chasing=known.HasValue;
            string mode=chasing?NpcCreatureController.Hostile:NpcCreatureController.Calm;
            if(state.mode!=mode || state.timer<=0)
            {
                state.mode=mode;
                state.timer=random.Next(100,200)/30f;
                state.steeringTime=0;
                var goal=center;
                if(!chasing && room.stationaryWhenCalm?.Contains(actor.id)!=true && random.Next(2)==0)
                {
                    float distance=8+6*(float)random.NextDouble();
                    goal.x+=random.Next(2)==0?distance:-distance;
                    goal.y+=4*(float)random.NextDouble()-2;
                    float margin=Mathf.Min(4,bounds.width*.5f);
                    goal.x=Mathf.Clamp(goal.x,bounds.xMin+margin,bounds.xMax-margin);
                    goal.y=Mathf.Clamp(goal.y,bounds.yMin+hull.height*.5f,bounds.yMax-hull.height*.5f);
                }
                state.driftGoalX=goal.x;
                state.driftGoalY=goal.y;
            }
            var delta=(known??new Vector2(state.driftGoalX,state.driftGoalY))-center;
            state.steeringTime-=dt;
            if(state.steeringTime<=0)
            {
                state.steeringTime+=10f/30;
                var direction=delta.normalized;
                state.directionX=direction.x;
                state.directionY=direction.y;
            }
            float speed=chasing?motion.runSpeed:motion.walkSpeed;
            var velocity=actor.Velocity;
            float friction=Mathf.Pow(.8f,30*dt);
            if(velocity.sqrMagnitude>speed*speed || chasing && delta.sqrMagnitude<4)velocity*=friction;
            if(!chasing)velocity*=friction;
            velocity+=new Vector2(state.directionX,state.directionY)*(motion.acceleration*dt*(chasing?1:.5f));
            // mater=false: сквозь внутренние стены, в пределах исходной комнаты.
            var next=actor.Position+velocity*dt;
            actor.x=Mathf.Clamp(next.x,bounds.xMin+hull.width*.5f,bounds.xMax-hull.width*.5f);
            actor.y=Mathf.Clamp(next.y,bounds.yMin,bounds.yMax-hull.height);
            actor.vx=actor.x==next.x?velocity.x:0;
            actor.vy=actor.y==next.y?velocity.y:0;
            actor.facing=1;
            ActorPose.Select(actor,"idle");
            return chasing && target is {down:false,health:>0} && target.level==actor.level;
        }
    }
}
