using System;
using Remains.Content;

namespace Remains.Domain
{
    // UnitPlayer.keyDef and Spell.cast_mshit. The owner pays for the cast, as for flight.
    internal static class CampaignShield
    {
        internal static bool Cast(ActorState actor)
        {
            if(!CampaignSuit.Active(actor) || ActorSessionRules.IsPassive(actor) || actor.health<=0 ||
                RatForm.Active(actor) || actor.progression==null || actor.shieldCooldown>0)return false;
            var data=CampaignCatalog.Load();
            var rules=ProgressionCatalog.Original;
            float cost=rules.SpellManaMultiplier(actor.progression)*CampaignSuit.Factor(actor,"allDManaMult");
            float magic=Math.Min(999,data.shieldMagic*cost)*(ActorState.MaxMana/1000f);
            float mana=data.shieldMana*cost;
            if(actor.mana<magic || ManaHealth.Current(actor.progression)<mana)return false;
            actor.mana-=magic;
            ManaHealth.OwnerSpend(actor,mana);
            actor.spendingMovementMana=true;
            actor.shieldHealth=CampaignSuit.Bonus(actor,"alicornShitHP");
            actor.shieldCooldown=(float)Math.Round(data.shieldDelay*30*rules.SpellDelayScale(actor.progression),
                MidpointRounding.AwayFromZero)/30;
            return true;
        }

        // UnitPlayer.actions drains only the last 200 units. Intact fields have no time limit.
        internal static bool Advance(ActorState actor,float seconds)
        {
            if(seconds<=0 || actor.shieldCooldown<=0 && actor.shieldHealth<=0)return false;
            float old=actor.shieldCooldown;
            actor.shieldCooldown=Math.Max(0,old-seconds);
            if(actor.shieldHealth is >0 and <200)
            {
                actor.shieldHealth=Math.Max(0,actor.shieldHealth-6*seconds);
                return true;
            }
            return Math.Ceiling(old)!=Math.Ceiling(actor.shieldCooldown);
        }
    }
}
