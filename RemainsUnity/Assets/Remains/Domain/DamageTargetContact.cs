using System;

namespace Remains.Domain
{
    // Contact at the authoritative damage decision, independent of render pose and sampled foot artwork.
    public readonly struct DamageTargetContact
    {
        public readonly bool Grounded,InWater,OnLadder;
        public DamageTargetContact(bool grounded,bool inWater,bool onLadder)
        {Grounded=grounded;InWater=inWater;OnLadder=onLadder;}
        public float ElectricMultiplier=>Grounded || InWater || OnLadder?1:.5f;
        public static DamageTargetContact InRoom(ActorState target,RoomLayout room)
        {
            if(target==null || room==null) throw new ArgumentException("Контакт цели требует актёра и геометрию локации.");
            var hull=Anatomy.Movement(target);
            bool grounded=target.vy<=0 && ActorTerrainMotion.Supported(room,hull,target.Position);
            return new DamageTargetContact(grounded,inWater:room.WaterAt(target.Position,hull.height)!=WaterDepth.Dry,onLadder:target.climbing);
        }
    }
}
