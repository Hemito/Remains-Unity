using System;
using Remains.Content;

namespace Remains.Domain
{
    [Serializable]
    public sealed class BloatCombat
    {
        public const string Pink="weapon:pinkbloat:grade:0";
        public const string Acid="weapon:zombiacid:grade:0",Venom="weapon:zombivenom:grade:0",Spit="weapon:bloat:grade:0";
        public double remainder;
        public int cooldown;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string victim;

        // UnitBloat.gryz starts on body contact, not on the decision to launch an attack.
        public static void Bite(ActorState actor,ActorState target)
        {
            if(actor.actorType!="bloat6" || actor.down || actor.health<=0 || target.down || target.health<=0 ||
                actor.level!=target.level || ActorHoldRules.Active(actor))return;
            var mind=(actor.creature??=new NpcCreatureState()).bloat??=new BloatCombat();
            mind.victim=target.id;
        }
        public static void Release(ActorState actor)
        {
            if(actor.creature?.bloat is {} mind)mind.victim=null;
        }
        internal static bool Follow(ActorState actor,ActorState target,RoomLayout room,float dt)
        {
            if(actor.creature?.bloat?.victim is not {} id)return false;
            if(actor.actorType!="bloat6" || target==null || target.id!=id || target.level!=actor.level ||
                target.down || target.health<=0 || target.player && !target.connected ||
                (target.Position-actor.Position).sqrMagnitude>4 || ActorHoldRules.Active(actor))
            {
                Release(actor);
                return false;
            }
            var delta=target.Position-actor.Position;
            delta.y+=(Anatomy.Movement(target).height-Anatomy.Movement(actor).height)*.5f;
            // Keep the original one-tick pursuit, with a swept collision even for a fast moving target.
            var velocity=delta*UnityEngine.Mathf.Min(30,1/dt);
            var sweep=BodyMotion.Sweep(room,Anatomy.Movement(actor),actor.Position,velocity*dt,true,false);
            actor.Position=sweep.Feet;
            actor.Velocity=sweep.StopBlocked(velocity);
            if(sweep.BlockedX || sweep.BlockedY)Release(actor);
            return true;
        }
        public static string Weapon(string type)=>type switch
        {
            "bloat10"=>Acid,"bloat9"=>Venom,"bloat8"=>Spit,"bloat5"=>Pink,_=>null
        };
        public static bool IsShot(string weapon)=>weapon is Acid or Venom or Spit or Pink;
        public static bool Allows(ActorState actor,string weapon)=>actor is {player:false,down:false,health:>0} &&
            IsShot(weapon) && Weapon(actor.actorType)==weapon && !ActorPresence.Hidden(actor);

        public bool Step(ActorState actor,float dt,bool visible,Random random)
        {
            var weapon=Weapon(actor.actorType);
            if(weapon==null)return false;
            remainder+=dt*30d;
            bool fire=false;
            while(remainder>=1)
            {
                remainder--;
                if(cooldown>0)cooldown--;
                // UnitBloat reads shootch. The misspelled chootch in 1.04 leaves the default 0.1.
                if(cooldown>0 || !visible || actor.creature?.mode!="approach" || actor.stunRemaining>0 ||
                    actor.attackBusy || !Allows(actor,weapon) || random.NextDouble()>=(actor.factoryEnemy?.trialHero==true ? .3 : .1))continue;
                cooldown=(int)Math.Round(WeaponCatalog.Get(weapon).cooldown*30);
                fire=true;
            }
            return fire;
        }
    }
}
