using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // The direction and deadline remain valid if the thrower disconnects or the
    // NPC changes owner. Neither an observer nor a new owner rolls the escape again.
    [Serializable]
    public struct NpcEscape
    {
        public double until;
        public int direction;
        internal bool Active(double now)=>now>=0 && now<until && direction is -1 or 1;
    }

    // WThrow registers up to ten projectiles per location. Feed this list from
    // the local grenade simulation, including its predicted remote trajectories.
    internal sealed class GrenadeWarnings
    {
        const int Capacity=10;
        const float Range=400*RaiderLegs.Px;
        readonly Dictionary<string,List<Vector2>> active=new(StringComparer.Ordinal);
        readonly Stack<List<Vector2>> pool=new();

        internal void Clear()
        {
            foreach(var list in active.Values){list.Clear();pool.Push(list);}
            active.Clear();
        }

        internal void Add(GrenadeState state)
        {
            if(state.remaining<=0 || state.shattered)return;
            if(!active.TryGetValue(state.level,out var list))
                active.Add(state.level,list=pool.Count>0?pool.Pop():new List<Vector2>(Capacity));
            if(list.Count<Capacity)list.Add(state.Position);
        }

        internal bool Notice(ActorState actor,RoomLayout room,MovementHull hull,int direction,
            double now,System.Random random)
        {
            if(!double.IsFinite(now) || now<0 || active.Count==0 || !active.TryGetValue(actor.level,out var list) ||
                actor.actorType=="raider9" || actor.actorType.StartsWith("raider9-",StringComparison.Ordinal) ||
                random.NextDouble()>=.2)return false;
            var center=actor.Position+Vector2.up*(hull.height*.5f);
            var eye=actor.Position+Vector2.up*(hull.height*.75f);
            foreach(var point in list)
            {
                if((point-center).sqrMagnitude>=Range*Range || !RoomVisibility.Clear(room,eye,point))continue;
                actor.perception.escape=Away(actor,point,direction,now,random);
                return true;
            }
            return false;
        }

        internal static NpcEscape Away(ActorState actor,Vector2 point,int direction,double now,System.Random random)
        {
            float dx=point.x-actor.x;
            if(Mathf.Abs(dx)>30*RaiderLegs.Px)direction=dx>0?-1:1;
            return new NpcEscape {direction=direction<0?-1:1,until=now+random.Next(20,85)/30d};
        }
    }
}
