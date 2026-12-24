namespace Remains.Domain
{
    public static class ActorPose
    {
        public static void CopyMotion(ActorState source,ActorState destination)
        {
            destination.Position=source.Position;destination.Velocity=source.Velocity;
            destination.facing=source.facing;destination.pose=source.pose;destination.poseTime=source.poseTime;
            destination.motionSequence=source.motionSequence;
            destination.motionSentAt=source.motionSentAt;destination.motionClockGeneration=source.motionClockGeneration;
            destination.poseSequence=source.poseSequence;destination.poseCorrectionRemaining=source.poseCorrectionRemaining;
            destination.climbing=source.climbing;
            if(source.creature?.hound is {} timers && !source.player && source.actorType==destination.actorType)
                (destination.creature??=new NpcCreatureState()).hound=timers.Copy();
            destination.crouched=source.crouched;
            destination.rest=source.rest;destination.restPose=source.restPose;
            if(!string.IsNullOrEmpty(source.id) && source.id==destination.id && source.owner==destination.owner &&
                source.level==destination.level && source.generation==destination.generation && source.lifecycleSequence==destination.lifecycleSequence)
            {
                if(!destination.player && source.actorType==destination.actorType)
                {
                    DroneMotion.Capture(source)?.Restore(destination);
                    if(source.creature?.patrol!=null || destination.creature?.patrol!=null)
                        AlicornPatrol.Apply(destination,source.creature?.patrol);
                }
                destination.crouchPressSeconds=source.crouchPressSeconds;
                destination.crouchPressConsumed=source.crouchPressConsumed;
            }
            destination.jumpSupportRemaining=source.jumpSupportRemaining;
            destination.stamina=source.stamina;
            destination.staminaExhausted=source.staminaExhausted;
            destination.dashCooldown=source.dashCooldown;
            destination.teleportCooldown=source.teleportCooldown;
            if(source.level==destination.level && source.lifecycleSequence==destination.lifecycleSequence)
            {
                destination.shieldHealth=source.shieldHealth;
                destination.shieldCooldown=source.shieldCooldown;
            }
            if(source.staminaCombatLevel==destination.level &&
                (destination.staminaCombatLevel!=destination.level || source.staminaCombatUntil>destination.staminaCombatUntil))
            {
                destination.staminaCombatLevel=source.staminaCombatLevel;
                destination.staminaCombatUntil=source.staminaCombatUntil;
            }
            destination.airJumpUsed=source.airJumpUsed;
            destination.flightActive=source.flightActive && source.player && source.level==destination.level &&
                source.generation==destination.generation && source.lifecycleSequence==destination.lifecycleSequence;
            if(source.weaponSelectionRevision==destination.weaponSelectionRevision)
            {
                bool copyRecoil=WeaponRecoilReplication.SameSelection(source,destination);
                destination.weapon=source.weapon;destination.weaponAngle=source.weaponAngle;
                destination.weaponFlipY=source.weaponFlipY;
                destination.weaponTipX=source.weaponTipX;destination.weaponTipY=source.weaponTipY;
                destination.weaponReach=source.weaponReach;destination.weaponLift=source.weaponLift;
                if(copyRecoil)
                    destination.weaponRecoil=source.weaponRecoil?.Copy()??WeaponRecoilPose.Neutral(-1);
                HeldItemSelection.CopyPose(source,destination);
            }
        }
        public const string TacticalProne="tacticalProne";
        public static bool IsTacticallyProne(ActorState actor)=>!actor.player && !actor.down && actor.pose==TacticalProne;
        public static string Clip(ActorState actor)=>ActorSessionRules.IsPassive(actor) || IsTacticallyProne(actor)?"down":
            BedRest.Active(actor)?BedRest.Clip(actor):actor.pose;
        // A clip shown at its last frame: a lying body (down or disconnected) and one resting on a bed.
        public static bool HoldsLastFrame(ActorState actor)=>ActorSessionRules.IsPassive(actor) || BedRest.Active(actor);
        public static bool StationaryClimb(ActorState actor)=>actor.climbing && !ActorSessionRules.IsPassive(actor) && System.Math.Abs(actor.vy)<.001f;
        // Longer than any lying-down clip; the pose stays at its last frame afterwards.
        public const float PassiveSettleSeconds=5;
        public static void Advance(ActorState actor,float dt)
        {
            if(ZombieRevival.Rising(actor))
            {
                actor.poseTime=System.Math.Max(0,actor.poseTime-dt);
                return;
            }
            if(actor.pose=="run" && actor.poseCorrectionRemaining>0)
            {
                // Repay phase lead without freezing a running character's cycle.
                // At least half of each positive simulation step remains visible.
                float held=System.Math.Min(System.Math.Max(0,dt)*.5f,actor.poseCorrectionRemaining);
                actor.poseCorrectionRemaining-=held;dt-=held;
            }
            if(StationaryClimb(actor) || IsTacticallyProne(actor)) {actor.poseTime=0;return;}
            // A passive (down or disconnected) body lies still once its fall has played: its pose time is world state
            // sent with every snapshot, so it must not keep growing.
            if(ActorSessionRules.IsPassive(actor))
            {if(actor.poseTime<PassiveSettleSeconds) actor.poseTime=System.Math.Min(PassiveSettleSeconds,actor.poseTime+dt);return;}
            actor.poseTime+=actor.climbing && !ActorSessionRules.IsPassive(actor) && actor.vy<0?-dt:dt;
        }
        public static void Select(ActorState actor,string pose)
        {
            if(actor.pose!=pose) Restart(actor,pose);
        }
        // A new action can start before its previous visual follow-through ends.
        public static void Restart(ActorState actor,string pose)
        {actor.pose=pose;actor.poseTime=0;actor.poseSequence=unchecked(actor.poseSequence+1);actor.poseCorrectionRemaining=0;}
    }
}
