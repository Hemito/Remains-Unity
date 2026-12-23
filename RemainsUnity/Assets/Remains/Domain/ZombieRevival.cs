using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitZombie.control and Unit.die. HP stays at zero while the body can still be destroyed.
    [Serializable]
    public sealed class ZombieRevival
    {
        public const string Sound="Original/Audio/zombie_res";
        public int fallSequence;
        public double ticks=300;
        public float integrity,maximum;
        public static bool Pending(ActorState actor)=>actor is {player:false,down:true,health:0} && actor.creature?.revival!=null;
        public static bool Damageable(ActorState actor)=>actor.health>0 || Pending(actor);
        public static bool Rising(ActorState actor)=>Pending(actor) && actor.creature.revival.ticks<20;

        public static bool Eligible(ActorState actor)=>!actor.player &&
            ActorTypes.Get(actor.actorType).raider?.resurrects==true &&
            !MinistrySummons.IsChild(actor.id) && actor.id?.Contains(":wave:")!=true;

        public static void Fall(ActorState actor,float excess,string type,string hit)
        {
            if(!Eligible(actor))return;
            float max=actor.factoryEnemy?.maxHealth??CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth;
            var revival=new ZombieRevival {maximum=max,integrity=2*max,fallSequence=actor.damageSequence};
            if(!revival.Destroyed(actor,excess,type,hit))
                (actor.creature??=new NpcCreatureState()).revival=revival;
        }

        bool Destroyed(ActorState actor,float damage,string type,string hit)
        {
            integrity-=damage;
            return integrity<=0 || type is DamageTypes.Plasma or DamageTypes.Acid or DamageTypes.Astral or
                DamageTypes.Friendly or DamageTypes.Cryo ||
                type==DamageTypes.Laser && EquippedArmorProtection.Roll("zombie-burn",hit,actor.id)<.5f;
        }

        public static bool Finish(ActorState actor,float amount,string type,string id)
        {
            actor.resolvedAttacks.Add(id);
            actor.revision++;
            if(amount>0)
            {
                actor.damageSequence++;
                if(actor.creature.revival.Destroyed(actor,amount,type,id))actor.creature.revival=null;
            }
            return true;
        }

        // Only the simulation owner advances the clock. Publish whole seconds, warning and rise.
        public static bool Step(ActorState actor,float seconds)
        {
            if(!Pending(actor) || seconds<=0)return false;
            var state=actor.creature.revival;
            double before=state.ticks;
            state.ticks-=seconds*30d;
            if(state.ticks<=1.00001)
            {
                actor.health=state.maximum;
                actor.down=false;
                actor.creature.revival=null;
                actor.creature.mode=null;
                actor.creature.timer=0;
                actor.climbing=actor.crouched=false;
                actor.stunRemaining=0;
                actor.attackCooldown=0;
                ActorPose.Restart(actor,"idle");
            }
            else if(before>=20 && state.ticks<20)
            {
                ActorPose.Restart(actor,"down");
                actor.poseTime=Mathf.Floor((float)state.ticks)/30f;
            }
            else if(!(before>25 && state.ticks<=25) && Math.Ceiling(before/30)==Math.Ceiling(state.ticks/30))return false;
            actor.revision++;
            return true;
        }
    }
}
