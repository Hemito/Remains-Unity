using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    // One entry per unconfirmed parent shot. All equipped spells share the same two reserves.
    public sealed class OwnerCastBudget
    {
        private readonly Dictionary<string,(float mana,float strength)> pending=new();
        private string actorId,level;
        private int generation,lifecycle;
        private float reported;
        private double acknowledged;

        public void Clear()
        {
            pending.Clear();
            actorId=null;
        }

        public void Report(ActorState actor)
        {
            actorId=actor.id;
            generation=actor.generation;
            lifecycle=actor.lifecycleSequence;
            level=actor.level;
            reported=actor.mana;
            acknowledged=actor.telekineticThrowManaSpent;
        }

        public void Reserve(string id,ActorState actor,WeaponDefinition weapon,bool training)
        {
            pending.Add(id,(WeaponAmmunition.ShotManaCost(actor,weapon),
                weapon.CastFromHorn && !training?WeaponAmmunition.ShotMagicCost(actor,weapon):0));
        }

        public void Finish(string id)=>pending.Remove(id);

        // CanSpendShot has already checked the live balances. Do not spend anything locally.
        public bool CanReserve(ActorState actor,WeaponDefinition weapon)
        {
            if(pending.Count==0 || weapon.manaCost<=0)return true;
            float mana=actor.mana;
            float strength=weapon.CastFromHorn?ManaHealth.Current(actor.progression):0;
            foreach(var cost in pending.Values)
            {
                mana-=cost.mana;
                strength-=cost.strength;
            }
            return WeaponAmmunition.CanPayMana(actor,weapon,mana) &&
                (!weapon.CastFromHorn || strength>=WeaponAmmunition.ShotMagicCost(actor,weapon));
        }

        // If the previous reliable report already covers the cast, keep the normal replication cadence.
        public bool NeedsReport(ActorState actor,WeaponDefinition weapon)
        {
            if(weapon.manaCost<=0)return false;
            if(actorId!=actor.id || level!=actor.level || generation!=actor.generation ||
                lifecycle!=actor.lifecycleSequence || acknowledged>actor.telekineticThrowManaSpent)return true;
            float available=WeaponAmmunition.ManaAfterHostDebits(reported,acknowledged,actor.telekineticThrowManaSpent);
            foreach(var cost in pending.Values)available-=cost.mana;
            return !WeaponAmmunition.CanPayMana(actor,weapon,available);
        }
    }
}
