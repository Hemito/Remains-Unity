using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // UnitThunderHead.control and emit. Only the server issues new units. A destroyed
    // drone does not restore its entry in kol_emit, even if the ship changes owner.
    internal sealed class ThunderEscort
    {
        // Scripted rooms spawn an unscaled boss. Its current health can already be
        // reduced on load, so read the original maximum from the authored unit.
        private readonly CreatureEntry escort;
        private readonly float baseHealth;
        internal ThunderEscort(CreatureCatalog catalog)
        {
            escort=catalog.Require(DroneCombat.Escort);
            baseHealth=catalog.Require("thunderhead").spawn.InitialHealth;
            if(baseHealth<=0)throw new InvalidOperationException("Нет начальной прочности в каталоге thunderhead.");
        }

        public bool Step(WorldState world,IReadOnlyList<ActorState> players,System.Random random)
        {
            if(world.campaign==null || world.Find(CampaignFinal.ShipId) is not {down:false,health:>0} ship ||
                ThunderFlight.Of(ship) is not {} flight)return false;
            var sky=flight.Sky;
            if(ThunderBattery.Target(ship,sky,players)==null)return false;
            float max=ship.factoryEnemy?.maxHealth??baseHealth;
            int issued=world.campaign.thunderEscorts;
            // Normal difficulty starts at 5 of 15, with a strict threshold.
            if((max-(double)ship.health)*15<=max*(5+issued))return false;
            float margin=sky.width*200/5760;
            var center=ThunderFlight.Center(ship);
            var position=new Vector2(Mathf.Clamp(center.x,sky.xMin+margin,sky.xMax-margin),
                Mathf.Clamp(center.y,sky.yMin+margin,sky.yMax-margin));
            var state=new DroneCombat {airWing=new DroneCombat.AirWing(sky,ThunderBattery.Gun(random.Next(1,7)))};
            DroneEncounter.Spawn(world,ship,issued+1,escort,position,state);
            world.campaign.thunderEscorts++;
            return true;
        }
    }
}
