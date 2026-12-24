using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // UnitEncl replaces the held MovieClip, while the actual weapon still defines ammunition and damage.
    internal static class EnclaveGun
    {
        public const string RestKey="Original/Weapons/EnclaveGun1";
        public const string ShotKey="Original/Weapons/EnclaveGunShot";

        // visencl.emit, measured in AIR relative to the registration point. Unit.setWeaponPos uses half scY.
        public static readonly WeaponRig Rig=new() {id="visencl",muzzleX=39.35f/50,muzzleY=1f/50};
        public static Vector2 Anchor(ActorState actor)=>actor.BodyPosition+Vector2.up*(37.5f/50);

        public static bool Mounted(ActorState actor)=>actor is {player:false} && !string.IsNullOrEmpty(actor.actorType) &&
            ActorTypes.Get(actor.actorType).raider?.enclaveGun==true;
        public static WeaponRig Resolve(ActorState actor)=>Mounted(actor)?Rig:WeaponRigs.Get(actor.weapon);
    }
}
