using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    public static class CreatureSpells
    {
        static bool IsSpit(string id)=>BloatCombat.IsShot(id) || id is ZombieBrain.Pink or ZombieBrain.Necro;
        static string GhoulShot(ActorState actor)=>ZombieBrain.Projectile(ActorTypes.Get(actor.actorType).raider?.zombieSuper??0);
        public static bool IsSpell(string id)=>id is GutsyAttack.Flame or DroneCombat.Laser or DroneCombat.Plasma or DroneCombat.Spark || IsSpit(id) || id==NecromancerCombat.Bolt || AlicornCombat.Spell(id);
        public static bool Allows(ActorState actor,string id)=>id==GutsyAttack.Flame?
            GutsyAttack.Armed(actor) && !actor.down && actor.health>0 && !ActorPresence.Hidden(actor) : ThunderBattery.IsGun(id)?
            actor is {actorType:DroneCombat.Escort,player:false,down:false,health:>0} && DroneCombat.Gun(actor)==id :
            id is DroneCombat.Laser or DroneCombat.Plasma or DroneCombat.Spark ?
            actor is {player:false,down:false,health:>0} && DroneCombat.Gun(actor.actorType)==id && !ActorPresence.Hidden(actor) :
            IsSpit(id)?BloatCombat.Allows(actor,id) || actor is {player:false,down:false,health:>0} &&
                GhoulShot(actor)==id && !ActorPresence.Hidden(actor) :id==NecromancerCombat.Bolt ?
            actor is {actorType:"bossnecr",player:false,down:false} && !NecromancerCombat.Recovering(actor) && !ActorPresence.Hidden(actor) :
            AlicornCombat.Allows(actor,id);
        public static bool Active(CampaignState campaign,ActorState actor,string id)=>Allows(actor,id) &&
            (id is GutsyAttack.Flame or DroneCombat.Laser or DroneCombat.Plasma or DroneCombat.Spark || IsSpit(id) || (id==NecromancerCombat.Bolt ? NecromancerCombat.Active(campaign,actor) :
                CampaignProgress.AlicornActive(campaign,actor,null)));

        static Vector2 Origin(ActorState actor)=>GutsyAttack.Armed(actor)?WeaponPose.RangedAnchor(actor):GhoulShot(actor)!=null
            ? actor.BodyPosition+new Vector2((actor.facing<0?-1:1)*.6f,Anatomy.Movement(actor).height*.8f)
            : DroneCombat.IsDrone(actor.actorType) || BloatCombat.Weapon(actor.actorType)!=null
            ? actor.BodyPosition+Vector2.up*(Anatomy.Movement(actor).height*.5f-(actor.actorType==DroneCombat.Escort?.8f:0))
            : actor.actorType=="bossnecr"
            ? actor.BodyPosition+Vector2.up*(Anatomy.Movement(actor).height*.58f)
            : AlicornHorn.Position(actor);

        public static RangedWeaponPose Pose(ActorState actor,string weapon,float angle)=>
            new(Origin(actor),angle,actor.facing<0,WeaponRigs.Get(weapon));

        public static AttackEvent Shot(ActorState actor,ActorState target,string weapon,RoomLayout room)
        {
            if(!Allows(actor,weapon) || target==null || target.down || !target.connected ||
                target.level!=actor.level)return null;
            var origin=Origin(actor);
            if(GhoulShot(actor)!=null && !RoomVisibility.Clear(room,new Vector2(actor.BodyPosition.x,origin.y),origin))return null;
            var aim=target.BodyPosition+Vector2.up*PhoenixTarget.AimHeight(target,ActorTypes.Get(actor.actorType).perception.targetHeight);
            var delta=aim-origin;
            if(delta.sqrMagnitude<.000001f || !RoomVisibility.Clear(room,origin,aim))return null;
            var pose=Pose(actor,weapon,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
            var end=pose.Muzzle+pose.Direction;
            return new AttackEvent {id=Guid.NewGuid().ToString("N"),attacker=actor.id,level=actor.level,weapon=weapon,
                guidedTarget=GuidedCourse.Guided(weapon)?target.id:null,
                factoryEnemy=FactoryEnemyScaling.Capture(actor.factoryEnemy),originX=pose.Muzzle.x,originY=pose.Muzzle.y,
                endX=end.x,endY=end.y,rangedPose=pose.Capture(actor)};
        }
    }
}
