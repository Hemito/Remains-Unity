using System;
using UnityEngine;

namespace Remains.Domain
{
    public static class NpcAttackRules
    {
        public const float PreparationSeconds=.8f;
        public const float CooldownSeconds=2;
        private static readonly INpcWeaponTimingRule standardTiming=new GuardWeaponTiming();
        // Arena sight is bounded by the room. Projectile paths still respect walls.
        internal static bool SeesTarget(ActorState actor,ActorState target,RoomLayout room,Vector2 origin,float height)=>
            NpcCreatureBehaviours.AbsoluteSight(actor)?room.BoundsAt(actor.Position).Contains(target.Position):
                RoomVisibility.Clear(room,origin,target.BodyPosition+Vector2.up*height);

        // connected относится только к сетевым игрокам.
        internal static bool ActiveTarget(ActorState target)=>target!=null && (!target.player || target.connected) &&
            !target.down && target.health>0;
        public static void Begin(ActorState actor,ActorState target)=>TryBegin(actor,target);
        public static bool TryBegin(ActorState actor,ActorState target,INpcWeaponTimingRule timing=null)
        {
            if(actor.down || actor.attackBusy || actor.attackCooldown>0 || target==null || actor.turretControl==TurretControl.Offline ||
                NpcPost.Guard(actor) && !NpcPost.HostileNpc(target))return false;
            if(Remains.Content.ActorTypes.Get(actor.actorType).naturalAttack!=null) return NpcNaturalAttack.Begin(actor,target);
            return BeginWeapon(actor,target.id,timing);
        }
        private const string MinePrefix="held-mine:";
        internal static bool AimingAtMine(ActorState actor)=>actor.attackBusy &&
            actor.attackTarget?.StartsWith(MinePrefix,StringComparison.Ordinal)==true;

        internal static bool TryBeginMine(ActorState actor,MineState mine,INpcWeaponTimingRule timing=null)
        {
            if(actor.down || actor.attackBusy || actor.attackCooldown>0 || actor.climbing || NpcPost.PlayerSide(actor) ||
                !SapientPonies.Is(actor) || !MatchesMine(actor,mine) || string.IsNullOrEmpty(actor.weapon) ||
                Remains.Content.WeaponCatalog.IsMelee(actor.weapon))return false;
            return BeginWeapon(actor,MinePrefix+mine.id,timing);
        }
        private static bool MatchesMine(ActorState actor,MineState mine)=>mine is {holder:not null,triggered:false} &&
            mine.damageHealth!=0 && mine.level==actor.level && mine.id==actor.perception.levitation.mine &&
            mine.holder==actor.perception.levitation.holder;

        private static bool BeginWeapon(ActorState actor,string targetId,INpcWeaponTimingRule timing)
        {
            var action=NpcWeaponActions.Prepare(actor);if(action==null) return false;
            var weapon=Remains.Content.WeaponCatalog.Get(action.weapon);timing ??=standardTiming;
            // A swing (WClub) starts at once and lasts the weapon's rapid; its owner sweeps it meanwhile (NpcMeleeSwings).
            float duration=action.kind==NpcWeaponActions.Reload?weapon.reloadSeconds:action.kind==NpcWeaponActions.Swing?weapon.cooldown:timing.Preparation(actor,weapon);
            if(action.kind==NpcWeaponActions.Reload && EnclaveWing.Rocket(actor.id,weapon.id))duration=1;
            NpcWeaponActions.ValidSeconds(duration,$"actor={actor.id}, kind={action.kind}, weapon={weapon.id}");
            actor.attackId=Guid.NewGuid().ToString("N");actor.attackTarget=targetId;
            actor.npcWeaponAction=action;actor.attackBusy=true;actor.attackRemaining=duration;actor.revision++;return true;
        }
        public static AttackEvent Complete(ActorState actor,ActorState target,RoomLayout room=null)=>Complete(actor,target,room,standardTiming);
        public static AttackEvent Complete(ActorState actor,ActorState target,RoomLayout room,INpcWeaponTimingRule timing)
            =>Complete(actor,target,room,timing,null);
        private static bool AimPoint(ActorState actor,ActorState target,MineState mine,RoomLayout room,out Vector2 end)
        {
            end=default;
            if(AimingAtMine(actor))
            {
                if(!MatchesMine(actor,mine) || actor.attackTarget!=MinePrefix+mine.id)return false;
                end=LevitatedObjects.Center(mine);
                return room!=null && RoomVisibility.Clear(room,Remains.Gameplay.WeaponPose.RangedAnchor(actor),end);
            }
            if(target==null || target.id!=actor.attackTarget || !ActorPresence.IsPresent(target) || target.level!=actor.level ||
                NpcPost.Guard(actor) && !(NpcPost.HostileNpc(target) && ActiveTarget(target)))return false;
            float height=PhoenixTarget.AimHeight(target,.55f);
            end=target.BodyPosition+new Vector2(0,height);
            return room==null || SeesTarget(actor,target,room,Remains.Gameplay.WeaponPose.RangedAnchor(actor),height);
        }
        public static AttackEvent Complete(ActorState actor,ActorState target,RoomLayout room,INpcWeaponTimingRule timing,Func<AttackEvent,bool> prepareShot,MineState mine=null)
        {
            if(actor.down) {Cancel(actor);return null;}
            if(!actor.attackBusy || actor.attackRemaining>0) return null;
            var action=actor.npcWeaponAction;
            if(action?.kind==NpcNaturalAttack.Kind) return NpcNaturalAttack.Complete(actor,target,room);
            if(action?.kind==NpcWeaponActions.Swing)
            {
                // The sweep has fired its contacts; the next swing may follow at once (t_attack back to 0).
                actor.attackBusy=false;actor.attackRemaining=0;actor.attackCooldown=0;
                actor.attackTarget=null;actor.revision++;return null;
            }
            if(action==null || action.kind!=NpcWeaponActions.Shot && action.kind!=NpcWeaponActions.Reload)
            {
                Debug.LogWarning($"Отменено действие NPC без поддержанной привязки: actor={actor.id}, attack={actor.attackId}, kind={action?.kind}.");
                Cancel(actor);return null;
            }
            if(!NpcWeaponActions.StillSelected(actor,action)) {Cancel(actor);return null;}
            var weapon=Remains.Content.WeaponCatalog.Get(action.weapon);timing ??=standardTiming;
            float cooldown=NpcWeaponActions.ValidSeconds(timing.Recovery(actor,weapon),$"actor={actor.id}, recovery, weapon={weapon.id}");
            AttackEvent result=null;
            if(action.kind==NpcWeaponActions.Reload)
            {
                WeaponAmmunition.CompleteReload(actor,weapon);
                if(EnclaveWing.Supplies(actor,weapon.id))cooldown=0;
            }
            else if(AimPoint(actor,target,mine,room,out var end))
            {
                // A turret fires where its gun points (NpcTurret turns it at a limited rate); others aim at the shot.
                if(!NpcCreatureBehaviours.Fixed(Remains.Content.ActorTypes.Get(actor.actorType).behavior)) Remains.Gameplay.NpcWeaponAim.Apply(actor,end,room);
                var pose=Remains.Gameplay.WeaponPose.SampleRanged(actor);
                var origin=pose.Muzzle;
                end=origin+pose.Direction*weapon.range;
                if(room==null || !ShotObstacles.FirstContact(room,Remains.Gameplay.WeaponPose.RangedAnchor(actor),origin).HasValue)
                {
                    var candidate=new AttackEvent {id=actor.attackId,attacker=actor.id,weapon=action.weapon,level=actor.level,
                        factoryEnemy=FactoryEnemyScaling.Capture(actor.factoryEnemy),originX=origin.x,originY=origin.y,endX=end.x,endY=end.y,rangedPose=pose.Capture(actor)};
                    if(WeaponAmmunition.CanSpendShot(actor,weapon,out _) && (prepareShot==null || prepareShot(candidate)) &&
                        WeaponAmmunition.SpendShot(actor,weapon,out _)) result=candidate;
                }
            }
            actor.attackBusy=false;actor.attackRemaining=0;actor.attackCooldown=cooldown;
            actor.attackTarget=null;actor.revision++;return result;
        }
        public static void Cancel(ActorState actor)
        {
            actor.attackBusy=false;actor.attackRemaining=0;actor.attackCooldown=CooldownSeconds;
            actor.attackId=null;actor.attackTarget=null;actor.npcWeaponAction=null;actor.revision++;
        }
        private static void PreserveRobotWeapons(ActorState source,ActorState destination)
        {
            if(source.player || destination.player || source.creature is not {} state ||
                string.IsNullOrEmpty(source.owner) || source.owner!=destination.owner ||
                string.IsNullOrEmpty(source.id) || source.id!=destination.id || source.actorType!=destination.actorType ||
                source.level!=destination.level || source.generation!=destination.generation ||
                source.lifecycleSequence!=destination.lifecycleSequence) return;

            if(GutsyAttack.Model(source.actorType))
            {
                var next=destination.creature??=new NpcCreatureState();
                next.flameSpent=state.flameSpent;
                next.flameReload=state.flameReload;
            }
            else if(SentinelAttack.Model(source.actorType))
            {
                var next=destination.creature??=new NpcCreatureState();
                next.sentinelLaunchAt=state.sentinelLaunchAt;
                next.ramTimer=state.ramTimer;
            }
        }
        public static void CopyProgress(ActorState source,ActorState destination)
        {
            // Built-in weapons advance on the owner independently of the primary attack ID.
            PreserveRobotWeapons(source,destination);
            if(source.attackId!=destination.attackId || source.attackBusy!=destination.attackBusy ||
                !NpcWeaponActions.SameBinding(source.npcWeaponAction,destination.npcWeaponAction)) return;
            destination.attackRemaining=source.attackRemaining;destination.attackCooldown=source.attackCooldown;
        }
    }
}
