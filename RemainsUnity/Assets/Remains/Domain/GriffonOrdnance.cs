using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitMerc.attack. The actor owner reports its stance, only the host spends ammunition.
    [Serializable]
    public sealed class GriffonOrdnance
    {
        public int spent;
        public double next,remaining,ready;
        public bool active;
        [NonSerialized] double? checkedAt;

        public static void Register(WorldState world,ActorState actor)
        {
            if(actor.player || actor.actorType?.StartsWith("merc",StringComparison.Ordinal)!=true ||
                ActorTypes.Get(actor.actorType).raider is not {stickyBombs:>0})return;
            world.griffonOrdnance??=new(StringComparer.Ordinal);
            if(!world.griffonOrdnance.TryGetValue(actor.level,out var group))
                world.griffonOrdnance.Add(actor.level,group=new(StringComparer.Ordinal));
            group.TryAdd(actor.id,new GriffonOrdnance());
        }

        public static bool Step(WorldState world,IReadOnlyList<ActorState> players,Func<string,double> clock,System.Random random)
        {
            if(world.griffonOrdnance==null)return false;
            bool launched=false;
            for(int i=0;i<players.Count;i++)
            {
                var player=players[i];
                if(!player.connected || !world.griffonOrdnance.TryGetValue(player.level,out var group))continue;
                double now=clock(player.level);
                foreach(var pair in group)
                {
                    var state=pair.Value;
                    if(state.checkedAt==now)continue;
                    state.checkedAt=now;
                    var actor=world.Find(pair.Key);
                    if(actor is not {health:>0,down:false} || actor.level!=player.level)continue;
                    launched|=state.Advance(world,actor,now,random);
                }
            }
            return launched;
        }

        static double Delay(System.Random random)=>Math.Round(random.NextDouble()*150+50)/30d;

        bool Advance(WorldState world,ActorState actor,double now,System.Random random)
        {
            var stance=actor.creature?.griffon;
            if(stance?.attacking!=true || actor.stunRemaining>0 || ActorPose.IsTacticallyProne(actor))
            {
                if(active)remaining=Math.Max(0,next-now);
                active=false;
                return false;
            }
            if(!active)
            {
                next=now+(remaining>0?remaining:Delay(random));
                active=true;
                return false;
            }
            if(now<next)return false;
            next=now+Delay(random);
            if(!stance.visibleTarget || now<ready || string.IsNullOrEmpty(actor.target))return false;
            var target=world.Find(actor.target);
            if(target is not {health:>0,down:false} || target.level!=actor.level ||
                target.player && !target.connected || target==actor)return false;
            var settings=ActorTypes.Get(actor.actorType).raider;
            if(spent>=settings.stickyBombs || random.NextDouble()>=.5)return false;
            var bomb=StickyGrenades.Create(actor,target,StickyGrenades.Mercenary,spent+1,settings.throwSkill,5,stance.holding?5:16,random);
            world.grenades.Add(bomb);
            spent++;
            ready=now+90/30d;
            return true;
        }
    }
}
