using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // UnitAnt.control chooses a burst once per decision, independently of the weapon cadence.
    public static class FireAnt
    {
        public const string Type="ant3",Weapon="weapon:antfire:grade:0";
        const string Breath="breath",Chase="chase";

        public static bool Breathing(ActorState actor,ActorState target,bool visible,bool swimming,float dt,System.Random random)
        {
            var state=actor.creature??=new NpcCreatureState();
            state.timer=Mathf.Max(0,state.timer-dt);
            if(!visible || target==null || !target.connected || target.down || target.level!=actor.level || swimming)
            {
                state.mode=Chase;
                return false;
            }
            if(state.timer<=0)
            {
                state.timer=random.Next(40,90)/30f;
                state.mode=Mathf.Abs(target.x-actor.x)<2.4f && Mathf.Abs(target.y-actor.y)<1.6f &&
                    random.NextDouble()<.7?Breath:Chase;
            }
            return state.mode==Breath;
        }

        public static RangedWeaponPose Mouth(ActorState actor,float angle)=>
            new(NpcNaturalAttack.Origin(actor),angle,actor.facing<0,WeaponRigs.Get(Weapon));

        public static AttackEvent Shot(ActorState actor,ActorState target)
        {
            if(actor.attackCooldown>0)return null;
            var delta=target.BodyPosition+Vector2.up*PhoenixTarget.AimHeight(target,ActorTypes.Get(actor.actorType).perception.targetHeight)-NpcNaturalAttack.Origin(actor);
            if(delta.sqrMagnitude<.000001f)return null;
            var pose=Mouth(actor,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
            var end=pose.Muzzle+pose.Direction;
            actor.attackCooldown=WeaponCatalog.Get(Weapon).cooldown;
            return new AttackEvent {id=Guid.NewGuid().ToString("N"),attacker=actor.id,level=actor.level,weapon=Weapon,
                factoryEnemy=FactoryEnemyScaling.Capture(actor.factoryEnemy),originX=pose.Muzzle.x,originY=pose.Muzzle.y,
                endX=end.x,endY=end.y,rangedPose=pose.Capture(actor)};
        }
    }
}
