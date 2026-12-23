using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // Every viewer has their own infrared state. Only the cast and the flash counter are shared.
    internal struct AlicornCloak
    {
        private string id;
        private int flashes;
        private double time;
        private float alpha;

        internal float Sample(ActorState actor,bool infrared,double now)
        {
            var mind=actor.creature?.alicorn;
            if(mind is {arrival:>0} && !actor.down)return 1-Mathf.Clamp01(mind.arrival)*30f/31;
            bool cloaked=mind is {cloak:>0} && !actor.down && actor.health>0;
            if(id!=actor.id)
            {
                id=actor.id;
                alpha=cloaked?0:1;
                time=now;
                flashes=mind?.flashes??0;
            }
            float elapsed=(float)System.Math.Max(0,now-time);
            time=now;
            bool shooting=flashes!=(mind?.flashes??0);
            flashes=mind?.flashes??0;
            if(infrared || actor.down || actor.health<=0)return alpha=1;
            if(cloaked && shooting)return alpha=.5f;
            float target=!cloaked?1:Mathf.Abs(actor.vx)>1.2f || Mathf.Abs(actor.vy)>1.2f?.05f:0;
            return alpha=Mathf.MoveTowards(alpha,target,1.5f*elapsed);
        }

        public static void Apply(SpriteRenderer renderer,float opacity)
        {
            var tint=renderer.color;
            if(tint.a==opacity)return;
            tint.a=opacity;
            renderer.color=tint;
        }
    }
}
