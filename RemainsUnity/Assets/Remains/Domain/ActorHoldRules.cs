using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable] public sealed class ActorHoldState
    {
        public string holder,token;
        public bool pendingAttack;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool resisting;
        public uint sequence;
        public float targetX,targetY;
        public float livingLimit;
        public Vector2 Target=>new(targetX,targetY);
    }
    [Serializable]
    public sealed class ThrownBodyImpact
    {
        private const float Threshold=12f*30f/(float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
        public string id,level;
        public double until;
        public float damage;
        [NonSerialized] public float speed;

        public static ThrownBodyImpact Start(ActorState actor,string token,double now)
        {
            float amount=Remains.Content.ProgressionCatalog.Original.ThrowWallDamage(actor.actorType);
            return amount>0 ? new ThrownBodyImpact {id="throw-contact:"+token,level=actor.level,
                until=now+1.5,damage=amount*(actor.player?1f:.5f)} : null;
        }

        // The horizontal sweep precedes the vertical one. A blocked axis loses its velocity.
        public void Observe(Vector2 velocity,bool blockedX,bool blockedY)
        {
            if(speed>0) return;
            if(blockedX && Mathf.Abs(velocity.x)>Threshold) speed=velocity.magnitude;
            else if(blockedY && Mathf.Abs(velocity.y)>Threshold)
                speed=blockedX?Mathf.Abs(velocity.y):velocity.magnitude;
        }

        public static bool Resolve(ActorState actor,double now,DamageReceiver receiver)
        {
            var impact=actor.throwImpact;
            if(impact==null) return false;
            if(actor.level!=impact.level || now>=impact.until || actor.health<=0 || actor.hold!=null)
            {actor.throwImpact=null;return false;}
            if(impact.speed<=0) return false;
            actor.throwImpact=null;
            float amount=impact.speed/Threshold*impact.damage;
            if(!receiver.ApplyContact(actor,impact.id,DamageTypes.Physical,amount)) return false;
            float maxHealth=Remains.Content.ProgressionCatalog.Original.WeaponStunHealth(actor);
            if(!actor.down && maxHealth>0 && EquippedArmorProtection.Roll("throw-stun-v1",impact.id,actor.id)<amount/maxHealth)
                actor.stunRemaining=Mathf.Max(actor.stunRemaining,1.5f);
            return true;
        }
    }

    public static class ActorHoldRules
    {
        public static bool Enemy(ActorState body)=>AlicornGrip.Holding(body) || ZombiePull.Holding(body);
        public static bool Active(ActorState body)=>body?.hold!=null && !body.hold.pendingAttack;
        public static string Rejection(WorldState world,ActorState holder,ActorState body)
        {
            if(holder==null || !holder.connected || holder.down) return "Держатель не может использовать телекинез.";
            if(body==null || !ActorPresence.IsPresent(body) || ConcealedSlime.Stationary(body)) return "Тело больше недоступно.";
            if(body.levitationRecovering && !ActorSessionRules.IsPassive(body))
                return "Тело больше недоступно.";
            if(body.id==holder.id) return "Нельзя поднять себя телекинезом.";
            if(body.level!=holder.level) return "Тело находится в другой локации.";
            if(holder.hold!=null) return "Нельзя захватывать тело, пока удерживают вас.";
            foreach(var actor in world.actors)
            {
                if(actor.hold?.holder==body.id) return "Нельзя захватывать другого держателя.";
                if(actor.hold?.holder==holder.id) return "Вы уже удерживаете другое тело.";
            }
            foreach(var prop in WorldProps.All(world))
                if(prop.hasPhysicalBody && prop.movable && prop.held && prop.owner==holder.owner) return "Сначала отпустите удерживаемый предмет.";
            if(body.hold!=null) return "Тело уже удерживает другой игрок.";
            return null;
        }
        public static void Begin(ActorState holder,ActorState body,string token,float livingLimit=0)
        {
            if(string.IsNullOrEmpty(token)) throw new ArgumentException("Не задан ID захвата тела.",nameof(token));
            var center=new TelekinesisTarget(body).PhysicalCenter;
            body.throwImpact=null;
            body.hold=new ActorHoldState {holder=holder.id,token=token,targetX=center.x,targetY=center.y,
                pendingAttack=body.attackBusy,livingLimit=livingLimit};
            body.holdEpoch++;body.revision++;
            if(!body.player && !body.down) body.target=holder.id;
        }
        public static bool Release(ActorState body,string holder=null,string token=null)
        {
            if(body?.hold==null || holder!=null && body.hold.holder!=holder || token!=null && body.hold.token!=token) return false;
            body.levitationResistanceSeconds=Mathf.Min(2f,body.levitationResistanceSeconds);
            body.hold=null;body.holdEpoch++;body.revision++;return true;
        }
        public static bool TryPowerThrow(ActorState holder,ActorState body,string token,MassLimitedTelekinesisRule rule,double now)
        {
            if(!Active(body) || holder is not {player:true,connected:true,down:false} || holder.hold!=null ||
                string.IsNullOrEmpty(token) || body.hold.holder!=holder.id || body.hold.token!=token ||
                !ActorPresence.IsPresent(body) || !TelekineticThrowRules.TrySpend(holder,new TelekinesisTarget(body),rule,out var impulse))
                return false;
            Release(body,holder.id,token);
            body.Velocity+=impulse;
            body.climbing=false;
            body.jumpSupportRemaining=0;
            body.throwEpoch=body.holdEpoch;
            body.throwImpact=ThrownBodyImpact.Start(body,token,now);
            return true;
        }
        public static bool SetTarget(ActorState body,string holder,int epoch,uint sequence,Vector2 target)
        {
            if(body?.hold==null || body.holdEpoch!=epoch || body.hold.holder!=holder ||
                unchecked((int)(sequence-body.hold.sequence))<=0 || !float.IsFinite(target.x) || !float.IsFinite(target.y)) return false;
            body.hold.targetX=target.x;body.hold.targetY=target.y;body.hold.sequence=sequence;return true;
        }
        public static void PreserveNewerTarget(ActorState current,ActorState incoming)
        {
            // Host owns the release. Owner motion can be ahead in sequence but still predate the impulse.
            if(ActorMotionReplication.SameLifetime(current,incoming) && current.throwEpoch!=incoming.throwEpoch)
            {
                if(unchecked(incoming.throwEpoch-current.throwEpoch)>0) AdoptThrow(current,incoming);
                else AdoptThrow(incoming,current);
            }
            if(current?.hold==null || incoming.hold==null || current.holdEpoch!=incoming.holdEpoch ||
                current.hold.token!=incoming.hold.token || unchecked((int)(current.hold.sequence-incoming.hold.sequence))<=0) return;
            incoming.hold.targetX=current.hold.targetX;incoming.hold.targetY=current.hold.targetY;
            incoming.hold.sequence=current.hold.sequence;
        }
        public static void AdoptThrow(ActorState destination,ActorState authoritative)
        {
            destination.throwEpoch=authoritative.throwEpoch;
            destination.stunRemaining=Mathf.Max(destination.stunRemaining,authoritative.stunRemaining);
            destination.throwImpact=authoritative.throwImpact==null?null:Remains.Serialization.StateJson.Copy(authoritative.throwImpact);
            destination.holdEpoch=authoritative.holdEpoch;
            destination.hold=authoritative.hold==null?null:Remains.Serialization.StateJson.Copy(authoritative.hold);
            destination.Velocity=authoritative.Velocity;
            destination.climbing=authoritative.climbing;
            destination.jumpSupportRemaining=authoritative.jumpSupportRemaining;
        }
        public static bool Reconcile(WorldState world,IReadOnlyCollection<string> owners,
            float deltaTime=0,Func<string,bool> isPaused=null)
        {
            bool changed=false;
            foreach(var body in world.actors)
            {
                if(body.hold==null)
                {
                    if(body.levitationResistanceSeconds>0 && deltaTime>0 && !(isPaused?.Invoke(body.level)??false))
                    {
                        body.levitationResistanceSeconds=Mathf.Max(0,body.levitationResistanceSeconds-deltaTime);
                        if(body.levitationResistanceSeconds==0 && body.levitationRecovering)
                        {body.levitationRecovering=false;body.revision++;changed=true;}
                    }
                    continue;
                }
                var holder=world.Find(body.hold.holder);
                if(body.hold.pendingAttack && body.down && body.attackBusy) NpcAttackRules.Cancel(body);
                bool enemy=Enemy(body);
                if(holder==null || holder.down || holder.level!=body.level || !ActorPresence.IsPresent(body) ||
                    (ZombiePull.Holding(body) ? !ZombiePull.Valid(holder,body) :
                     enemy ? !AlicornGrip.Valid(world,body) : !holder.connected || holder.mana<=0 || !owners.Contains(holder.owner)))
                    changed|=Release(body);
                else if(body.hold.pendingAttack && !body.attackBusy)
                {body.hold.pendingAttack=false;body.revision++;changed=true;}
                else if(deltaTime>0 && Active(body) && !ActorSessionRules.IsPassive(body) &&
                    body.hold.livingLimit>0 && (!enemy || body.hold.resisting) && !(isPaused?.Invoke(body.level)??false))
                {
                    body.levitationResistanceSeconds+=deltaTime/Stimulants.Scale(body.progression,"teleEnemy");
                    if(enemy?body.levitationResistanceSeconds+1e-6f>=body.hold.livingLimit:body.levitationResistanceSeconds>body.hold.livingLimit)
                    {body.levitationRecovering=true;changed|=Release(body);}
                }
            }
            return changed;
        }
    }
}
