using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    public static class VerticalMotion
    {
        // Integrate a bounded sustained ascent followed by a ballistic segment.
        public static float Step(ActorState actor,bool launch,bool held,float dt,MovementSettings settings,float gravityScale=1f)
        {
            if(launch)
            {
                actor.vy=settings.jumpSpeed;
                if(RatForm.Active(actor))actor.vy=Stimulants.Add(actor.progression,"jumpdy")*30f/50;
                else if(actor.player && actor.progression!=null)
                {
                    var catalog=ProgressionCatalog.Original;
                    actor.vy*=catalog.JumpSpeedMultiplier(actor.progression)+catalog.LegTraumaMotion(actor.progression).jumpDelta;
                }
                actor.jumpSupportRemaining=held?settings.jumpSupportSeconds:0;
            }
            if(!held || actor.vy<=0) actor.jumpSupportRemaining=0;
            float supported=Mathf.Min(Mathf.Max(0,actor.jumpSupportRemaining),dt);
            actor.jumpSupportRemaining=Mathf.Max(0,actor.jumpSupportRemaining-supported);
            float ballistic=dt-supported;
            if(gravityScale==1f)
            {
                float normal=actor.vy*dt-.5f*settings.actorGravity*ballistic*ballistic;
                actor.vy-=settings.actorGravity*ballistic;
                return normal;
            }
            float acceleration=-settings.actorGravity*gravityScale;
            // Unit: both signs of a gravity field use maxdy / ddy = 20 frames.
            // Preserve momentum acquired before entering the field.
            if(acceleration!=0)
            {
                float cap=acceleration*(20f/30f);
                ballistic=Mathf.Min(ballistic,Mathf.Max(0,(cap-actor.vy)/acceleration));
                if(gravityScale<0 && actor.player)actor.vx*=Mathf.Pow(.8f,30f*dt);
            }
            float distance=actor.vy*dt+acceleration*ballistic*(dt-supported-.5f*ballistic);
            actor.vy+=acceleration*ballistic;
            return distance;
        }
    }
}
