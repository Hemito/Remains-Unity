using System;
using Remains.Content;

namespace Remains.Domain
{
    // UnitPlayer.damage rolls twice. Both peers can reproduce the effect from the accepted impact.
    public static class PsychicEffects
    {
        public static int MaximumDuration(StimulantCatalog.Effect spec)=>spec.id switch
        { "disorient"=>30, "fetter"=>CurseEffects.BindingSeconds, _=>spec.seconds };

        public static void Apply(ActorState actor,string id,int seconds=0)
        {
            var spec=StimulantCatalog.Original.Get(id);
            if(!actor.player || !spec.Mental || seconds<0 || seconds>MaximumDuration(spec))
                throw new InvalidOperationException($"Некорректный пси-эффект {id} на {actor.id}, время {seconds}.");
            var profile=actor.progression??=new CharacterProgression();
            var state=profile.stimulants??=new Stimulants();
            state.effects.RemoveAll(effect=>effect.id==id);
            state.effects.Add(new Stimulants.Active {id=id,rank=1,seconds=seconds>0?seconds:spec.seconds});
        }

        public static string Kind(string hit,string target)=>
            EquippedArmorProtection.Roll("psy-horror",hit,target)<.33f?"horror":
            EquippedArmorProtection.Roll("psy-vote",hit,target)<.5f?"vote":"disorient";

        public static void Contact(ActorState actor,string attack)
        {
            actor.psyHit=attack;
            Apply(actor,Kind(attack,actor.id));
        }

        // Host owns the profile clock. A later owner snapshot must not reset that clock.
        public static void Accept(ActorState previous,ActorState incoming)
        {
            string hit=incoming.psyHit;
            if(hit==previous.psyHit)return;
            if(!previous.player || string.IsNullOrEmpty(hit) || !incoming.resolvedAttacks.Contains(hit) ||
                previous.resolvedAttacks.Contains(hit))
            {
                incoming.psyHit=previous.psyHit;
                return;
            }
            Apply(incoming,Kind(hit,incoming.id));
        }
    }
}
