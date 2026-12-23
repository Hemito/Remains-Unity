using System;
using UnityEngine;

namespace Remains.Domain
{
    // Bullet.explosion sets expl_t to 110 after the first hit. Bullet.actions decrements
    // before comparing expl_t % 10 == 1, so the subsequent ticks are 9, 19, ... 109.
    [Serializable]
    public sealed class GasPulse
    {
        public const string Acid="impact-zombiacid-0",Venom="impact-zombivenom-0",Pink="impact-zombipink-0";
        public const string Ultra="impact-robogas-0";
        public const string DeathPink="zombie8-blast";
        public int Count=>impact.weapon==DeathPink?15:12;
        public AttackEvent impact;
        public double started;
        public int next;
        public static bool Handles(string id)=>id is Acid or Venom or Pink or DeathPink or Ultra;
        public static bool Repeated(AttackEvent attack)=>Handles(attack.weapon) && attack.id.StartsWith("gas:",StringComparison.Ordinal);
        public static bool Cloud(AttackEvent attack)=>attack.weapon is Venom or Pink or DeathPink or Ultra || Repeated(attack);

        public bool Due(double time)=>next<Count && (time-started)*30d+1e-7>=next*10-1;
        public AttackEvent Take(double time)
        {
            if(!Due(time))return null;
            if(next++==0)return impact;
            return new AttackEvent {id="gas:"+(next-1)+":"+impact.id,weapon=impact.weapon,
                level=impact.level,attacker=impact.attacker,sourcePlayer=impact.sourcePlayer,sourceOwner=impact.sourceOwner,
                factoryEnemy=impact.factoryEnemy,originX=impact.originX,originY=impact.originY,endX=impact.endX,endY=impact.endY};
        }

        public static float Distance(ActorState actor,AttackEvent attack)=>
            Vector2.Distance(actor.BodyPosition+Vector2.up*(Anatomy.Movement(actor).height*.5f),attack.End);
        public static bool Touches(ActorState actor,AttackEvent attack,RoomLayout room)
        {
            if(!AttackScope.Includes(attack,actor) || actor.health<=0 || Distance(actor,attack)>=ExplosionRules.Radius(attack))return false;
            return attack.weapon!=Acid || DamageTargetContact.InRoom(actor,room).Grounded;
        }
    }
}
