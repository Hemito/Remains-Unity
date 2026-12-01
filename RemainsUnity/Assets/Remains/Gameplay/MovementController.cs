using Remains.Domain;
using Remains.Content;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class MovementController
    {
        private readonly RoomLayout room;
        public RoomLayout Room=>room;
        public event System.Action<ActorState> PositionRecovered;
        private readonly ReleasedTapGesture downTap;
        private readonly MovementSettings settings;
        private readonly LadderEntryPose ladderEntry;
        private readonly StandingSupportPose standingPose=new();
        private readonly SlopeLocomotionPose slopePose=new();
        private readonly SprintPreparation sprintPreparation=new();
        private readonly PassengerMotionRegistry passengers=new();
        // Gesture memory only: a launched jump cannot receive lip recovery before landing.
        // This is not a coyote-time timer or a reconstruction of the original jumpnumb.
        private bool jumpSinceSupport;
        private string edgeActorId;
        private long edgeGeneration;
        private int edgeLifecycle;
        private float? droppedSurface;
        private RoomLadder heldLadder;
        private RoomLadder completedUpwardLadder;
        private string ladderActorId;
        private long ladderGeneration;
        private int ladderLifecycle;
        public MovementController(RoomLayout room,MovementSettings settings=null,LadderEntryPose ladderEntry=null)
        {
            this.room=room;this.settings=settings??MovementSettings.Load();this.settings.Validate();
            this.ladderEntry=ladderEntry??new LadderEntryPose();
            downTap=new ReleasedTapGesture(this.settings.doubleTapSeconds);
        }
        // dropThrough: an NPC's decision to pass down through a one-way platform (a player double-taps down instead).
        public void Step(ActorState actor, Vector2 input, bool jump, float dt, bool sprint=false,bool jumpHeld=false,PassengerMotionState passenger=null,float? lookAtX=null,bool dropThrough=false)
        {
            if(lookAtX.HasValue && !float.IsFinite(lookAtX.Value))
                throw new System.InvalidOperationException($"Некорректная цель взгляда: actor={actor?.id}, room={room.id}, lookAtX={lookAtX.Value}.");
            bool recovered=ActorPositionRecovery.Repair(actor,room,"движение");
            if(recovered) PositionRecovered?.Invoke(actor);
            bool dropPressed=downTap.Step(input.y<-.1f,dt) || dropThrough;
            float accelerationTime=sprintPreparation.AccelerationTime(actor,input.x,sprint,dt,settings.sprintPreparationSeconds);
            if(droppedSurface.HasValue && Mathf.Abs(actor.y-droppedSurface.Value)>RoomSupport.ContactTolerance) droppedSurface=null;
            ActorBodySupport.SetDropping(actor,droppedSurface.HasValue);
            if(room.dynamicSurfaces?.Count>0) passenger??=passengers.ForActor(actor);
            if (ActorSessionRules.IsPassive(actor))
            {
                completedUpwardLadder=null;
                PassiveActorMotion.Step(actor,room,dt,settings,passenger);
                return;
            }
            var previous=actor.Position;
            var hull=Anatomy.Movement(actor);
            bool sameLadderActor=ladderActorId==actor.id && ladderGeneration==actor.generation &&
                ladderLifecycle==actor.lifecycleSequence && !recovered;
            if(!sameLadderActor || input.y<=.1f) completedUpwardLadder=null;
            var selected=SelectLadder(actor,sameLadderActor);
            bool wasClimbing=actor.climbing && selected!=null;
            bool detach=jump && input.y<=.1f;
            bool grounded=ActorTerrainMotion.Supported(room,hull,actor.Position) || PassengerMotion.PreviouslySupported(room,hull,actor.Position,dt);
            if(edgeActorId!=actor.id || edgeGeneration!=actor.generation || edgeLifecycle!=actor.lifecycleSequence || recovered || grounded)
                jumpSinceSupport=false;
            edgeActorId=actor.id;edgeGeneration=actor.generation;edgeLifecycle=actor.lifecycleSequence;
            bool endpoint=selected!=null && (actor.y<=selected.bottom+.001f || actor.y>=selected.top-.001f);
            bool stepOff=wasClimbing && (grounded || endpoint) && Mathf.Abs(input.x)>.1f && Mathf.Abs(input.y)<.1f;
            // Unit.checkStairs(2) rejects a solid tile below the feet. A ladder drawn above
            // an intermediate floor must not reattach a descending actor through that floor.
            bool downEntry=grounded && input.y<-.1f && selected!=null && actor.y>selected.bottom+.001f &&
                ActorTerrainMotion.IsClear(room,hull,actor.Position+Vector2.down*RoomSupport.ContactTolerance);
            // Up can catch a ladder in flight; down starts from support or continues an existing hold.
            bool ladder = LadderMotion.Attach(selected,wasClimbing,detach,stepOff,downEntry,input.y,actor.y);
            bool drop=dropPressed && grounded && ActorTerrainMotion.CanDrop(room,hull,actor.Position);
            bool wasCrouched=actor.crouched;
            CrouchMotion.Step(actor,room,settings,input,jump,grounded,ladder,drop,dt);
            hull=Anatomy.Movement(actor);
            if(actor.crouched) {ladder=false;jump=false;}
            actor.Position=PassengerMotion.Carry(room,hull,actor.Position,dt,passenger,
                !ladder && !drop && !(jump && (grounded || wasClimbing)) && actor.vy<=0 && !ActorHoldRules.Active(actor));
            previous=actor.Position;
            if(grounded || drop || ladder) actor.jumpSupportRemaining=0;
            if(drop) { droppedSurface=actor.y;ActorBodySupport.SetDropping(actor,true);actor.vy=-settings.dropSpeed;ladder=false; }
            actor.vx = HorizontalMotion.Step(actor.vx,input.x,grounded || ladder,sprint,dt,settings,actor.crouched,actor.crouched?dt:accelerationTime);
            if (input.x != 0 && !ladder) actor.facing = input.x > 0 ? 1 : -1;
            bool launched=jump && (grounded || wasClimbing) && !drop && !ladder;
            if(launched) jumpSinceSupport=true;
            bool descendingBeforeStep=actor.vy<=0;
            float verticalDistance;
            if (ladder)
            {
                actor.facing=(int)selected.facing;
                var climbVelocity=LadderMotion.Velocity(selected,actor.x,input.y,dt,settings.walkSpeed,settings.climbSpeed,settings.climbDownMultiplier);
                actor.vy=climbVelocity.y;
                // A held body stays at its grip even while horizontal input is pressed.
                actor.vx=climbVelocity.x;
                var nextBody=actor.Position+new Vector2(actor.vx*dt,actor.vy*dt);
                if(wasClimbing && actor.vy<0 && LadderPoseContact.ShouldRelease(actor,room,nextBody))
                {
                    ladder=false;
                    verticalDistance=VerticalMotion.Step(actor,false,jumpHeld,dt,settings);
                }
                else verticalDistance=actor.vy*dt;
            }
            else
            {
                verticalDistance=VerticalMotion.Step(actor,launched,jumpHeld,dt,settings);
            }
            var desired=new Vector2(actor.vx*dt,verticalDistance);
            bool keepFlatPath=actor.player && input.y<=.1f;
            actor.Position=ActorTerrainMotion.Move(room,hull,previous,desired,ladder,droppedSurface,
                excludedSurface:null,bodyTops:true,keepFlatPath:keepFlatPath);
            if(grounded && !actor.crouched && !ladder && !drop && !launched &&
                ActorStepMotion.TryMove(room,hull,previous,desired,actor.Position,settings.stepHeight,out var stepped))
                actor.Position=stepped;
            else if(actor.player && grounded && !actor.crouched && !ladder && !drop && !launched &&
                input.y>.1f &&
                ActorLedgeClimbMotion.TryMove(room,hull,Anatomy.Crouching(actor.anatomy),previous,desired,actor.Position,
                    settings.ledgeClimbHeadBand,out var climbed))
            {
                actor.Position=climbed;
                // Original W-climb temporarily shrinks the body, then attempts to stand
                // in the same simulation step. Keep the smaller hull only under a ceiling.
                actor.crouched=!ActorTerrainMotion.IsClear(room,hull,climbed);
                hull=Anatomy.Movement(actor);
            }
            else if(actor.player && !grounded && !jumpSinceSupport && !actor.crouched && !ladder &&
                !drop && !droppedSurface.HasValue && !launched && descendingBeforeStep && desired.y<=0 &&
                (Mathf.Abs(input.x)>.1f || input.y>.1f && Mathf.Abs(actor.vx)>.1f) &&
                ActorStepMotion.TryAssist(room,hull,previous,desired,actor.Position,settings.stepHeight,out var assisted))
                actor.Position=assisted;
            if(Mathf.Abs(actor.x-previous.x-desired.x)>.0001f) actor.vx=0;
            if(Mathf.Abs(actor.y-previous.y-desired.y)>.0001f) {actor.vy=0;actor.jumpSupportRemaining=0;}
            if(ladder)
            {
                float y=Mathf.Clamp(actor.y,selected.bottom,selected.top);
                actor.y=y;
            }
            bool supported=ActorTerrainMotion.Supported(room,hull,actor.Position);
            if(supported) jumpSinceSupport=false;
            if(ladder && Mathf.Abs(actor.x-selected.x-selected.movementOffset)>=.65f) ladder=false;
            if(ladder && supported && Mathf.Abs(input.y)<.1f &&
                (actor.y<=selected.bottom+.001f || actor.y>=selected.top-.001f)) ladder=false;
            if(ladder && (input.y>.1f && actor.y>=selected.top-.001f || input.y<-.1f && actor.y<=selected.bottom+.001f))
            {
                if(actor.player && input.y>.1f)
                {
                    completedUpwardLadder=selected;
                    actor.vx=0;
                }
                ladder=false;
                // A real landing stops the climb; an unsupported end releases the
                // same body into normal gravity with its existing climb momentum.
                if(supported) actor.vy=0;
            }
            actor.climbing=ladder;
            heldLadder=ladder?selected:null;ladderActorId=actor.id;ladderGeneration=actor.generation;
            ladderLifecycle=actor.lifecycleSequence;
            if(!ladder && lookAtX.HasValue) actor.facing=lookAtX.Value>=actor.x?1:-1;
            if(ActorPose.IsTacticallyProne(actor) &&
                (supported || !ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor.anatomy),actor.Position))) return;
            StanceAnimation.Select(actor,actor.crouched?(Mathf.Abs(actor.vx)>.1f?"crawl":"crouch"):ladder ? ladderEntry.Select(actor,room) : !supported ? AirbornePose.Select(actor,launched,grounded || wasClimbing || drop) : Mathf.Abs(actor.vx) > 0.1f ? sprint ? "run" : "walk" : "idle",wasCrouched,standingPose,room,slopePose);
        }
        private RoomLadder SelectLadder(ActorState actor,bool sameLadderActor)
        {
            // Overlapping entry envelopes at a Z junction must not change an existing grip.
            var held=sameLadderActor?heldLadder:null;
            if(actor.climbing && held!=null && System.Array.IndexOf(room.ladders,held)>=0 && LadderMotion.InReach(held,actor.x,actor.y)) return held;
            // End the up gesture at this landing while it is still in reach.
            if(completedUpwardLadder!=null)
            {
                if(actor.y>=completedUpwardLadder.top-.001f && LadderMotion.InReach(completedUpwardLadder,actor.x,actor.y) &&
                    System.Array.IndexOf(room.ladders,completedUpwardLadder)>=0) return completedUpwardLadder;
                completedUpwardLadder=null;
            }
            return LadderMotion.Select(room.ladders,actor.x,actor.y,actor.climbing,held);
        }
    }
}
