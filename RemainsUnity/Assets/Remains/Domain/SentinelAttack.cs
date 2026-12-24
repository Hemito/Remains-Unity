using UnityEngine;

namespace Remains.Domain
{
    // UnitSentinel.attack compares the target centre with the top of the robot.
    // The launcher fires from a different height (UnitSentinel.setWeaponPos).
    internal static class SentinelAttack
    {
        internal const string Rocket="weapon:robomlau:grade:0";
        internal const float MountHeight=90f/50;
        internal static bool Model(string type)=>type is "sentinel-robominigun" or "sentinel-robogatl";
        internal static bool Armed(ActorState actor)=>actor is {player:false,down:false,health:>0} &&
            Model(actor.actorType) && actor.turretControl!=TurretControl.Offline && !ActorPresence.Hidden(actor);

        internal enum Action { None, Ram, Launch }

        internal static Action Select(ActorState actor,ActorState target,double now)
        {
            if(!Armed(actor) || actor.stunRemaining>0 || !NpcAttackRules.ActiveTarget(target) ||
                target.level!=actor.level || actor==target)return Action.None;
            var delta=target.Position-actor.Position;
            float dx=Mathf.Abs(delta.x);
            float dy=Mathf.Abs(delta.y+Anatomy.Movement(target).height*.5f-Anatomy.Movement(actor).height);
            if(dx>=160f/50 || dy>=80f/50)
                return now<(actor.creature?.sentinelLaunchAt??0)?Action.None:Action.Launch;
            if(dx<100f/50 && now>=(actor.creature?.ramTimer??0) && FlyingRam.Overlap(actor,target))
                return Action.Ram;
            return Action.None;
        }

        // Deadlines use the level clock shared by the old and new NPC owner.
        internal static void Record(ActorState actor,Action action,double now,bool player)
        {
            var state=actor.creature??=new NpcCreatureState();
            switch(action)
            {
                case Action.Launch:state.sentinelLaunchAt=now+Content.WeaponCatalog.Get(Rocket).cooldown;break;
                case Action.Ram:state.ramTimer=now+(player?NpcNaturalAttack.Definition(actor.actorType).recoverySeconds:2d/3);break;
                default:throw new System.ArgumentOutOfRangeException(nameof(action));
            }
            actor.revision++;
        }
    }
}
