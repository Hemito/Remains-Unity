using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitBossAlicorn.findBox, upTeleObj, throwTele. Решение о захвате и импульсе
    // одно на группу. Столкновения остаются у действующего владельца тела.
    [Serializable]
    public sealed class AlicornGrip
    {
        const string Boss=CampaignProgress.AlicornBoss;
        public int serial;
        public string victim,box;
        public bool miss,active;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string caster;
        string Owner=>caster??Boss;
        const string Prefix="guard-grip:";
        bool IsBoss=>Owner is Boss or AlicornFight.ArenaBoss;
        string Token=>IsBoss?Owner+":grip:"+serial:Prefix+caster+":"+serial;

        public void Validate()
        {
            if(serial<=0 || active && (miss || string.IsNullOrEmpty(victim)))
                throw new System.IO.InvalidDataException($"Некорректный захват {Owner}, номер {serial}, цель {victim}, предмет {box}.");
        }

        internal void ValidateBoss(AlicornFight fight)
        {
            Validate();
            if(Owner!=fight.Boss || box!=null && !box.StartsWith(fight.Level+":",StringComparison.Ordinal))
                throw new System.IO.InvalidDataException($"Чужой захват в {fight.Level}, владелец {Owner}, предмет {box}.");
        }

        public static bool Holding(ActorState body)=>body?.hold is {} hold &&
            (hold.holder is Boss or AlicornFight.ArenaBoss || hold.token?.StartsWith(Prefix,StringComparison.Ordinal)==true);

        static AlicornGrip Current(WorldState world,string caster)
        {
            if(caster==AlicornFight.ArenaBoss)return AlicornFight.Practice.CurrentGrip(world);
            var state=world.campaign;
            if(caster==Boss)return state?.grip;
            if(caster!=null && state?.guardMagic!=null && state.guardMagic.TryGetValue(caster,out var guard))return guard.grip;
            return null;
        }
        public static bool Valid(WorldState world,ActorState body)=>
            Current(world,body.hold?.holder) is {active:true,box:null} grip && grip.victim==body.id &&
            body.hold.token==grip.Token && body.connected && !body.down &&
            world.Find(grip.Owner) is {down:false,health:>0} holder && holder.level==body.level;

        public static string Lifter(WorldState world,string id)
        {
            if(world.campaign?.grip is {active:true} boss && boss.box==id)return Boss;
            if(AlicornFight.Practice.CurrentGrip(world) is {active:true} arena && arena.box==id)return AlicornFight.ArenaBoss;
            if(world.campaign?.guardMagic is {} guards)
                foreach(var pair in guards)
                    if(pair.Value.grip is {active:true} grip && grip.box==id)return pair.Key;
            return null;
        }

        internal static bool Due(WorldState world,AlicornFight fight)
        {
            var mind=world.Find(fight.Boss)?.creature?.alicorn;
            var grip=fight.CurrentGrip(world);
            if(grip?.active==true)return mind?.Grabbing!=true || mind.grabs!=grip.serial ||
                world.Find(fight.Boss).down || world.Find(grip.victim) is not {connected:true,down:false} target || target.level!=fight.Level ||
                (grip.box==null ? !Valid(world,target) : WorldProps.Find(world,grip.box) is not {held:false} prop || prop.level!=fight.Level);
            return mind?.Grabbing==true && mind.grabs>(grip?.serial??0);
        }

        internal static bool Step(WorldState world,AlicornFight fight,IReadOnlyList<ActorState> players,RoomLayout room,string[] boxes,double now,System.Random random)
        {
            if(world.campaign==null || !Due(world,fight))return false;
            var boss=world.Find(fight.Boss);
            var grip=fight.CurrentGrip(world);
            var mind=boss?.creature?.alicorn;
            if(grip?.active==true)
            {
                bool launch=boss is {health:>0,down:false} && mind is {attack:3,phase:3} &&
                    mind.grabs==grip.serial && world.Find(grip.victim) is {connected:true,down:false} target && target.level==fight.Level;
                grip.Release(world,boss,room,now,launch);
                return true;
            }
            if(boss is not {health:>0,down:false} || !CampaignProgress.AlicornActive(world.campaign,boss,room))return false;
            var victim=!string.IsNullOrEmpty(boss.target) && world.Find(boss.target) is
                {player:true,connected:true,down:false,health:>0} preferred && preferred.level==fight.Level && room.BoundsAt(boss.Position).Contains(preferred.Position)
                ?preferred:DroneCombat.Closest(boss,room,players);
            if(victim==null)return false;
            grip=new AlicornGrip {caster=boss.id,serial=mind.grabs,victim=victim.id};
            fight.StartGrip(world,grip);
            grip.Acquire(world,boss,victim,room,boxes,random);
            return true;
        }

        internal void Acquire(WorldState world,ActorState boss,ActorState victim,RoomLayout room,string[] boxes,System.Random random)
        {
            if(random.NextDouble()<(IsBoss?.5:.25) && victim.hold==null && !victim.levitationRecovering)
            {
                ActorHoldRules.Begin(boss,victim,Token,ProgressionCatalog.Original.EscapeSeconds(victim.progression,boss.actorType));
                victim.levitationResistanceSeconds=0;
                victim.hold.pendingAttack=false;
                victim.climbing=false;
                victim.jumpSupportRemaining=0;
                active=true;
                WorldChanges.Mark(world,victim);
                return;
            }
            if(boxes==null)throw new InvalidOperationException("Не подготовлены предметы для телекинеза "+boss.id);
            Vector2 origin=boss.Position+Vector2.up*(Anatomy.Movement(boss).height*.5f);
            foreach(string id in boxes)
            {
                var prop=WorldProps.Find(world,id);
                if(!PropImpactRules.IsBox(prop) || prop.level!=boss.level || prop.held || Lifter(world,id)!=null || prop.mass<PropImpactRules.KgPerOriginalMass ||
                    random.NextDouble()>=.3 || (prop.Center-origin).sqrMagnitude>(IsBoss?400:144) || !RoomVisibility.Clear(room,origin,prop.Center))continue;
                box=id;
                active=true;
                prop.impactFriendlyPlayers=false;
                prop.generation++;
                WorldChanges.Mark(world,prop);
                return;
            }
            miss=true;
        }

        internal void Release(WorldState world,ActorState boss,RoomLayout room,double now,bool launch)
        {
            active=false;
            var actor=world.Find(victim);
            if(box==null)
            {
                if(!ActorHoldRules.Release(actor,Owner,Token))return;
                if(launch)
                {
                    actor.Velocity+=Impulse(room,boss,actor.x,ActorTypes.Get(actor.actorType).bodyMassKg,new Vector2(boss.facing,.3f));
                    actor.climbing=false;
                    actor.jumpSupportRemaining=0;
                    actor.throwEpoch=actor.holdEpoch;
                    float damage=NpcNaturalAttack.Definition(boss.actorType).damage;
                    actor.throwImpact=new ThrownBodyImpact {id=Token,level=boss.level,until=now+1,
                        damage=damage*.5f*FactoryEnemyScaling.NaturalDamageFactor(boss.factoryEnemy?.enemyLevel??0)};
                }
                WorldChanges.Mark(world,actor);
                return;
            }
            var prop=WorldProps.Find(world,box);
            if(!PropImpactRules.IsBox(prop) || prop.held)return;
            if(launch)
            {
                Vector2 delta=actor.Position-prop.Center;
                delta.y+=Mathf.Abs(delta.x)*.25f;
                Vector2 impulse=Impulse(room,boss,prop.x,prop.mass,delta);
                prop.vx+=impulse.x;
                prop.vy+=impulse.y;
                prop.impactFriendlyPlayers=false;
            }
            prop.generation++;
            WorldChanges.Mark(world,prop);
        }
        static Vector2 Impulse(RoomLayout room,ActorState boss,float x,float kg,Vector2 direction)
        {
            var rect=room.BoundsAt(boss.Position);
            float force=(boss.actorType switch {"bossalicorn"=>60,"alicorn2"=>45,_=>30})*PropImpactRules.MetresPerOriginalVelocity/Mathf.Sqrt(Mathf.Max(1,kg/PropImpactRules.KgPerOriginalMass));
            if(boss.actorType=="bossalicorn" && (x<rect.xMin+4 || x>rect.xMax-4))force*=.6f;
            return direction.normalized*force;
        }

        public static Vector2 Displacement(ActorState boss,Vector2 feet,Vector2 velocity,float dt,bool player)
        {
            float acceleration=(boss.actorType switch {"bossalicorn"=>6,"alicorn2"=>5,_=>4})*PropImpactRules.MetresPerOriginalVelocity;
            float limit=4*acceleration;
            var delta=boss.Position+new Vector2((player?3:1.6f)*boss.facing,.8f)-feet;
            float Axis(float distance,float speed)=>Mathf.Abs(distance)<=.3f?speed:
                Mathf.MoveTowards(speed,Mathf.Sign(distance)*limit,acceleration*30*dt);
            return new Vector2(Axis(delta.x,velocity.x),Axis(delta.y,velocity.y))*dt;
        }
    }
}
