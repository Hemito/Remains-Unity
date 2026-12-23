using System;
using UnityEngine;

namespace Remains.Domain
{
    // One level clock drives the renderer, manual reach, blast and projectile contact.
    [Serializable]
    public sealed class TrialTargetMotion
    {
        public float dx,dy;
        public int travel,wait;

        public void Validate(string id)
        {
            if(!float.IsFinite(dx) || !float.IsFinite(dy) || dx==0 && dy==0 || travel<=0 || wait<0)
                throw new InvalidOperationException($"Некорректный ход мишени {id}: ({dx}, {dy}), движение {travel}, пауза {wait}.");
        }

        public Vector2 Offset(double elapsed)
        {
            double fraction=MovingPlatformMotion.RoundTrip(elapsed,travel/30d,wait/30d,out _);
            return new Vector2(dx,dy)*(float)fraction;
        }
    }
}
