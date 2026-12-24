using System;

namespace Remains.Domain
{
    // Room-specific instructions follow the actor through ownership changes and revivals.
    [Flags]
    public enum NpcOrders { None=0, Sniper=1, KeepWeapon=2, IgnoreFootsteps=4, PlayerFaction=8, PreplacedBody=16, Quiet=32 }

    internal static class NpcPost
    {
        internal static bool PreplacedBody(ActorState actor)=>(actor.orders & NpcOrders.PreplacedBody)!=0;

        // Unit.F_PLAYER задаётся расстановкой. Перепрограммирование терминалом
        // отдельно меняет выбор целей турели, не меняя исходных параметров комнаты.
        internal static bool Guard(ActorState actor)=>(actor.orders & NpcOrders.PlayerFaction)!=0;
        internal static bool PlayerSide(ActorState actor)=>actor!=null &&
            (actor.player || actor.turretControl==TurretControl.Allied || Guard(actor));
        internal static bool HostileNpc(ActorState actor)=>actor!=null && !actor.player &&
            actor.turretControl==TurretControl.Normal && !Guard(actor);

        public static bool Sniper(ActorState actor)=>(actor.orders & NpcOrders.Sniper)!=0;
        // UnitRaider: weaponSkill=2. Same normalization as ProgressionCatalog.
        public static float Spread(ActorState actor)=>Sniper(actor)?1.01f/2.01f:1f;

        public static bool Keeps(ActorState actor,ItemStack item)=>actor!=null &&
            (actor.orders & NpcOrders.KeepWeapon)!=0 && item.weaponState!=null && actor.equippedWeaponItem==item.id;
    }
}
