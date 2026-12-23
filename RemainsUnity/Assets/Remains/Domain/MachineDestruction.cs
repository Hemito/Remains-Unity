using UnityEngine;

namespace Remains.Domain
{
    // Unit.timerDie runs after the lethal hit. The owner advances it even though the boss can no longer be hit.
    public static class MachineDestruction
    {
        public const int Duration=150;
        public static bool Applies(ActorState actor)=>actor is {player:false,actorType:DroneCombat.Boss or "bossultra"};
        public static bool Pending(ActorState actor)=>Applies(actor) && actor.down && actor.health==0 && actor.creature?.breakup>0;

        public static void Begin(ActorState actor)
        {
            var pilot=actor.creature??=new NpcCreatureState();
            pilot.breakup=Duration;
            actor.Velocity=Vector2.zero;
        }

        public static bool Step(ActorState actor,float dt)
        {
            if(!Pending(actor) || dt<=0)return false;
            var pilot=actor.creature;
            double before=pilot.breakup;
            pilot.breakup=System.Math.Max(0,before-dt*30d);
            if(pilot.breakup<.00001)pilot.breakup=0;
            if(pilot.breakup>0 && System.Math.Ceiling(before/6)==System.Math.Ceiling(pilot.breakup/6))return false;
            actor.revision++;
            return true;
        }

        public static float Shake(float remaining)=>(Duration-Mathf.Clamp(remaining,0,Duration))/15f/50f;
        public static float Chance(int remaining)=>.3f-remaining/500f;
    }
}
