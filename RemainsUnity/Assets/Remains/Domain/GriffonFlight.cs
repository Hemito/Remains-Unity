using System;
using UnityEngine;

namespace Remains.Domain
{
    // UnitRaider.flyer and UnitMerc. Flight continues during bursts, independently of weapon cooldown.
    [Serializable]
    public sealed class GriffonFlight
    {
        public int falling,airTicks;
        public bool flying;
        public bool attacking,holding,visibleTarget;
        public double remainder;
        public float phase;

        public static bool Move(ActorState actor,RaiderSettings settings,RoomLayout room,Vector2? target,float dt)
        {
            if(settings.hoverDistance<=0)return false;
            var state=(actor.creature??=new NpcCreatureState()).griffon??=new GriffonFlight();
            if(actor.down || actor.stunRemaining>0 || ActorPose.IsTacticallyProne(actor))
            {
                state.Land();
                return false;
            }
            state.remainder+=dt*30d;
            bool moved=state.flying;
            int frames=Math.Min(6,(int)state.remainder);
            state.remainder=state.remainder>=7?0:state.remainder-frames;
            for(int i=0;i<frames;i++)
            {
                if(!state.flying)
                {
                    if(RaiderLegs.Standing(room,actor))state.falling=0;
                    else state.falling++;
                    if(state.falling<=6 && !(target?.y>actor.y+1.6f))continue;
                    state.flying=true;
                    actor.climbing=false;
                    actor.crouched=false;
                }
                moved=true;
                state.Advance(actor,settings,room,target);
                if(!state.flying)break;
            }
            if(moved)ActorPose.Select(actor,state.flying?"jump":"idle");
            return moved;
        }

        void Land()
        {
            flying=false;airTicks=falling=0;
        }

        void Advance(ActorState actor,RaiderSettings settings,RoomLayout room,Vector2? target)
        {
            const float velocityScale=30f/50;
            airTicks++;
            phase+=.0512f;
            var velocity=actor.Velocity;
            if(target.HasValue)
            {
                var delta=target.Value-actor.Position-Vector2.up*(Anatomy.Movement(actor).height*.5f);
                // Do not let the downward half of a hover cycle pin a takeoff to the floor.
                if(delta.sqrMagnitude<settings.hoverDistance*settings.hoverDistance &&
                    !(delta.y>0 && RaiderLegs.Standing(room,actor)))velocity*=.85f;
                else velocity+=delta.normalized*(settings.acceleration*Mathf.Min(1,delta.sqrMagnitude/4));
                velocity+=new Vector2(Mathf.Sin(phase),-2*Mathf.Cos(phase))*velocityScale;
                velocity=Vector2.ClampMagnitude(velocity,settings.walkSpeed);
            }
            else
            {
                velocity.x*=.85f;
                velocity.y=Mathf.Max(-10*velocityScale,velocity.y-velocityScale);
            }
            var hit=FlyerMotion.Step(actor,room,velocity,(actor.Velocity-velocity).magnitude*30+1,1f/30);
            if(target.HasValue)actor.facing=target.Value.x<actor.x?-1:1;
            if(hit.Floor && (target==null || airTicks>20 && target.Value.y<=actor.y+1.6f))Land();
        }
    }
}
