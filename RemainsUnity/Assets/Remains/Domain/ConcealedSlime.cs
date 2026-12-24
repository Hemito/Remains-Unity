using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // One persistent discovery per creature, shared by players in the same room.
    public static class ConcealedSlime
    {
        public const string Hidden="slime-hidden",Revealed="slime-revealed";
        public static bool Stationary(ActorState actor)=>actor?.creature?.mode is Hidden or Revealed;

        public static string DetonationId(ActorState actor)=>"slime-end:"+actor.id+":"+actor.lifecycleSequence;
        public static bool Detonated(ActorState actor)=>Stationary(actor) && actor.resolvedAttacks.Contains(DetonationId(actor));

        static bool MineType(string id)=>id is "slime" or "pinkslime";

        public static void Initialize(ActorState actor)
        {
            if(actor.player || actor.creature!=null || actor.health<=0 || !MineType(actor.actorType))
                throw new InvalidOperationException($"Некорректная скрытая слизь: {actor.id}, тип {actor.actorType}.");
            actor.creature=new NpcCreatureState {mode=Hidden};
            actor.health*=.01f;
            actor.pose="walk";actor.poseTime=0;
            actor.vx=actor.vy=0;
        }

        private const string Prefix="slime-splash:";
        private const float Reach=4f;
        public static bool Splash(AttackEvent contact)=>contact.id?.StartsWith(Prefix,StringComparison.Ordinal)==true;
        private static string ContactId(ActorState actor,string target)=>Prefix+actor.id+":"+actor.lifecycleSequence+":"+target;
        public static bool ValidSplash(AttackEvent contact,ActorState source)
            =>MineType(contact.naturalAttackType) && contact.radius==Reach && contact.naturalAttackVariation==-.2f &&
                contact.originX==contact.endX && contact.originY==contact.endY &&
                (source==null || source.actorType==contact.naturalAttackType && Stationary(source) && contact.id==ContactId(source,contact.naturalAttackTarget));

        public static bool Reaches(RoomLayout room,Vector2 origin,ActorState target)
            =>target!=null && target.player && target.connected && !target.down && target.health>0 &&
                (target.Position-origin).sqrMagnitude<Reach*Reach &&
                RoomVisibility.Clear(room,origin,target.BodyPosition+Vector2.up*.5f);

        public static bool TryActivate(ActorState actor,RoomLayout room,IReadOnlyList<ActorState> players,float dt,Action<AttackEvent> publish)
        {
            if(!Stationary(actor) || actor.down || actor.health<=0 || actor.stunRemaining>0)return false;
            actor.attackCooldown=Mathf.Max(0,actor.attackCooldown-dt);
            if(actor.attackCooldown>0)return false;
            actor.attackCooldown=4f/30f;
            var origin=actor.Position+Vector2.up*.06f;
            bool active=false;
            for(int i=0;i<players.Count;i++)
            {
                var player=players[i];
                float distance=(player.Position-actor.Position).sqrMagnitude;
                if(player.level!=actor.level || distance<=0 || distance>=1.6f*1.6f || !Reaches(room,origin,player))continue;
                active=true;break;
            }
            if(!active)return false;
            actor.creature.mode=Revealed;
            for(int i=0;i<players.Count;i++)
            {
                var target=players[i];
                if(target.level!=actor.level || !Reaches(room,origin,target))continue;
                publish(new AttackEvent {id=ContactId(actor,target.id),attacker=actor.id,level=actor.level,weapon="",
                    naturalAttackType=actor.actorType,naturalAttackTarget=target.id,naturalAttackVariation=-.2f,
                    factoryEnemy=FactoryEnemyScaling.Capture(actor.factoryEnemy),radius=Reach,
                    originX=origin.x,originY=origin.y,endX=origin.x,endY=origin.y});
            }
            return true;
        }

        public static bool Step(ActorState actor,RoomLayout room,IReadOnlyList<ActorState> players,float dt)
        {
            if(actor.creature?.mode!=Hidden || actor.down || actor.health<=0)return false;
            actor.creature.timer-=dt;
            if(actor.creature.timer>0)return false;
            actor.creature.timer=10f/30f;
            var center=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.6f);
            for(int i=0;i<players.Count;i++)
            {
                var player=players[i];
                if(!player.player || !player.connected || player.down || player.level!=actor.level)continue;
                var eye=player.BodyPosition+Vector2.up*(Anatomy.Movement(player).height*.75f);
                var delta=center-eye;
                // UnitSlime visibility 300 px, Unit.look outer cutoff at four times visibility.
                if(delta.x*player.facing<0 && delta.sqrMagnitude>1.6f*1.6f)continue;
                float range=24f;
                if(delta.y<0 && -delta.y>Mathf.Abs(delta.x))range*=.5f+.5f*Mathf.Abs(delta.x/delta.y);
                if(delta.sqrMagnitude>range*range || !RoomVisibility.Clear(room,eye,center))continue;
                actor.creature.mode=Revealed;
                actor.revision++;
                return true;
            }
            return false;
        }
    }
}
