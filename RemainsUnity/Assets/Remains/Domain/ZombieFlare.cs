using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitZombie.superSila, ss=5. The radiation lasts 45 ticks. Healing is a single pulse.
    public static class ZombieFlare
    {
        public static bool Active(ActorState actor)=>actor.creature?.mode==ZombieBrain.FlareMode;

        public static bool Started(ActorState source,bool wasActive,out float radius,out float amount)
        {
            radius=amount=0;
            if(wasActive || !Active(source) || source.player || source.down || source.health<=0)return false;
            var type=ActorTypes.Get(source.actorType);
            if(type.behavior!=NpcCreatureBehaviours.Zombie || type.raider.zombieSuper!=5)return false;
            radius=type.radiationAura.Radius(true);
            amount=30*(1+.16f*(source.factoryEnemy?.enemyLevel??0));
            return true;
        }

        public static bool Heal(ActorState target,string owner,string level,Rect room,Vector2 origin,
            float radius,float amount,CreatureCatalog catalog)
        {
            if(target.player || target.down || target.health<=0 || target.owner!=owner || string.IsNullOrEmpty(owner) ||
                target.level!=level || !room.Contains(target.Position))return false;
            float distance=Vector2.Distance(origin,target.Position);
            if(distance>=radius || ActorTypes.Get(target.actorType).behavior!=NpcCreatureBehaviours.Zombie)return false;
            float limit=target.factoryEnemy==null?catalog.Require(target.actorType).spawn.InitialHealth:target.factoryEnemy.maxHealth;
            if(target.health>=limit)return false;
            target.health=Mathf.Min(limit,target.health+amount*(1-distance/radius));
            target.revision++;
            return true;
        }
    }
}
