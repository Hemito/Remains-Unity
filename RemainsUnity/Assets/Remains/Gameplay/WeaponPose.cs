using UnityEngine;
using Remains.Content;
using Remains.Domain;

namespace Remains.Gameplay
{
    public readonly struct RangedWeaponPose
    {
        public readonly Vector2 Root,Direction,Muzzle;
        public readonly float Angle;
        public readonly bool Mirrored;
        public RangedWeaponPose(Vector2 root,float angle,bool mirrored,WeaponRig rig,float muzzleScale=1)
        {
            Root=root;Angle=angle;Mirrored=mirrored;
            Direction=new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad));
            Muzzle=root+Direction*(rig.muzzleX*muzzleScale)+new Vector2(-Direction.y,Direction.x)*((mirrored?-rig.muzzleY:rig.muzzleY)*muzzleScale);
        }
        public Vector2 Socket(Vector2 local)=>Root+Direction*local.x+new Vector2(-Direction.y,Direction.x)*(Mirrored?-local.y:local.y);
        public RangedShotPose Capture(ActorState actor,string worldId=null)=>new()
        {
            worldId=worldId,rootX=Root.x,rootY=Root.y,angleDegrees=Angle,mirrored=Mirrored,
            weaponItem=actor.equippedWeaponItem,selectionRevision=actor.weaponSelectionRevision,
            actorGeneration=actor.generation,actorLifecycle=actor.lifecycleSequence
        };
    }
    public static class WeaponPose
    {
        public static float AimRadius=>WeaponRigs.AimRadius;
        public static bool FromHorn(ActorState actor)=>actor.player && WeaponCatalog.Contains(actor.weapon) && WeaponCatalog.Get(actor.weapon).CastFromHorn;
        public static float RangedReachLimit(ActorState actor)=>FromHorn(actor) || AtlasWeaponSockets.Enabled(actor)?0:actor.climbing?WeaponRigs.ClimbingAimRadius:AimRadius;
        public static Vector2 RangedAnchor(ActorState actor)=>FromHorn(actor)?HornPose.Position(actor):AtlasWeaponSockets.Enabled(actor)?AtlasWeaponSockets.Anchor(actor):actor.BodyPosition+new Vector2(0,WeaponRigs.AnchorHeight*Anatomy.StanceHeightRatio(actor)+
            (ActorSessionRules.IsPassive(actor) || actor.climbing || actor.crouched?0:Mathf.Clamp(actor.weaponLift,0,WeaponRigs.RaiseHeight)));
        private static Vector2 BaseDirection(ActorState actor)=>new(Mathf.Cos(actor.weaponAngle*Mathf.Deg2Rad),Mathf.Sin(actor.weaponAngle*Mathf.Deg2Rad));
        public static Vector2 Direction(ActorState actor)=>!string.IsNullOrEmpty(actor.weapon) && WeaponRigs.Get(actor.weapon).HasMuzzle?SampleRanged(actor).Direction:BaseDirection(actor);
        public static bool Flip(ActorState actor)=>actor.weaponFlipY;
        private static Vector2 BaseMount(ActorState actor)=>WeaponCatalog.IsGrenade(actor.weapon)?HeldItemPose.Mount(actor):RangedAnchor(actor)+Vector2.right*(Flip(actor)?-1:1)*Mathf.Clamp(actor.weaponReach,0,RangedReachLimit(actor));
        public static RangedWeaponPose SampleRanged(ActorState actor)
            =>RangedPose(actor,BaseMount(actor),actor.weaponAngle,Flip(actor),WeaponRigs.Get(actor.weapon));

        // A mouth-mounted weapon has zero horizontal reach. Preview the aim without
        // changing the rear shooter's replicated weapon pose or facing.
        public static RangedWeaponPose PreviewAtlasAim(ActorState actor,Vector2 target)
        {
            var root=RangedAnchor(actor);var delta=target-root;var rig=WeaponRigs.Get(actor.weapon);
            bool mirrored=delta.x<0;
            return RangedPose(actor,root,RangedAngle(actor,delta,rig,mirrored)*Mathf.Rad2Deg,mirrored,rig);
        }
        private static RangedWeaponPose RangedPose(ActorState actor,Vector2 root,float angle,bool mirrored,WeaponRig rig)
        {
            var grip=Grip(actor);
            if(grip!=Vector2.zero)
            {
                var joint=new RangedWeaponPose(root,angle,mirrored,rig);
                root=joint.Socket(grip);
            }
            if(rig.HasMuzzle && !rig.rootEmitter && actor.weaponRecoil!=null)
            {
                if(!actor.weaponRecoil.IsValid) actor.weaponRecoil.Validate("actor="+actor.id+", item="+actor.equippedWeaponItem);
                root.x+=actor.weaponRecoil.offsetX;angle+=actor.weaponRecoil.angleDegrees;
            }
            return new RangedWeaponPose(root,angle,mirrored,rig);
        }
        public static Vector2 Mount(ActorState actor)=>!string.IsNullOrEmpty(actor.weapon) && WeaponRigs.Get(actor.weapon).HasMuzzle?SampleRanged(actor).Root:BaseMount(actor);
        public static Vector2 Muzzle(ActorState actor)=>SampleRanged(actor).Muzzle;
        public static void Aim(ActorState actor,Vector2 target,RoomLayout room=null)
            => AimCore(actor,target,room,float.PositiveInfinity);

        private static void AimCore(ActorState actor,Vector2 target,RoomLayout room,float maxTurn)
        {
            if(WeaponCatalog.IsGrenade(actor.weapon)) {HeldItemPose.Aim(actor,target,room);return;}
            if(FromHorn(actor)) actor.weaponLift=0;

            // Solve the final angle from the actual support, then spend the frame's turn budget once.
            // Retraction at a wall must use the same starting angle and the original cursor position.
            float previous=actor.weaponAngle;
            void Place(float reach)
            {
                AimWithReach(actor,target,reach);
                LowerUnderCeiling(actor,target,room,reach);
                if(float.IsFinite(maxTurn))
                    actor.weaponAngle=Mathf.MoveTowardsAngle(previous,actor.weaponAngle,maxTurn);
            }
            float limit=RangedReachLimit(actor);
            Place(limit);
            if(limit>0 && room!=null && !string.IsNullOrEmpty(actor.weapon) && WeaponRigs.Get(actor.weapon).HasMuzzle &&
                ShotObstacles.FirstContact(room,RangedAnchor(actor),BaseMuzzle(actor)).HasValue)
                Place(0);
        }
        public static void Aim(ActorState actor,Vector2 target,RoomLayout room,float dt)
        {
            if(actor.player && !string.IsNullOrEmpty(actor.weapon) && !WeaponCatalog.IsGrenade(actor.weapon) &&
                WeaponCatalog.Get(actor.weapon).projectileSpeed>0f)
            {
                float turnSpeed=ProgressionCatalog.Original.WeaponAimDegreesPerSecond(actor.progression,actor.weapon);
                AimCore(actor,target,room,turnSpeed>0f?turnSpeed*Mathf.Max(0f,dt):float.PositiveInfinity);
                return;
            }
            if(actor is not {player:true} || !WeaponCatalog.IsMelee(actor.weapon) ||
                !WeaponCatalog.Get(actor.weapon).meleeAroundHold || AtlasWeaponSockets.Enabled(actor))
            {Aim(actor,target,room);return;}

            float limit=MeleeReachLimit(actor);
            Vector2 previous=BaseDirection(actor)*Mathf.Clamp(actor.weaponReach,0f,limit);
            Aim(actor,target,room);
            Vector2 desired=BaseDirection(actor)*actor.weaponReach;
            float speed=ProgressionCatalog.Original.MeleeFollowSpeed(actor.progression,actor.weapon);
            Vector2 held=previous;
            if(dt>0f)
            {
                // WClub applies half of the remaining offset per 30 Hz source tick.
                Vector2 delta=(desired-previous)*(1f-Mathf.Pow(.5f,30f*dt));
                held+=Vector2.ClampMagnitude(delta,speed*dt);
            }
            actor.weaponReach=held.magnitude;
            if(held.sqrMagnitude>.000001f)
            {
                actor.weaponAngle=Mathf.Atan2(held.y,held.x)*Mathf.Rad2Deg;
                actor.weaponFlipY=held.x<0f;
            }
            RestTip(actor);
        }
        private static void LowerUnderCeiling(ActorState actor,Vector2 target,RoomLayout room,float reachLimit)
        {
            if(room==null || actor.weaponLift<=0 || string.IsNullOrEmpty(actor.weapon) || !WeaponRigs.Get(actor.weapon).HasMuzzle) return;
            var mount=BaseMount(actor);
            if(RoomVisibility.Clear(room,mount-Vector2.up*actor.weaponLift,mount)) return;
            actor.weaponLift=0;AimWithReach(actor,target,reachLimit);
        }
        private static void AimWithReach(ActorState actor,Vector2 target,float reachLimit)
        {
            if(string.IsNullOrEmpty(actor.weapon)) return;
            var rig=WeaponRigs.Get(actor.weapon);
            var delta=target-(rig.HasMuzzle?RangedAnchor(actor):Origin(actor));
            if(delta.sqrMagnitude<.000001f)
            {
                actor.weaponReach=0;
                return;
            }
            actor.weaponFlipY=delta.x<0;
            float angle=Mathf.Atan2(delta.y,delta.x);
            if(rig.HasMuzzle)
            {
                // The support moves horizontally; barrel elevation must not orbit the whole gun around the actor.
                // Retract continuously near the body so the forward muzzle does not overshoot a nearby cursor.
                actor.weaponReach=Mathf.Clamp(Mathf.Abs(delta.x)-rig.muzzleX-.1f,0,reachLimit);
                angle=RangedAngle(actor,target-BaseMount(actor),rig,actor.weaponFlipY);
            }
            else
            {
                var definition=WeaponCatalog.Get(actor.weapon);
                if(definition.meleeAroundHold && !AtlasWeaponSockets.Enabled(actor))
                {
                    // WClub.actions: the weapon floats toward a point off the aim by the blade, clamped to the holding area.
                    float side=delta.x<0?-1:1;
                    delta+=new Vector2(definition.meleeAimOffset.x*side,definition.meleeAimOffset.y)*definition.range;
                    if(delta.sqrMagnitude<.000001f) delta=Vector2.right*side*.001f;
                    actor.weaponFlipY=delta.x<0;angle=Mathf.Atan2(delta.y,delta.x);
                }
                actor.weaponReach=Mathf.Min(delta.magnitude,MeleeReachLimit(actor));
            }
            actor.weaponAngle=angle*Mathf.Rad2Deg;
            if(!rig.HasMuzzle) RestTip(actor);
        }
        // Solve the barrel ray through the aim point, including the authored muzzle offset.
        private static Vector2 Grip(ActorState actor)=>actor.player || string.IsNullOrEmpty(actor.actorType)?Vector2.zero:
            ActorTypes.Get(actor.actorType).raider?.gripOffset??Vector2.zero;
        private static float RangedAngle(ActorState actor,Vector2 delta,WeaponRig rig,bool mirrored)
        {
            float y=rig.muzzleY+Grip(actor).y;
            return Mathf.Atan2(delta.y,delta.x)-Mathf.Asin(Mathf.Clamp((mirrored?-y:y)/Mathf.Max(delta.magnitude,.000001f),-1,1));
        }
        // A levitated weapon held at a given point (an NPC's: Weapon.actions for a non-player owner, 40 px ahead).
        public static void HoldAt(ActorState actor,Vector2 point)
        {
            var delta=point-Origin(actor);
            if(delta.sqrMagnitude<.000001f) delta=Vector2.right*(actor.facing<0?-1:1)*.001f;
            actor.weaponFlipY=delta.x<0;
            actor.weaponReach=Mathf.Min(delta.magnitude,MeleeReachLimit(actor));
            actor.weaponAngle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
            RestTip(actor);
        }
        // Around the held point the blade's end is drawn from the replicated tip; at rest it is the swing's first pose.
        private static void RestTip(ActorState actor)
        {
            if(!WeaponCatalog.Get(actor.weapon).meleeAroundHold || AtlasWeaponSockets.Enabled(actor)) return;
            var tip=Tip(actor.weapon,Origin(actor),BaseDirection(actor),0,actor.weaponReach,MeleeReachLimit(actor));
            actor.weaponTipX=tip.x;actor.weaponTipY=tip.y;
        }
        public static Vector2 HeldPoint(ActorState actor)=>Origin(actor)+BaseDirection(actor)*actor.weaponReach;
        private static Vector2 BaseMuzzle(ActorState actor)=>new RangedWeaponPose(BaseMount(actor),actor.weaponAngle,Flip(actor),WeaponRigs.Get(actor.weapon)).Muzzle;
        public static float MeleeReachLimit(ActorState actor)
        {
            var weapon=WeaponCatalog.Get(actor.weapon);
            float limit=weapon.holdingArea.RadiusFor(actor.climbing);
            return weapon.meleeMotion!=null && actor is {player:true,climbing:false,progression:not null}
                ?limit*ProgressionCatalog.Original.MeleeReachScale(actor.progression)*CampaignSuit.Factor(actor,"meleeR"):limit;
        }
        public static Vector2 Origin(Vector2 actorPosition)=>actorPosition+new Vector2(0,.8f);
        public static Vector2 Origin(ActorState actor)=>actor.BodyPosition+new Vector2(0,.8f*Anatomy.StanceHeightRatio(actor));
        public static Vector2 Tip(string weapon,Vector2 origin,Vector2 direction,float progress,float? restReach=null)
            =>Tip(weapon,origin,direction,progress,restReach,null);

        public static Vector2 Tip(string weapon,Vector2 origin,Vector2 direction,float progress,float? restReach,float? reachLimit)
        {
            var definition=WeaponCatalog.Get(weapon);
            var keys=definition.meleeMotion??throw new System.InvalidOperationException("Нет траектории оружия: "+weapon);
            float rest=Mathf.Clamp(restReach??definition.range,0,reachLimit??definition.holdingArea.radius);
            progress=Mathf.Clamp01(progress);
            int index=1;
            while(index<keys.Length-1 && keys[index].time<progress) index++;
            var from=keys[index-1];var to=keys[index];
            float blend=Mathf.InverseLerp(from.time,to.time,progress);
            float angle=Mathf.Lerp(from.angle,to.angle,blend)*(direction.x<0?-1:1)*Mathf.Deg2Rad;
            var turned=new Vector2(direction.x*Mathf.Cos(angle)-direction.y*Mathf.Sin(angle),direction.x*Mathf.Sin(angle)+direction.y*Mathf.Cos(angle));
            // Around the held point (restReach is then the hold) the reach is a share of the blade.
            if(definition.meleeAroundHold) return origin+direction*rest+turned*(Mathf.Lerp(from.reach,to.reach,blend)*definition.range);
            // In the original hand-authored tracks the resting point is the tip.
            // Translate the entire swing beyond the blade length, keeping its arc and speed.
            float extension=Mathf.Max(0,rest-definition.range);
            float localRest=rest-extension;
            float reach=Mathf.Lerp(from.rest?localRest:from.reach*definition.range,to.rest?localRest:to.reach*definition.range,blend);
            return origin+direction*extension+turned*reach;
        }
    }
}
