using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    public static class SwimmingMotion
    {
        public static float Horizontal(float speed,float input,float dt,MovementSettings settings,float multiplier)
        {
            float target=Mathf.Clamp(input,-1,1)*settings.walkSpeed*.75f*multiplier;
            return Mathf.MoveTowards(speed,target,settings.groundAcceleration*.3f*multiplier*dt);
        }

        public static float Vertical(ActorState actor,float input,bool ascend,float dt,MovementSettings settings,float multiplier)
        {
            actor.jumpSupportRemaining=0;
            // Each original 1/30 s step applies the stroke, gravity and 0.8 drag.
            // Integrate the equivalent exponential so the stroke works at any simulation rate.
            const float damping=6.6943065f; // -30 * ln(0.8)
            float stroke=ascend || input>.1f?1f:input<-.1f?-.5f:0;
            float gravity=settings.actorGravity*Stimulants.Scale(actor.progression,"ddyPlav");
            float terminal=(settings.groundAcceleration*.5f*multiplier*stroke-gravity)*(4f/30f);
            float difference=actor.vy-terminal;
            float decay=Mathf.Exp(-damping*dt);
            actor.vy=terminal+difference*decay;
            return terminal*dt+difference*(1-decay)/damping;
        }
    }
}
