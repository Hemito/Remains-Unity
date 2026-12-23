using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // One short-lived clock per shaking room, shared by local movement controllers.
    // Only the owner integrates motion. Remote actors receive the resulting pose.
    internal sealed class RoomQuakes
    {
        sealed class Tremor
        {
            internal string level;
            internal Rect bounds;
            internal int strength;
            internal double elapsed;
            internal bool tick;
        }

        readonly List<Tremor> active=new();
        readonly System.Random random;
        internal RoomQuakes(System.Random random=null)=>this.random=random??new System.Random();
        internal bool Active=>active.Count>0;
        internal void Clear()=>active.Clear();

        // Location.earthQuake keeps the larger of the two integer strengths.
        internal void Pulse(string level,Rect bounds,float strength)
        {
            int value=(int)strength;
            if(value<=0)return;
            foreach(var room in active)
                if(room.level==level && room.bounds.Equals(bounds))
                {
                    room.strength=Math.Max(room.strength,value);
                    return;
                }
            active.Add(new Tremor {level=level,bounds=bounds,strength=value,tick=true});
        }

        // Consume time after movement so even a short pulse has its first tick.
        internal void Advance(float dt,Func<string,bool> paused)
        {
            for(int i=active.Count-1;i>=0;i--)
            {
                var room=active[i];
                if(paused(room.level))continue;
                room.elapsed+=dt*30d;
                int ticks=(int)(room.elapsed+1e-6);
                room.tick=ticks>0;
                room.elapsed-=ticks;
                room.strength-=ticks;
                if(room.strength<=0)active.RemoveAt(i);
            }
        }

        internal int Strength(ActorState actor,out bool tick)
        {
            tick=false;
            foreach(var room in active)
                if(room.level==actor.level && room.bounds.Contains(actor.Position))
                {
                    tick=room.tick;
                    return room.strength;
                }
            return 0;
        }

        internal static float SpeedLimit(float kilograms,int strength)
        {
            float mass=kilograms/PropImpactRules.KgPerOriginalMass;
            return mass<=0 || mass>2?0:Mathf.Min(10,(1+(2-mass)*.5f)*strength)*PropImpactRules.MetresPerOriginalVelocity;
        }

        internal bool TryLift(ActorState actor,int strength)
        {
            var type=ActorTypes.Get(actor.actorType);
            if(!actor.player && NpcCreatureBehaviours.Immobile(type.behavior))return false;
            float limit=SpeedLimit(type.bodyMassKg,strength);
            if(limit<=0)return false;
            actor.vy=limit*(float)random.NextDouble();
            actor.vx+=limit*(2*(float)random.NextDouble()-1);
            return true;
        }
    }
}
