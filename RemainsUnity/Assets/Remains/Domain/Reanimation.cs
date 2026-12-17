using System;

namespace Remains.Domain
{
    public static class Reanimation
    {
        public const double Cooldown=360;
        public static bool Installed(ActorState actor)=>actor is {player:true} &&
            actor.progression?.installedModules.Contains("item:mod_reanim")==true;

        public static bool Ready(ActorState actor)=>Installed(actor) && actor.connected &&
            actor.progression.reanimationRemaining==0;
        public static string Title=>Remains.Content.GameLocalization.Text("item:mod_reanim[0]/n[0]",
            "Реанимационный модуль",nameof(Reanimation));

        public static bool Advance(ActorState actor,double delta)
        {
            if(!actor.connected || actor.progression==null || actor.progression.reanimationRemaining<=0 ||
                !double.IsFinite(delta) || delta<=0) return false;
            double before=actor.progression.reanimationRemaining;
            actor.progression.reanimationRemaining=Math.Max(0,before-delta);
            return Math.Ceiling(before)!=Math.Ceiling(actor.progression.reanimationRemaining);
        }

        public static bool TryRecover(ActorState actor)
        {
            if(actor is not {player:true,connected:true,down:true})return false;
            if(TryLastChance(actor))return true;
            if(!Ready(actor)) return false;
            Recover(actor,actor);
            return true;
        }

        // UnitPlayer.die checks the potion before the module. Only the host consumes the active effect.
        private static bool TryLastChance(ActorState actor)
        {
            var p=actor.progression;
            float heal=Stimulants.Add(p,"lastCh");
            if(heal<=0 || PlayerRadiation.HealthLimit(actor)<=0)return false;
            var after=Remains.Content.StimulantCatalog.Original.Get("post_chance");
            p.stimulants.effects.RemoveAll(e=>e.id=="potion_chance" || e.id==after.id);
            p.stimulants.effects.Add(new Stimulants.Active{id=after.id,rank=1,seconds=after.seconds});
            actor.down=false;
            OrganHealth.RestoreAfterDefeat(actor);
            actor.health=Math.Min(PlayerRadiation.HealthLimit(actor),1f+heal*.1f);
            actor.pendingSelfHealing=heal*.9f;
            ActorPose.Select(actor,"idle");
            actor.lifecycleSequence++;
            actor.revision++;
            return true;
        }

        internal static void Recover(ActorState owner,ActorState actor)
        {
            owner.progression.reanimationRemaining=Cooldown;
            if(owner!=actor) owner.revision++;
            actor.down=false;
            actor.pendingSelfHealing=0;
            OrganHealth.RestoreAfterDefeat(actor);
            PlayerRadiation.LimitAfterRevival(actor);
            actor.health=PlayerRadiation.HealthLimit(actor);
            ActorPose.Select(actor,"idle");
            actor.lifecycleSequence++;
            actor.revision++;
        }
    }
}
