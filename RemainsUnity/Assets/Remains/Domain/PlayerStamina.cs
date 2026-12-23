using System;
using Remains.Content;

namespace Remains.Domain
{
    public static class PlayerStamina
    {
        private const float RunPerSecond=.15f, RecoveryPerSecond=.06f, JumpCost=.10f, RunThreshold=.20f;
        public const double CombatSeconds=4;

        public static bool CanRun(ActorState actor)=>!actor.player || !actor.staminaExhausted || actor.stamina>RunThreshold;
        public static bool CanDash(ActorState actor)=>actor.player && actor.stamina>RunThreshold;
        public static bool DashEvasionActive(ActorState actor)=>actor is {player:true,down:false,dashCooldown:>2f/3f};
        public static bool InCombat(ActorState actor,double levelTime)=>
            actor.staminaCombatLevel==actor.level && levelTime<actor.staminaCombatUntil;

        public static void Step(ActorState actor,bool running,bool jumped,bool combat,float dt)
        {
            if(!actor.player || dt<=0) return;
            if(Stimulants.Scale(actor.progression,"stamRes")==0)
            {
                actor.stamina=0;
                actor.staminaExhausted=true;
                return;
            }
            if(actor.stamina>=1 && (!combat || !running && !jumped)) return;
            var (cost,recovery)=ProgressionCatalog.Original.StaminaMultipliers(actor.progression);
            if(combat && jumped && actor.stamina>-.10f) actor.stamina-=JumpCost*cost;
            if(running)
            {
                if(combat && actor.stamina>0) actor.stamina=Math.Max(0,actor.stamina-RunPerSecond*cost*dt);
                if(actor.stamina<=0) actor.staminaExhausted=true;
            }
            else
            {
                actor.stamina=Math.Min(1,actor.stamina+RecoveryPerSecond*recovery*dt);
                if(actor.stamina>RunThreshold) actor.staminaExhausted=false;
            }
        }

        public static void SpendDash(ActorState actor,bool combat)
        {
            if(!combat) return;
            actor.stamina-=.20f*ProgressionCatalog.Original.StaminaMultipliers(actor.progression).cost;
            if(actor.stamina<=0) actor.staminaExhausted=true;
        }
    }
}
