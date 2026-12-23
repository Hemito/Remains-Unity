using UnityEngine;

namespace Remains.Domain
{
    // Location.budilo uses the true source for audibility and an approximate position for memory.
    public static class SirenPulse
    {
        public static HearingResult Listen(NpcPerception policy,ActorState listener,string pulseId,string level,Vector2 origin,float volume=1.5f)
        {
            float Offset(string axis)=>Mathf.Min(8,10*volume)*((float)EquippedArmorProtection.Roll(axis,pulseId,listener.id)-.5f);
            return policy.Listen(listener,listener.perception,level,origin,volume,
                new Vector2(Offset("alarm-x"),Offset("alarm-y")));
        }
    }
}
