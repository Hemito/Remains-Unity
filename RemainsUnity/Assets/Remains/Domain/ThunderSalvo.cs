using System;
using UnityEngine;

namespace Remains.Domain
{
    // Weapon.shoot freezes celX/Y at launch. Bullet.run tests the rectangle after each
    // substep, so a straight rocket can resolve these rolls once on its owner.
    internal static class ThunderSalvo
    {
        internal const string Weapon="weapon:ttweap4:grade:0";
        internal static float Distance(AttackEvent shot,Vector2 aim,float scale,System.Random random)
        {
            float pixel=scale/ThunderFlight.Pixels;
            var box=new Rect(aim.x-50*pixel,aim.y-200*pixel,100*pixel,400*pixel);
            if(SurfaceContact.Entry(box,shot.Origin,shot.End) is not float enter ||
                SurfaceContact.Entry(box,shot.End,shot.Origin) is not float reverse)return 0;
            var delta=shot.End-shot.Origin;
            float range=delta.magnitude;
            double step=ThunderHullTrace.Stride(shot.speed,delta.normalized,scale);
            int last=(int)Math.Min(Math.Floor(range/step),Math.Ceiling((1-reverse)*range/step)+1);
            for(int i=Math.Max(1,(int)Math.Floor(enter*range/step));i<=last;i++)
            {
                float distance=(float)(i*step);
                var offset=shot.Origin+delta.normalized*distance-aim;
                if(Mathf.Abs(offset.x)<50*pixel && Mathf.Abs(offset.y)<200*pixel &&
                    random.NextDouble()<.3)return distance;
            }
            return 0;
        }
    }
}
