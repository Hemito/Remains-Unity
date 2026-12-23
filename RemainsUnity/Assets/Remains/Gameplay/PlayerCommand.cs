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
        public bool hasAim, jump, jumpHeld, sprint, careful, fire, revive, telekinesis, grenade, heal, inventory, interact, reload, menu;
        public bool strike; // a body strike: a punch, with sprint a kick
        public bool defend,teleport,dash,sats,planClick,planUndo;
        public string weapon; // Legacy definition command for v0 actors.
        public string weaponItem,weaponShortcut;
        public bool shortcutWholeStack;
        public bool throwWholeStack,tossHeld;
        // UnitPlayer.control permits movement and the return command in the small form.
        internal void RestrictToSmallForm()
        {
            interact=revive=quickUnlock=telekinesis=fire=grenade=reload=tossHeld=defend=teleport=dash=sats=false;
            weapon=weaponItem=weaponShortcut=null;
            itemStep=wheel=0;
            useItem=manaPotion=heal=false;
        }
        public bool WantsHeldToss=>tossHeld && hasAim && !fire && !grenade && !strike && !telekinesis &&
            !menu && !inventory && !sats && !interact && !teleport && !defend;
    }
}
