using System;
using UnityEngine;
using Remains.Content;

namespace Remains.Domain
{
    [Serializable]
    public sealed class UltraCombat
    {
        public const string Gun="weapon:robogatp:grade:0",BoostedGun="weapon:robogatp2:grade:0";
        public enum Phase { Waiting, Relocate, Aim, Burst }
        // The zero value keeps a saved pre-ordnance burst on the plasma gun.
        public enum Attack { Plasma, Rockets, Grenades, Gas }
        public Phase phase;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public Attack attack;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int volley;
        public bool GunActive=>phase==Phase.Burst && attack==Attack.Plasma;

        internal static int Duration(Attack kind,System.Random random)=>kind switch
        {
            Attack.Rockets=>80,Attack.Grenades=>120,Attack.Gas=>60,Attack.Plasma=>random.Next(150,250),
            _=>throw new ArgumentOutOfRangeException(nameof(kind))
        };

        // UnitBossUltra.aiState 2. A gas volley skips the next relocation and cannot repeat.
        void Aim(float height,float targetHeight,System.Random random)
        {
            phase=Phase.Aim;
            attack=attack!=Attack.Gas && random.NextDouble()<.33?Attack.Gas:
                random.Next(2)==0?Attack.Rockets:Attack.Plasma;
            if(height>8*.8f && targetHeight<9*.8f && random.NextDouble()<.33)attack=Attack.Grenades;
            ticks=attack==Attack.Gas?15:attack==Attack.Grenades?5:30;
        }
        public int ticks=80,waypoint=3;
        public float shield;
        public double remainder;
        public bool boosted;

        // UnitBossUltra.movePoints measured from the top left of the 48 × 25 room.
        static readonly Vector2[] Points={new(10,7),new(37,7),new(24,13),new(7,18),new(40,18)};
        public Vector2 Destination(Vector2 origin)
        {
            var point=Points[waypoint];
            return origin+new Vector2((point.x+.5f)*.8f,(24-point.y)*.8f);
        }

        // Хост наводит залп по тому же ID, который владелец выбрал для манёвра.
        public bool Track(ActorState actor,CreatureMotionSettings motion,RoomLayout room,ActorState target,float dt,System.Random random)
        {
            if(!NpcAttackRules.ActiveTarget(target))target=null;
            bool switched=actor.target!=target?.id;
            actor.target=target?.id;
            return Step(actor,motion,room,target?.Position,dt,random) || switched;
        }

        public bool Step(ActorState actor,CreatureMotionSettings motion,RoomLayout room,Vector2? target,float dt,System.Random random)
        {
            if(room.ultraArenas==null || !room.ultraArenas.TryGetValue(actor.id,out var origin))
                throw new InvalidOperationException($"Нет привязки Ультра-стража {actor.id} к арене {room.id}.");
            bool changed=false;
            if(!boosted && !actor.attackBusy && actor.health<(actor.factoryEnemy?.maxHealth??3600)*.5f)
            {
                var second=actor.inventory.Find(item=>item.definition==BoostedGun);
                if(!WeaponInventory.Select(actor,second?.id??throw new InvalidOperationException("Не установлена вторая пушка "+actor.id),out var reason))
                    throw new InvalidOperationException($"Смена пушки {actor.id}, {reason}");
                boosted=true;
                shield=2000*(1+(actor.factoryEnemy?.enemyLevel??0)*.12f);
                changed=true;
            }
            if(target.HasValue)
            {
                remainder+=dt*30d;
                while(remainder>=1)
                {
                    remainder-=1;
                    if(ticks>0){ticks--;continue;}
                    changed=true;
                    switch(phase)
                    {
                        case Phase.Burst when attack==Attack.Gas:
                        case Phase.Relocate:
                            Aim(actor.y-origin.y,target.Value.y-origin.y,random);
                            break;
                        case Phase.Waiting:case Phase.Burst:
                            int next=random.Next(Points.Length);
                            waypoint=next==waypoint?(next+1)%Points.Length:next;
                            phase=Phase.Relocate;ticks=60;break;
                        case Phase.Aim:
                            phase=Phase.Burst;
                            ticks=Duration(attack,random);
                            volley++;
                            break;
                    }
                }
            }
            var velocity=Vector2.zero;
            if(target.HasValue && phase==Phase.Relocate)
                velocity=Vector2.ClampMagnitude((Destination(origin)-actor.Position)*4,motion.runSpeed);
            FlyerMotion.Step(actor,room,velocity,motion.acceleration,dt);
            ActorPose.Select(actor,velocity.sqrMagnitude>.01f?"jump":"idle");
            return changed;
        }
    }
}
