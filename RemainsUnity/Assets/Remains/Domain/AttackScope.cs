namespace Remains.Domain
{
    public static class AttackScope
    {
        // The airborne formation shares a faction. The shooter can already be gone when its rocket explodes.
        private static bool SameFormation(AttackEvent attack,ActorState target)=>
            (target.id==CampaignFinal.ShipId || target.actorType==DroneCombat.Escort) &&
            (attack.attacker==CampaignFinal.ShipId || attack.attacker?.StartsWith(CampaignFinal.ShipId+":drone:",System.StringComparison.Ordinal)==true);

        public static bool CanAffect(AttackEvent attack,ActorState target,bool friendlyFire) =>
            Includes(attack,target) && !SameFormation(attack,target) && (target.id!=attack.attacker || Remains.Content.WeaponCatalog.IsExplosive(attack.weapon)) &&
            (!NpcNaturalAttack.IsNatural(attack) || target.id==attack.naturalAttackTarget) &&
            // Unit.transp: контакт с невосприимчивым некросом не останавливает снаряд.
            (target.actorType!=NpcCreatureBehaviours.Necros ||
                Remains.Content.ActorTypes.Get(target.actorType).DamageMultiplier(DamageTypes.Of(attack))>0) &&
            (!target.player || !attack.sourcePlayer || target.id==attack.attacker || friendlyFire);

        // An event belongs to its origin level even after the source actor travels.
        public static bool Includes(AttackEvent attack, ActorState target) =>
            ActorPresence.IsPresent(target) && !ActorPresence.Hidden(target) && !string.IsNullOrEmpty(attack.level) && attack.level == target.level;
    }
}
