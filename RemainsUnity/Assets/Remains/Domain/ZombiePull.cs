using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitZombie ss 2/7. The caster remembers one victim and one point through
    // wind-up and flight. The host grants the hold once, the victim owns motion.
    public static class ZombiePull
    {
        const string Ready="pull-ready",Pull="pull",Close="pull-close",Prefix="zombie-pull:";
        public static bool Enabled(int power)=>power is 2 or 7;
        public static bool Casting(ActorState actor)=>actor?.creature?.mode is Pull or Close;
        public static bool Holding(ActorState body)=>body?.hold?.token?.StartsWith(Prefix,System.StringComparison.Ordinal)==true;

        public static void Prepare(RaiderMind mind,int power,ActorState actor,RoomLayout room,string victim,Vector2 point)
        {
            mind.pullVictim=victim;
            mind.pullAnchor=actor.Position;
            if(power==2 && point.y-actor.y>120*RaiderBrain.Px)
            {
                float? x=ZombieLeap.Opening(actor,room,point)?.x;
                if(x.HasValue)mind.pullAnchor=new Vector2(x.Value,point.y-70*RaiderBrain.Px);
            }
        }

        public static string Record(RaiderMind mind,ActorState actor)
        {
            if(mind.state is not (RaiderState.Prepare or RaiderState.Super))
            {
                if(actor.creature!=null)actor.creature.pullVictim=null;
                return null;
            }
            var state=actor.creature??=new NpcCreatureState();
            state.pullVictim=mind.pullVictim;
            state.directionX=mind.pullAnchor.x;
            state.directionY=mind.pullAnchor.y;
            state.timer=mind.timer;
            return mind.state==RaiderState.Prepare?Ready:mind.timer>30?Pull:Close;
        }

        public static void Resume(RaiderMind mind,NpcCreatureState state)
        {
            if(state?.mode is not (Ready or Pull or Close))return;
            mind.state=state.mode==Ready?RaiderState.Prepare:RaiderState.Super;
            mind.timer=(int)state.timer;
            mind.pullVictim=state.pullVictim;
            mind.pullAnchor=new Vector2(state.directionX,state.directionY);
            mind.alert=RaiderBrain.MaxAlert;
        }

        // UnitZombie belongs to F_MONSTER (1). Unit.findCel can give priority to
        // the actual attacker from F_RAIDER (2), F_ROBOT (4) or F_PLAYER (100).
        // Never feed this predicate a proximity list to look for new opponents.
        internal static bool CanAnswer(ActorState source,ActorState other)
        {
            if(other is not {player:false,down:false,health:>0} || other.id==source.id ||
                other.level!=source.level || ActorPresence.Hidden(other) || PhoenixTarget.IsBird(other) ||
                other.turretControl==TurretControl.Offline || !NpcPost.HostileNpc(source) ||
                !Enabled(ActorTypes.Get(source.actorType).raider?.zombieSuper??0))return false;
            var type=ActorTypes.Get(other.actorType);
            return type.combatAi && (NpcPost.PlayerSide(other) || DroneCombat.SameFaction(other) ||
                type.behavior is NpcCreatureBehaviours.Raider or NpcCreatureBehaviours.Vortex || other.actorType=="bossnecr");
        }

        static bool CanHold(ActorState source,ActorState victim)=>
            source is {player:false,down:false,health:>0,hold:null,stunRemaining:<=0} && Casting(source) &&
            victim is {down:false,health:>0} && source.level==victim.level && source.creature.pullVictim==victim.id &&
            (victim.player ? victim.connected && Enabled(ActorTypes.Get(source.actorType).raider?.zombieSuper??0) :
                CanAnswer(source,victim) && !NpcCreatureBehaviours.Immobile(ActorTypes.Get(victim.actorType).behavior));

        public static bool Acquire(WorldState world,ActorState source,RoomLayout room)
        {
            if(!Casting(source) || string.IsNullOrEmpty(source.creature.pullVictim))return false;
            var victim=world.Find(source.creature.pullVictim);
            if(!CanHold(source,victim) || !victim.player && source.target!=victim.id || victim.hold!=null || victim.levitationRecovering ||
                !room.BoundsAt(source.Position).Contains(victim.Position))return false;
            ActorHoldRules.Begin(source,victim,Prefix+source.id+":"+source.lifecycleSequence+":"+victim.holdEpoch);
            // An NPC already executing a committed swing or shot finishes it once.
            if(victim.player)victim.hold.pendingAttack=false;
            victim.climbing=false;
            victim.jumpSupportRemaining=0;
            WorldChanges.Mark(world,victim);
            return true;
        }

        // UnitZombie.superSila2 keeps teleUnit until the cast ends. While the
        // player levitates, skip the pull without losing the target or its token.
        public static bool Valid(ActorState source,ActorState victim)=>CanHold(source,victim);

        public static void Move(ActorState body,ActorState source,RoomLayout room,float dt)
        {
            if(!Casting(source) || source.down || source.level!=body.level || body.id!=source.creature.pullVictim)return;
            var anchor=new Vector2(source.creature.directionX,source.creature.directionY);
            var hull=Anatomy.Movement(body);
            const float frame=RaiderBrain.FrameSeconds;
            const float limit=10*RaiderBrain.Px/frame;
            const float acceleration=2*RaiderBrain.Px/(frame*frame);
            static float Axis(float speed,float push)=>push>0?Mathf.Max(speed,Mathf.Min(limit,speed+push)):
                Mathf.Min(speed,Mathf.Max(-limit,speed+push));
            for(float left=dt;left>0;left-=frame)
            {
                float step=Mathf.Min(left,frame);
                var direction=(anchor-body.Position).normalized;
                Vector2 velocity,delta;
                if(body.player)
                {
                    // UnitPlayer.forces damps both axes before the next 2 px/tick pull.
                    // Geometric sum of post-impulse velocities, also for fractional ticks.
                    const float damping=.8f;
                    float retained=Mathf.Pow(damping,step/frame);
                    var terminal=direction*limit;
                    var residual=body.Velocity-terminal;
                    velocity=terminal+residual*retained;
                    delta=terminal*step+residual*(frame*damping*(1-retained)/(1-damping));
                }
                else
                {
                    var push=direction*(acceleration*step);
                    velocity=new Vector2(Axis(body.vx,push.x),Axis(body.vy,push.y));
                    delta=velocity*step;
                }
                var sweep=BodyMotion.Sweep(room,hull,body.Position,delta,delta.y<0,false);
                body.Position=sweep.Feet;
                body.Velocity=sweep.StopBlocked(velocity);
            }
            ActorPose.Select(body,"jump");
        }
    }
}
