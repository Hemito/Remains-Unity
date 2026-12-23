using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // Effect, UnitPlayer and Unit.damage. The host owns durations. Only the victim applies damage.
    public static class CurseEffects
    {
        [Serializable] public sealed class Anchor
        {
            public float x,y;
            public string level;
            public bool Valid=>float.IsFinite(x) && float.IsFinite(y) && !string.IsNullOrEmpty(level);
            public void Reset(ActorState actor){x=actor.x;y=actor.y;level=actor.level;}
        }
        [Serializable] public sealed class Dose
        {
            public string id,type;
            public float amount;
        }
        [Serializable] public sealed class Hit
        {
            public string id;
            public float amount;
        }
        public static void Apply(ActorState actor,string id)
        {
            var spec=StimulantCatalog.Original.Get(id);
            if(!actor.player || !spec.Curse && !spec.PermanentCurse)
                throw new InvalidOperationException($"Некорректное проклятие {id} для {actor.id}.");
            if(actor.down || actor.health<=0) return;
            var profile=actor.progression??=new CharacterProgression();
            var state=profile.stimulants??=new Stimulants();
            state.effects.RemoveAll(effect=>effect.id==id);
            var active=new Stimulants.Active {id=id,rank=1,seconds=spec.seconds,persistent=spec.PermanentCurse};
            state.effects.Add(active);
            switch(id)
            {
                case "stupor": actor.stamina=0;actor.staminaExhausted=true;break;
                case "fetter":
                    active.tether=new Anchor();
                    active.tether.Reset(actor);
                    actor.climbing=false;
                    break;
                case "pinkcloud": Pink(actor);break;
            }
        }

        // Interact.allact=bind -> UnitPlayer.bindChain overrides the standard curse duration.
        internal const int BindingSeconds=10;
        internal static void Bind(ActorState actor,Vector2 center)
        {
            Apply(actor,"fetter");
            var chain=actor.progression.stimulants.effects.Find(effect=>effect.id=="fetter");
            chain.seconds=BindingSeconds;
            chain.tether.x=center.x;
            chain.tether.y=center.y;
        }

        internal static Anchor Chain(ActorState actor)
        {
            if(actor.player && actor.progression?.stimulants is { } state)
                foreach(var effect in state.effects)
                    if(effect.tether!=null) return effect.tether;
            return null;
        }
        public static bool Fettered(ActorState actor)=>Chain(actor)!=null;

        public static Vector2 Pull(ActorState actor,float dt)
        {
            var anchor=Chain(actor);
            if(anchor==null) return Vector2.zero;
            float radius=Stimulants.Add(actor.progression,"isFetter")/50;
            var delta=new Vector2(anchor.x-actor.x,anchor.y-actor.y-.6f);
            float distance=delta.magnitude;
            if(anchor.level!=actor.level || distance>2*radius)
            {
                anchor.Reset(actor);
                return Vector2.zero;
            }
            return delta*(45f*dt*Mathf.Clamp01(20*distance/radius-19));
        }

        internal static void Queue(ActorState actor,string type,float amount)
        {
            (actor.curseDamage??=new List<Dose>()).Add(new Dose
                {id="curse:"+Guid.NewGuid().ToString("N"),type=type,amount=amount});
        }
        static void Pink(ActorState actor)=>Queue(actor,DamageTypes.Pink,StimulantCatalog.Original.pinkDamage);

        internal static bool Advance(ActorState actor,Stimulants.Active active,double before)
        {
            if(actor.down || actor.health<=0) return false;
            if(active.tether!=null) Pull(actor,0); // Keep the host anchor in sync on a level change or teleport.
            if(active.id=="pinkcloud")
            {
                int count=(int)(Math.Ceiling(before)-Math.Max(1,Math.Ceiling(active.seconds)));
                for(int i=0;i<count;i++) Pink(actor);
                return count>0;
            }
            if(active.id=="sacrifice" && before>5d/30 && active.seconds<=5d/30)
            {
                Queue(actor,DamageTypes.Internal,.5f*PlayerRadiation.FullHealth(actor));
                return true;
            }
            return false;
        }

        public static bool Receive(ActorState actor,Func<ActorState,string,string,float,bool> contact)
        {
            if(actor.curseDamage==null) return false;
            foreach(var pulse in actor.curseDamage)
            {
                if(actor.down || actor.health<=0) break;
                if(!actor.resolvedAttacks.Contains(pulse.id)) contact(actor,pulse.id,pulse.type,pulse.amount);
            }
            actor.curseDamage=null;
            return true;
        }

        // The reflection request is transient. Do not retain it in a loot plan or a recovery snapshot.
        public static Hit TakeHit(ActorState actor)
        {
            var hit=actor.curseHit;
            actor.curseHit=null;
            return hit;
        }

        public static void Acknowledge(ActorState previous,ActorState incoming)
        {
            incoming.curseDamage=null;
            if(previous.curseDamage==null || incoming.down || incoming.health<=0) return;
            foreach(var pulse in previous.curseDamage)
                if(!incoming.resolvedAttacks.Contains(pulse.id))
                    (incoming.curseDamage??=new List<Dose>()).Add(pulse);
        }

        public static bool Reflect(ActorState source,ActorState victim,Hit hit,ActorState previous)
        {
            if(source is not {player:true,connected:true,down:false,health:>0} || source.level!=victim.level ||
                !float.IsFinite(hit.amount) || hit.amount<=0 || !victim.resolvedAttacks.Contains(hit.id)) return false;
            if(previous!=null && (previous.damageSequence>=victim.damageSequence ||
                previous.resolvedAttacks.Contains(hit.id) || hit.amount>previous.health)) return false;
            float factor=Stimulants.Add(source.progression,"relat");
            if(factor<=0) return false;
            Queue(source,DamageTypes.Internal,factor*hit.amount);
            source.revision++;
            return true;
        }
    }
}
