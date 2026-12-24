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
        // Unit.setCel. Keep the telegraphed point across changes of owner and target.
        public float sightX,sightY;
        public bool hasSight;
        public int turnTicks=15;

        // UnitBossUltra.t_turn. Movement and the plasma gun cannot turn the hull directly.
        void Turn(ActorState actor)
        {
            if(!hasSight || phase==Phase.Waiting || phase==Phase.Burst && attack==Attack.Grenades)return;
            int side=sightX>actor.x?1:-1;
            if(actor.facing!=side && --turnTicks>0)return;
            actor.facing=side;
            turnTicks=15;
        }
        internal void LockSight(ActorState target)
        {
            var hull=Anatomy.Movement(target);
            sightX=target.x+target.facing*hull.width*.25f;
            sightY=target.y+hull.height*.5f;
            hasSight=true;
        }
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

        // Check a new player at the same 30 Hz flight samples as setCel, never
        // between shots of one salvo. A lost target must not stall the countdown.
        internal static ActorState SelectTarget(ActorState actor,ActorState current,RoomLayout room,
            System.Collections.Generic.IReadOnlyList<ActorState> players,IProximityOwnershipRule proximity,float dt)
        {
            var bounds=room.BoundsAt(actor.Position);
            if(current is not {player:true} || current.id!=actor.target || current.level!=actor.level ||
                !NpcAttackRules.ActiveTarget(current) || !bounds.Contains(current.Position))
                return DroneCombat.Closest(actor,bounds,players);

            var mind=actor.creature?.ultra;
            if(mind==null || mind.phase!=Phase.Relocate || mind.ticks<2)return current;
            // Countdown crosses 51, 41, ... 1. Support both sub-tick and multi-tick frames.
            int untilSample=(mind.ticks-2)%10+1;
            if(mind.remainder+dt*30d<untilSample)return current;
            var nearest=DroneCombat.Closest(actor,bounds,players);
            if(nearest==null || nearest.id==current.id)return nearest;
            return proximity.KeepCurrent(Vector2.Distance(actor.Position,current.Position),
                Vector2.Distance(actor.Position,nearest.Position))?current:nearest;
        }

        // Хост наводит залп по тому же ID, который владелец выбрал для манёвра.
        public bool Track(ActorState actor,CreatureMotionSettings motion,RoomLayout room,ActorState target,float dt,System.Random random)
        {
            if(!NpcAttackRules.ActiveTarget(target))target=null;
            bool switched=actor.target!=target?.id;
            actor.target=target?.id;

            if(room.ultraArenas==null || !room.ultraArenas.TryGetValue(actor.id,out var origin))
                throw new InvalidOperationException($"Нет привязки Ультра-стража {actor.id} к арене {room.id}.");
            bool changed=switched;
            if(!boosted && !actor.attackBusy && actor.health<(actor.factoryEnemy?.maxHealth??3600)*.5f)
            {
                var second=actor.inventory.Find(item=>item.definition==BoostedGun);
                if(!WeaponInventory.Select(actor,second?.id??throw new InvalidOperationException("Не установлена вторая пушка "+actor.id),out var reason))
                    throw new InvalidOperationException($"Смена пушки {actor.id}, {reason}");
                boosted=true;
                shield=2000*(1+(actor.factoryEnemy?.enemyLevel??0)*.12f);
                changed=true;
            }
            if(target!=null)
            {
                remainder+=dt*30d;
                while(remainder>=1)
                {
                    remainder-=1;
                    if(ticks>0)
                    {
                        ticks--;
                        // Last sample in flight persists for gas. Plasma tracks every tenth tick.
                        if(ticks%10==1 && (phase==Phase.Relocate || (phase==Phase.Aim || phase==Phase.Burst) && attack==Attack.Plasma))
                            LockSight(target);
                        if(phase==Phase.Aim && attack!=Attack.Grenades && ticks%5==1)changed=true;
                        Turn(actor);
                        continue;
                    }
                    changed=true;
                    switch(phase)
                    {
                        case Phase.Burst when attack==Attack.Gas:
                        case Phase.Relocate:
                            Aim(actor.y-origin.y,target.y-origin.y,random);
                            if(attack==Attack.Rockets || !hasSight)LockSight(target);
                            break;
                        case Phase.Waiting:case Phase.Burst:
                            int next=random.Next(Points.Length);
                            waypoint=next==waypoint?(next+1)%Points.Length:next;
                            phase=Phase.Relocate;ticks=60;
                            if(!hasSight)
                            {
                                sightX=actor.x+4*actor.facing;
                                sightY=actor.y+1;
                                hasSight=true;
                            }
                            break;
                        case Phase.Aim:
                            phase=Phase.Burst;
                            ticks=Duration(attack,random);
                            volley++;
                            break;
                    }
                    Turn(actor);
                }
            }
            var velocity=Vector2.zero;
            if(target!=null && phase==Phase.Relocate)
                velocity=Vector2.ClampMagnitude((Destination(origin)-actor.Position)*4,motion.runSpeed);
            int facing=actor.facing;
            FlyerMotion.Step(actor,room,velocity,motion.acceleration,dt);
            if(phase!=Phase.Waiting)actor.facing=facing;
            ActorPose.Select(actor,velocity.sqrMagnitude>.01f?"jump":"idle");
            return changed;
        }
    }
}
