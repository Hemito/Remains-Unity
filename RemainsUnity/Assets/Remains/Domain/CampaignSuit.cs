using System;
using Remains.Content;

namespace Remains.Domain
{
    // Graphic Update: eff alicorn, Pers.setParameters, UnitPlayer.actions.
    // These maps can only be entered after alicornArmor. The suit is a mission
    // effect, so it cannot be moved to another world in the character inventory.
    internal static class CampaignSuit
    {
        private static bool WornIn(string level)=>level is "pis" or "pis:back:1" or "thunder" or CampaignFinal.Reactor;
        public static bool Active(ActorState actor)=>actor is {player:true} && WornIn(actor.level);
        public static float Factor(ActorState actor,string id)=>Active(actor)?CampaignCatalog.Load().suit[id]:1;
        public static float Bonus(ActorState actor,string id)=>ProgressionCatalog.Original.SuitBonus(actor.progression,id);

        // stablePi4, UnitPlayer.alicornOn. Grant on the host at the first controlled
        // entry in the suit. A late participant gets their own restoration.
        public static bool Equip(WorldState world,ActorState actor)
        {
            if(actor is not {player:true,connected:true,down:false,level:"pis",health:>0} ||
                world.campaign?.conversations.Contains("alicornArmor")!=true)return false;
            var recipients=world.campaign.suitRecipients??=new();
            if(recipients.Contains(actor.id))return false;
            var profile=actor.progression??=new CharacterProgression();
            profile.stimulants?.effects.Clear();
            profile.stimulants?.dependence.Clear();
            var organs=actor.organs??=OrganHealth.FromRanks(profile);
            organs.Heal(0,OrganHealth.Full,OrganHealth.Full);
            organs.Sync(profile);
            ManaHealth.Restore(profile,ManaHealth.Maximum(profile));
            actor.radiation=actor.poison=0;
            actor.poisonElapsed=0;
            recipients.Add(actor.id);
            actor.revision++;
            WorldChanges.Mark(world,actor);
            return true;
        }

        // Preserve the fraction between missions. No healing by repeatedly changing maps.
        public static void Transfer(ActorState actor,string destination)
        {
            if(!actor.player || WornIn(actor.level)==WornIn(destination))return;
            float scale=CampaignCatalog.Load().suit["maxhp"];
            if(!WornIn(destination))
            {
                actor.shieldHealth=actor.shieldCooldown=0;
                CampaignArmory.Remove(actor);
                scale=1/scale;
            }
            actor.health*=scale;
            actor.radiation*=scale;
            actor.pendingSelfHealing*=scale;
        }

        public static bool Regenerate(ActorState actor,float seconds)
        {
            if(!Active(actor) || actor.down || actor.health<=0 || seconds<=0)return false;
            float limit=PlayerRadiation.HealthLimit(actor);
            if(actor.health>=limit)return false;
            actor.health=Math.Min(limit,actor.health+seconds*30*Bonus(actor,"alicornHeal"));
            return true;
        }
    }
}
