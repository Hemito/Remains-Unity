using System;
using UnityEngine;

namespace Remains.Domain
{
    // Unit.attKorp tests overlapping bodies. The victim still applies dodge, immunity and armor.
    internal static class FlyingRam
    {
        public static bool Applies(string behavior)=>behavior is NpcCreatureBehaviours.Ultra or NpcCreatureBehaviours.Enclave;

        internal static bool Overlap(ActorState actor,ActorState target)
        {
            var hull=Anatomy.Movement(actor);
            var victim=Anatomy.Movement(target);
            var delta=target.Position-actor.Position;
            return Mathf.Abs(delta.x)<=(hull.width+victim.width)*.5f && delta.y<=hull.height && -delta.y<=victim.height;
        }

        internal static AttackEvent Step(ActorState actor,ActorState target,float dt,System.Random random)
        {
            var state=actor.creature;
            if(state==null || actor.down || dt<=0)return null;
            state.ramTimer-=dt;
            if(state.ramTimer>1e-7)return null;
            int ticks=1+(int)Math.Floor(-state.ramTimer*30+1e-5);
            state.ramTimer+=ticks/30d;
            if(target==null || target.down || target.health<=0 || target.level!=actor.level || target.player && !target.connected)
                return null;
            if(!Overlap(actor,target))return null;
            var delta=target.Position-actor.Position;
            float factor=1;
            if(state.ultra!=null)
            {
                if(state.ultra.phase==UltraCombat.Phase.Burst && delta.sqrMagnitude<4)
                {
                    while(ticks>0 && random.NextDouble()>=.1)ticks--;
                    if(ticks==0)return null;
                    factor=.5f;
                }
                else if(state.ultra.phase!=UltraCombat.Phase.Relocate)return null;
            }
            else if(state.wing?.delay!=0)return null;
            var attack=NpcNaturalAttack.Touch(actor,target,NpcNaturalAttack.Variation(factor,random));
            if(attack!=null)state.ramTimer=target.player?NpcNaturalAttack.Definition(actor.actorType).recoverySeconds:2d/3;
            return attack;
        }
    }
}
