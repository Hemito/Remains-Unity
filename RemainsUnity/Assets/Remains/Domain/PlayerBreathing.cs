using System;
using UnityEngine;

namespace Remains.Domain
{
    public static class PlayerBreathing
    {
        public const float Capacity=1000;
        public static int Remaining(ActorState actor)=>Mathf.CeilToInt((Capacity-actor.oxygenSpent)*.1f);

        // Only the owner integrates active game time. Return seconds spent without air this step.
        public static float Step(ActorState actor,WaterDepth depth,float elapsed)
        {
            if(!float.IsFinite(elapsed) || elapsed<0 || !float.IsFinite(actor.oxygenSpent) ||
                actor.oxygenSpent<0 || actor.oxygenSpent>Capacity)
                throw new InvalidOperationException($"Некорректный запас воздуха {actor.id}: {actor.oxygenSpent}, шаг {elapsed}.");
            if(!actor.player || actor.down || !actor.connected || elapsed==0)return 0;
            if(depth!=WaterDepth.Swimming)
            {
                actor.oxygenSpent=Mathf.Max(0,actor.oxygenSpent-elapsed*300);
                return 0;
            }
            float use=30*(EquippedArmorProtection.Profile(actor)?.OxygenUse??1)*Stimulants.Scale(actor.progression,"h2oPlav");
            if(use==0)return 0;
            float left=(Capacity-actor.oxygenSpent)/use;
            actor.oxygenSpent=Mathf.Min(Capacity,actor.oxygenSpent+use*elapsed);
            return Mathf.Max(0,elapsed-left);
        }
    }
}
