using System;
using System.Collections.Generic;
using System.IO;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // One instance per bonded bird. Magazine and deadlines survive a world copy.
    [Serializable]
    public sealed class PhoenixCombat
    {
        public string level,target;
        public int fired;
        public double readyAt,reloadUntil;
        [NonSerialized] internal readonly PhoenixFlight flight=new();
        [NonSerialized] bool tracking;
        [NonSerialized] double seekAt,checkAt;
        [NonSerialized] float remainder;
        [NonSerialized] int revision=-1;

        internal void Validate(string friend)
        {
            if(string.IsNullOrEmpty(friend) || string.IsNullOrEmpty(level) ||
                fired<0 || fired>=WeaponCatalog.Get(PhoenixFlame.Weapon).magazineSize ||
                !double.IsFinite(readyAt) || readyAt<0 || !double.IsFinite(reloadUntil) || reloadUntil<0)
                throw new InvalidDataException("Повреждено состояние атаки жар-феникса у "+friend);
        }

        internal static float Damage(ActorState owner)
        {
            var progress=owner.progression;
            int rank=PhoenixHealth.Empathy(owner);
            return (WeaponCatalog.Get(PhoenixFlame.Weapon).damage+.5f*rank)*(1+.1f*((progress?.Level??1)-1));
        }

        static Vector2 Aim(ActorState enemy)=>enemy.BodyPosition+Vector2.up*(Anatomy.Movement(enemy).height*.5f);
        internal Vector2 Muzzle=>flight.Position+Vector2.up*.38f;

        static bool Ineligible(ActorState enemy)=>!NpcPost.HostileNpc(enemy) ||
            ActorPresence.Hidden(enemy) || NecromancerCombat.Shadow(enemy);

        internal bool CanTarget(CampaignState state,RoomLayout room,ActorState enemy,float damage)
        {
            if(enemy==null || enemy.player || enemy.down || enemy.health<=0 || enemy.level!=level ||
                Ineligible(enemy) ||
                (enemy.BodyPosition-flight.Position).sqrMagnitude>16*16 || room.TurretSightScale(enemy)<1)return false;
            var type=ActorTypes.Get(enemy.actorType);
            if(!type.combatAi || CampaignEnclave.Waiting(state,enemy.id) || !NecromancerCombat.Active(state,enemy) ||
                type.behavior==NpcCreatureBehaviours.Alicorn && !CampaignProgress.AlicornActive(state,enemy,room) ||
                enemy.creature?.alicorn is {arrival:>0} || RaiderAlarm.HoldColdSight(state,enemy) ||
                level=="surf" && enemy.id.StartsWith("surf:12,0:",StringComparison.Ordinal) && !state.conversations.Contains("dialCalam1") ||
                level=="mbase" && enemy.id.StartsWith("mbase:0,0:",StringComparison.Ordinal) && !state.conversations.Contains("dialRanger2"))
                return false;
            if(room.WaterAt(enemy.BodyPosition,Anatomy.Movement(enemy).height)==WaterDepth.Swimming)return false;
            float multiplier=type.DamageMultiplier(DamageTypes.Fire)*FactoryEnemyScaling.RankVulnerability(enemy.factoryEnemy,DamageTypes.Fire);
            float protection=TypeHitProtectionRule.BaseProtection(enemy);
            var armor=EquippedArmorProtection.ReadEquippedPiece(enemy,out float condition);
            protection+=condition*(armor?.Energy??0);
            if(enemy.creature?.ultra is {shield:>0})protection+=15;
            if(enemy.creature?.alicorn is {shield:>0})protection+=enemy.actorType=="alicorn3"?50:25;
            return multiplier>0 && damage*multiplier>=protection+1-5 && RoomVisibility.Clear(room,Muzzle,Aim(enemy));
        }

        internal bool Active=>tracking;
        internal void Suspend()=>tracking=false;

        internal void Step(WorldState world,ActorState owner,RoomLayout room,IReadOnlyList<ActorState> active,
            double now,float delta,Action<AttackEvent> launch)
        {
            var pet=world.campaign.phoenix;
            if(!tracking || level!=owner.level || revision!=pet.whistleRevision)
            {
                if(level!=owner.level)
                {
                    if(reloadUntil>0)reloadUntil=now+WeaponCatalog.Get(PhoenixFlame.Weapon).reloadSeconds;
                    level=owner.level;
                }
                readyAt=0;remainder=0;seekAt=checkAt=now;target=null;
                tracking=true;revision=pet.whistleRevision;
                flight.Start(owner);
            }
            remainder+=Mathf.Min(.2f,delta);
            const float frame=1f/30;
            while(remainder>=frame)
            {
                remainder-=frame;
                Tick(world,owner,room,active,Math.Max(0,now-remainder),launch);
            }
        }

        void Tick(WorldState world,ActorState owner,RoomLayout room,IReadOnlyList<ActorState> active,
            double time,Action<AttackEvent> launch)
        {
            var enemy=target==null?null:world.Find(target);
            if(target!=null && (enemy==null || enemy.down || enemy.health<=0 || enemy.level!=level || Ineligible(enemy) ||
                (flight.Position-owner.Position).sqrMagnitude>144 ||
                time>=checkAt && !CanTarget(world.campaign,room,enemy,Damage(owner))))
            {
                target=null;enemy=null;readyAt=0;seekAt=time+.5;
            }
            if(time>=checkAt)checkAt=time+.5;
            if(enemy==null && time>=seekAt)
            {
                seekAt=time+1;
                float damage=Damage(owner);
                for(int i=0;i<active.Count;i++)
                {
                    var candidate=active[i];
                    if(candidate.player || candidate.level!=level)continue;
                    var current=world.Find(candidate.id);
                    if(!CanTarget(world.campaign,room,current,damage))continue;
                    enemy=current;target=current.id;break;
                }
            }
            flight.Step(owner,room,1f/30,enemy,world);
            if(time+1e-6<reloadUntil)return;
            reloadUntil=0;
            if(enemy==null || (enemy.BodyPosition+Vector2.up*1.6f-flight.Position).sqrMagnitude>16 ||
                room.WaterAt(flight.Position,.76f)==WaterDepth.Swimming || !RoomVisibility.Clear(room,Muzzle,Aim(enemy)))
            {
                readyAt=0;
                return;
            }
            var gun=WeaponCatalog.Get(PhoenixFlame.Weapon);
            if(readyAt==0){readyAt=time+gun.preparationSeconds;return;}
            if(time+1e-6<readyAt)return;
            var aim=Aim(enemy);
            if((aim-Muzzle).sqrMagnitude<.000001f)return;
            var shot=new AttackEvent {id=Guid.NewGuid().ToString("N"),attacker=owner.id,sourcePlayer=true,
                sourceOwner=owner.owner,friendlyFireDecision=world.friendlyFireDecision,level=level,weapon=gun.id,
                originX=Muzzle.x,originY=Muzzle.y,endX=aim.x,endY=aim.y,progressionArmorPiercing=5,
                progressionDamageMultiplier=Damage(owner)/gun.damage};
            shot.rangedPose=new RangedShotPose {worldId=world.worldId,actorGeneration=owner.generation,
                actorLifecycle=owner.lifecycleSequence,rootX=Muzzle.x,rootY=Muzzle.y,mirrored=aim.x<Muzzle.x,
                angleDegrees=Mathf.Atan2(aim.y-Muzzle.y,aim.x-Muzzle.x)*Mathf.Rad2Deg};
            ProjectileLaunch.PrepareOwnerLaunch(shot,gun,(float)EquippedArmorProtection.Roll("phoenix-speed",shot.id,gun.id),
                (float)EquippedArmorProtection.Roll("phoenix-aim",shot.id,gun.id));
            readyAt=time+gun.cooldown;
            if(++fired==gun.magazineSize)
            {
                fired=0;reloadUntil=readyAt+gun.reloadSeconds;readyAt=0;
            }
            launch(shot);
        }
    }
}
