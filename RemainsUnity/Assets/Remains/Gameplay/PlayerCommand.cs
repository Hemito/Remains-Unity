using UnityEngine;

namespace Remains.Gameplay
{
    public enum PipShortcut { None,Items,Status,Skills,Health,Map,Quests }

    // Commands contain intent only; both devices and automated scenarios use this contract.
    public struct PlayerCommand
    {
        public Vector2 movement, aim;
        public Vector2 pointer;
        public bool hasPointer,lookAhead;
        public PipShortcut pip;
        public bool fullScreen,cycleZoom,quickUnlock,manaPotion,useItem;
        public int itemStep,wheel;
        public bool hasAim, jump, jumpHeld, sprint, fire, revive, telekinesis, grenade, heal, inventory, interact, reload, menu;
        public bool strike; // a body strike: a punch, with sprint a kick
        public bool teleport,dash,sats,planClick,planUndo;
        public string weapon; // Legacy definition command for v0 actors.
        public string weaponItem,weaponShortcut;
        public bool shortcutWholeStack;
        public bool throwWholeStack,tossHeld;
        public bool WantsHeldToss=>tossHeld && hasAim && !fire && !grenade && !strike && !telekinesis &&
            !menu && !inventory && !sats && !interact && !teleport;
    }
}
