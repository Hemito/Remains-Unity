using System;

namespace Remains.Domain
{
    // Unit.inWater uses both shallow and deep water. Each local body has one active-time clock.
    public sealed class WaterContact
    {
        public readonly struct Dose
        {
            public readonly string type;
            public readonly float amount;
            public readonly int ticks;
            public Dose(string type,float amount,int ticks=1){this.type=type;this.amount=amount;this.ticks=ticks;}
        }

        string actorId,level;
        int generation,lifecycle;
        double remaining;
        public Dose Advance(RoomLayout room,ActorState actor,WaterDepth depth,float elapsed)
        {
            if(actorId!=actor.id || level!=actor.level || generation!=actor.generation || lifecycle!=actor.lifecycleSequence)
            {
                actorId=actor.id;level=actor.level;generation=actor.generation;lifecycle=actor.lifecycleSequence;
                remaining=0;
            }
            remaining-=elapsed;
            if(actor.down || actor.health<=0 || depth==WaterDepth.Dry || room.waterDamageAt==null)
            {
                remaining=Math.Max(0,remaining);
                return default;
            }
            if(remaining>=0)return default;
            var dose=room.waterDamageAt(actor.Position);
            if(dose.amount<=0){remaining=0;return default;}
            // Hit immediately on entry and every 30 source frames thereafter.
            int ticks=(int)Math.Ceiling(-remaining);
            remaining+=ticks;
            return new Dose(dose.type,dose.amount,ticks);
        }
    }
}
