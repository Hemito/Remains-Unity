using System;
using UnityEngine;

namespace Remains.Domain
{
    // Bullet.step subdivides one AIR tick by the larger velocity component.
    // The local contact authority shares one countdown across shots at this hull.
    internal sealed class ThunderHullTrace
    {
        internal int Remaining {get;private set;}=20;
        const double Epsilon=.0001;
        double first,last,span,offset;

        internal void Reset()=>Remaining=20;

        internal static double Stride(float speed,Vector2 direction,float scale)
        {
            double tick=speed/30d;
            double pixels=tick*(ThunderFlight.Pixels/scale);
            double component=Math.Max(Math.Abs(direction.x),Math.Abs(direction.y));
            return tick/(Math.Floor(component*pixels/9)+1);
        }

        // Only the flight step can advance the countdown. Repeated anatomy, audio,
        // prediction and sorting queries read the same fraction without side effects.
        internal void Prepare(ActorState actor,AttackEvent attack,LinearProjectilePath path)
        {
            span=0;
            attack.hullSample=0;
            if(actor is not {id:CampaignFinal.ShipId,down:false} || actor.level!=attack.level ||
                ThunderFlight.Of(actor) is not {} ship || !attack.sourcePlayer || path.StepEnd<=path.Traveled)return;
            attack.hullSample=-1;
            var bounds=ship.VisibleHull(actor);
            if(bounds.width<=0 || bounds.height<=0 ||
                SurfaceContact.Entry(bounds,attack.Origin,attack.End) is not float enter ||
                SurfaceContact.Entry(bounds,attack.End,attack.Origin) is not float reverse)return;

            double stride=Stride(path.Speed,path.Direction,ship.Scale);
            offset=path.Traveled/stride;
            span=(path.StepEnd-path.Traveled)/stride;
            first=Math.Max(Math.Floor(offset+Epsilon)+1,Math.Ceiling(offset+span*enter-Epsilon));
            last=Math.Floor(offset+span*(1-reverse)+Epsilon);
            double sample=first+Remaining-1;
            if(sample<=last)attack.hullSample=Mathf.Clamp01((float)((sample-offset)/span));
        }

        // A turret or another target can stop a bullet before it reaches the planned sample.
        internal void Finish(AttackEvent attack,float stop)
        {
            if(span<=0)return;
            double end=Math.Min(last,Math.Floor(offset+span*stop+Epsilon));
            span=0;
            if(end<first)return;
            Remaining-=(int)(end-first+1);
            if(Remaining<=0)
                Remaining=10+(int)(30*EquippedArmorProtection.Roll("thunder-hull-v1",attack.id,CampaignFinal.ShipId));
        }
    }
}
