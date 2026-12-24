using Remains.Domain;
using Remains.Content;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class MovementController
    {
        private readonly RoomLayout room;
        private readonly float shipHealth;
        public RoomLayout Room=>room;
        internal RoomQuakes Quakes {get;set;}
        public event System.Action<ActorState> PositionRecovered;
        private readonly ReleasedTapGesture downTap;
        private readonly ReleasedTapGesture leftTap,rightTap;
        private const float DashSpeed=22f*30/50,DashLift=2f*30/50,DashCooldown=1f;
        private readonly MovementSettings settings;
        private readonly LadderEntryPose ladderEntry;
        private readonly StandingSupportPose standingPose=new();
        private readonly SlopeLocomotionPose slopePose=new();
        private readonly SprintPreparation sprintPreparation=new();
        private readonly PassengerMotionRegistry passengers=new();
        // Gesture memory only: a launched jump cannot receive lip recovery before landing.
        private bool jumpSinceSupport;
        private bool wasSwimming;
        public bool SuitTeleported {get;private set;}
        // A late press can launch once from an edge. It grants no standing support or extra air jump.
        private const float EdgeJumpSeconds=.1f;
        private float edgeJumpRemaining;
        private int edgeDamage;
        private Vector2 edgePosition;
        private readonly MovementMagic magic=new();
        // Source: 25 pixels per 30 Hz tick, at 50 source pixels per metre.
        private const float AirJumpHorizontalLimit=25f*30f/(float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
        private string edgeActorId;
        private long edgeGeneration;
        private int edgeLifecycle;
        private float? droppedSurface;
        private RoomLadder heldLadder;
        private RoomLadder completedUpwardLadder;
        private string ladderActorId;
        private long ladderGeneration;
        private int ladderLifecycle;
        private int portalContact=-1;

        private bool EnterPortal(ActorState actor)
        {
            if(room.portals.Length==0 || !actor.player)return false;
            int current=RoomPortal.Contact(room,actor);
            bool entering=current>=0 && (current!=portalContact || edgeActorId!=actor.id ||
                edgeGeneration!=actor.generation || edgeLifecycle!=actor.lifecycleSequence);
            portalContact=current;
            if(!entering || !room.portals[current].TryEnter(room,actor))return false;
            portalContact=RoomPortal.Contact(room,actor);
            return true;
        }
        public MovementController(RoomLayout room,MovementSettings settings=null,LadderEntryPose ladderEntry=null)
        {
            this.room=room;this.settings=settings??MovementSettings.Load();this.settings.Validate();
            if(room.id=="thunder")shipHealth=CreatureCatalog.Load().Require("thunderhead").spawn.InitialHealth;
            this.ladderEntry=ladderEntry??new LadderEntryPose();
            downTap=new ReleasedTapGesture(this.settings.doubleTapSeconds);
            leftTap=new ReleasedTapGesture(this.settings.doubleTapSeconds);
            rightTap=new ReleasedTapGesture(this.settings.doubleTapSeconds);
        }
        // Record the published entry sample before the first simulation interval.
        // Never apply displacement from before this controller took ownership.
        public PassengerMotionState ObserveEntrySupport(ActorState actor)
        {
            var frame=room.dynamicSurfaces;
            if(actor==null || actor.level!=room.id || frame==null || frame.Count==0 || !frame.IsPublished)return null;
            var state=passengers.ForActor(actor);
            state.Observe(frame);return state;
        }
        // dropThrough: explicit NPC request. Player input is resolved against the current support below.
        // Shared controllers are stepped once per body. Only the immediate caller may
        // consume the last contact, before another actor overwrites it.
        internal Vector2 ImpactVelocity {get;private set;}
        internal Vector2 ImpactCorner {get;private set;}

        public void Step(ActorState actor, Vector2 input, bool jump, float dt, bool sprint=false,bool jumpHeld=false,PassengerMotionState passenger=null,float? lookAtX=null,bool dropThrough=false,bool inCombat=false,bool dash=false,Vector2? teleportCursor=null,bool teleportHeld=false,bool trot=false,bool careful=false,bool suitTeleport=false,ActorState ship=null,ThunderBoarding boarding=null)
        {
            ImpactVelocity=default;
            if(lookAtX.HasValue && !float.IsFinite(lookAtX.Value))
                throw new System.InvalidOperationException($"Некорректная цель взгляда: actor={actor?.id}, room={room.id}, lookAtX={lookAtX.Value}.");
            bool recovered=ActorPositionRecovery.Repair(actor,room,"движение");
            ref bool flying=ref actor.flightActive;
            bool small=RatForm.Active(actor);
            if(small)
            {
                actor.crouched=actor.climbing=false;
                flying=false;
            }
            bool hovering=actor.spendingMovementMana;
            actor.spendingMovementMana=false;
            bool portal=EnterPortal(actor);
            bool suit=CampaignSuit.Active(actor);
            bool standard=magic.Teleport(actor,room,portal || small || suit?null:teleportCursor,teleportHeld,dt);
            SuitTeleported=suit && suitTeleport && !portal && !small && teleportCursor.HasValue &&
                CampaignFlight.Blink(actor,room,teleportCursor.Value);
            bool cast=standard || SuitTeleported;
            if(portal || cast)
            {
                recovered=true;
                actor.spendingMovementMana=cast;
                if(portal)hovering=false;
                heldLadder=completedUpwardLadder=null;
            }
            if(recovered) PositionRecovered?.Invoke(actor);
            bool controlChanged=edgeActorId!=actor.id || edgeGeneration!=actor.generation ||
                edgeLifecycle!=actor.lifecycleSequence || recovered;
            if(controlChanged || edgeDamage!=actor.damageSequence || edgePosition!=actor.Position ||
                hovering || ActorSessionRules.IsPassive(actor))edgeJumpRemaining=0;
            if(controlChanged && !SuitTeleported || ActorSessionRules.IsPassive(actor)) flying=false;
            bool sky=suit && !small && !ActorSessionRules.IsPassive(actor) && room.IsOpenSkyAt(actor.Position);
            if(sky)
            {
                flying=true;
                jump=jumpHeld=dash=false;
                actor.climbing=actor.crouched=false;
                actor.jumpSupportRemaining=0;
            }
            if(controlChanged)
            {
                leftTap.Reset();rightTap.Reset();downTap.Reset();
                droppedSurface=null;
            }
            bool dashLeft=actor.player && leftTap.Step(input.x<-.1f,dt);
            bool dashRight=actor.player && rightTap.Step(input.x>.1f,dt);
            actor.dashCooldown=Mathf.Max(0,actor.dashCooldown-dt);
            if(actor.dashCooldown>.5f) jump=false;
            careful &= actor.player && !actor.climbing && !actor.crouched && !flying;
            sprint &= !careful && PlayerStamina.CanRun(actor);
            bool dropPressed=downTap.Step(input.y<-.1f,dt) || dropThrough;
            // The delay models held player input. NPCs sharing this controller have independent AI commands.
            float accelerationTime=actor.player
                ?sprintPreparation.AccelerationTime(actor,input.x,sprint,dt,settings.sprintPreparationSeconds)
                :dt;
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
            bool quakeTick=false;
            int quake=Quakes?.Strength(actor,out quakeTick)??0;
            // UnitPlayer.control: strong shaking releases ladders and ignores shelves.
            bool shaken=actor.player && quake>5;
            var selected=small || shaken || CurseEffects.Fettered(actor)?null:SelectLadder(actor,sameLadderActor);
            bool wasClimbing=actor.climbing && selected!=null;
            bool detach=jump && input.y<=.1f;
            bool downHeld=actor.player && input.y<-.1f;
            bool grounded=!sky && (ActorTerrainMotion.Supported(room,hull,actor.Position) || PassengerMotion.PreviouslySupported(room,hull,actor.Position,dt));
            // Crossing a beam exactly at the end of a tick must not reattach the feet or a ladder.
            if(grounded && (downHeld || shaken) && actor.vy<0 && !wasClimbing && ActorTerrainMotion.CanDrop(room,hull,actor.Position))
                grounded=false;
            bool physicalSupport=grounded;
            // Ground snapping tolerates 2 cm. A falling body in that band has not landed yet.
            bool quakeContact=quakeTick && physicalSupport && actor.vy==0;
            bool stride=!shaken && !sky && actor.player && sprint && !actor.crouched && !actor.climbing && !recovered &&
                Mathf.Abs(input.y)<=.1f && input.x*actor.vx>settings.walkSpeed && actor.vy==0 && !droppedSurface.HasValue;
            if(!grounded && stride && ActorStepMotion.CanSpanGap(room,hull,actor.Position,Mathf.Abs(actor.vx)))
                grounded=true;
            if(controlChanged || grounded)
                jumpSinceSupport=actor.airJumpUsed;
            if(recovered || grounded) actor.airJumpUsed=false;
            edgeActorId=actor.id;edgeGeneration=actor.generation;edgeLifecycle=actor.lifecycleSequence;
            bool endpoint=selected!=null && (actor.y<=selected.bottom+.001f || actor.y>=selected.top-.001f);
            bool stepOff=wasClimbing && (grounded || endpoint) && Mathf.Abs(input.x)>.1f && Mathf.Abs(input.y)<.1f;
            // Unit.checkStairs(2) rejects a solid tile below the feet. A ladder drawn above
            // an intermediate floor must not reattach a descending actor through that floor.
            bool downEntry=grounded && input.y<-.1f && selected!=null && actor.y>selected.bottom+.001f &&
                ActorTerrainMotion.IsClear(room,hull,actor.Position+Vector2.down*RoomSupport.ContactTolerance);
            // Up can catch a ladder in flight; down starts from support or continues an existing hold.
            bool ladder = !flying && LadderMotion.Attach(selected,wasClimbing,detach,stepOff,downEntry,input.y,actor.y);
            var water=room.WaterAt(actor.Position,hull.height);
            bool swimming=water==WaterDepth.Swimming && !ladder;
            bool ascend=jump || jumpHeld;
            // UnitPlayer replenishes five jump ticks underwater. Holding Space through
            // the surface spends the remaining ticks as a short ordinary jump.
            bool surfaceJump=wasSwimming && !controlChanged && edgePosition==actor.Position &&
                actor.player && ascend && !ladder && !grounded && water==WaterDepth.Shallow && actor.vy>0;
            wasSwimming=swimming;
            if(swimming){grounded=false;jump=false;sprint=false;}
            // Down + jump releases the grip in the direction of descent. A solid
            // landing still supports the actor. Only a one-way top can be crossed.
            bool releaseDown=actor.player && jump && input.y<-.1f && Mathf.Abs(input.x)<=.1f &&
                !swimming && (wasClimbing || downEntry);
            // UnitPlayer 1.04: S + jump on a shelf, S alone in the air. Preserve lateral ladder jumps.
            bool dropChord=downHeld && (jump || jumpHeld) && !wasClimbing && !swimming && !flying;
            bool dropSurface=!sky && (dropPressed || dropChord || releaseDown) && grounded && ActorTerrainMotion.CanDrop(room,hull,actor.Position);
            bool drop=dropSurface || (releaseDown && !grounded);
            bool wasCrouched=actor.crouched;
            // Holding S through a fall does not start a new S press at touchdown.
            bool descendingThrough=downHeld && !ladder && !swimming && !flying && !physicalSupport && actor.vy<0;
            if(!small && !sky)CrouchMotion.Step(actor,room,settings,input,jump,grounded,ladder,drop || descendingThrough,dt);
            hull=Anatomy.Movement(actor);
            if(actor.crouched) {ladder=false;jump=false;}
            bool dashing=!small && (dash || sprint && (dashLeft || dashRight)) && grounded && !drop && !ladder && !actor.crouched &&
                actor.dashCooldown<=0 && PlayerStamina.CanDash(actor);
            if(dashing) jump=false;
            actor.Position=PassengerMotion.Carry(room,hull,actor.Position,dt,passenger,
                !ladder && !drop && !(jump && (grounded || wasClimbing)) && actor.vy<=0 && !ActorHoldRules.Active(actor));
            previous=actor.Position;
            if(grounded || drop || ladder) actor.jumpSupportRemaining=0;
            if(drop)
            {
                if(dropSurface) {droppedSurface=actor.y;ActorBodySupport.SetDropping(actor,true);}
                if(releaseDown) actor.vx=0;
                actor.vy=-settings.dropSpeed;
                ladder=false;
            }
            float runSpeedMultiplier=sprint && grounded && !ladder && !actor.crouched && actor is {player:true,progression:not null}
                ?ProgressionCatalog.Original.RunSpeedMultiplier(actor.progression):1f;
            if(!small && sprint && grounded && !ladder && !actor.crouched && actor.player && !string.IsNullOrEmpty(actor.weapon))
                runSpeedMultiplier*=ProgressionCatalog.Original.HeldWeaponRunScale(actor.progression,actor.weapon);
            bool agile=!actor.player && actor.factoryEnemy?.ActiveRank()==4;
            float walkSpeedMultiplier=agile?1.4f:1f;
            if(agile)runSpeedMultiplier*=1.25f;
            if(!ladder && actor is {player:true,progression:not null})
            {
                var trauma=ProgressionCatalog.Original.LegTraumaMotion(actor.progression);
                trauma.walk*=CampaignSuit.Factor(actor,"allSpeedMult");
                walkSpeedMultiplier=trauma.walk;
                runSpeedMultiplier*=trauma.walk*trauma.run;
            }
            if(careful && grounded && !ladder && !swimming && !actor.crouched)
            {
                const float speed=3f*30f/(float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
                if(settings.walkSpeed*walkSpeedMultiplier>speed)
                {
                    walkSpeedMultiplier=speed/settings.walkSpeed;
                    accelerationTime=Mathf.Max(0,accelerationTime)*.4f;
                }
            }
            float swimMultiplier=swimming?walkSpeedMultiplier*ItemModifiers.Scale(actor.progression,"speedPlavMult"):1f;
            if(grounded && actor.player && !ladder && !swimming)
            {
                float damping=Stimulants.Scale(actor.progression,"tormoz");
                if(damping!=1)actor.vx*=Mathf.Pow(damping,30f*dt);
            }
            if(water==WaterDepth.Shallow && !ladder)actor.vx*=Mathf.Pow(.5f,30f*dt);
            if(!suit || !flying)actor.vx = swimming?SwimmingMotion.Horizontal(actor.vx,input.x,dt,settings,swimMultiplier):HorizontalMotion.Step(actor.vx,input.x,grounded || ladder,sprint,dt,settings,
                actor.crouched,actor.crouched?dt:accelerationTime,runSpeedMultiplier,walkSpeedMultiplier,agile?walkSpeedMultiplier:1f);
            if(dashing)
            {
                float direction=dash?(Mathf.Abs(input.x)>.1f?Mathf.Sign(input.x):actor.facing<0?-1:1):dashLeft?-1:1;
                actor.vx=direction*Mathf.Max(DashSpeed,actor.vx*direction);
                actor.vy+=DashLift;
                actor.jumpSupportRemaining=0;
                actor.dashCooldown=DashCooldown;
                actor.airJumpUsed=true;
                jumpSinceSupport=true;
                PlayerStamina.SpendDash(actor,inCombat);
            }
            if (input.x != 0 && !ladder) actor.facing = input.x > 0 ? 1 : -1;
            bool edgeEligible=actor.player && !drop && !ladder && !wasClimbing && !swimming && !dashing &&
                !recovered && !actor.crouched && !actor.airJumpUsed && !droppedSurface.HasValue && actor.vy<=0;
            bool lateJump=edgeEligible && edgeJumpRemaining>0;
            bool launched=(surfaceJump || jump && (grounded || wasClimbing || lateJump)) && !drop && !ladder;
            if(ladder) actor.airJumpUsed=false;
            bool airJump=false;
            bool flightToggle=!small && jump && !launched && !wasClimbing && !grounded;
            if(!sky && (flying || flightToggle))
            {
                if(!actor.player || actor.crouched || ladder || swimming || drop || grounded || recovered && !SuitTeleported ||
                    (!CampaignSuit.Active(actor) && Stimulants.Add(actor.progression,"ableFly")<=0) || room.IsLevitationDisabledAt(actor.Position))
                    flying=false;
                else if(flightToggle)
                {
                    flying=!flying;
                    jumpSinceSupport=actor.airJumpUsed=true;
                    actor.jumpSupportRemaining=0;
                    actor.vy=0;
                }
            }
            if(!small && jump && !launched && !grounded && !ladder && !drop && !actor.airJumpUsed && !room.IsLevitationDisabledAt(actor.Position) &&
                actor is {player:true,progression:not null})
            {
                var progression=ProgressionCatalog.Original;
                float impulse=progression.AirJumpBaseImpulse(actor.progression);
                if(impulse>0f)
                {
                    airJump=actor.airJumpUsed=true;
                    actor.vy=impulse*progression.JumpSpeedMultiplier(actor.progression);
                    float side=input.x<-.1f?-1f:input.x>.1f?1f:0f;
                    actor.vx=Mathf.Clamp(actor.vx+side*impulse*.5f,-AirJumpHorizontalLimit,AirJumpHorizontalLimit);
                    actor.jumpSupportRemaining=jumpHeld?.3f:0f;
                }
            }
            if(launched || airJump) jumpSinceSupport=true;
            bool descendingBeforeStep=actor.vy<=0;
            float gravity=room.GravityAt(actor.Position+Vector2.up*(hull.height*.25f));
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
                    verticalDistance=VerticalMotion.Step(actor,false,jumpHeld,dt,settings,gravity);
                }
                else verticalDistance=actor.vy*dt;
            }
            else if(flying)
            {
                float walk=settings.walkSpeed*walkSpeedMultiplier,run=settings.runSpeed*runSpeedMultiplier;
                var velocity=suit?CampaignFlight.Velocity(actor,input,sprint,sky,walk,run,settings.groundAcceleration,dt,
                    sky?ThunderFlight.Pull(ship,actor,shipHealth,boarding):default):
                    Vector2.ClampMagnitude(input,1)*(sprint && actor.mana>20?run:1.3f*walk);
                actor.vx=velocity.x;
                actor.vy=velocity.y;
                verticalDistance=actor.vy*dt;
            }
            else if(swimming)
                verticalDistance=SwimmingMotion.Vertical(actor,input.y,ascend,dt,settings,swimMultiplier);
            else
            {
                bool levitating=!small && !grounded && !launched && !airJump && !dashing && !drop && !recovered &&
                    jumpHeld && (actor.vy<=0 || hovering) && MovementMagic.Hover(actor,room,input.y,dt);
                verticalDistance=levitating?actor.vy*dt:VerticalMotion.Step(actor,launched,jumpHeld,dt,settings,gravity);
                if(surfaceJump)actor.jumpSupportRemaining=Mathf.Min(actor.jumpSupportRemaining,Mathf.Max(0,4f/30-dt));
            }
            if(quakeContact && !ladder && !swimming && !flying && !launched && !drop && !dashing && !hovering &&
                dt>0 && Quakes.TryLift(actor,quake))verticalDistance=actor.vy*dt;
            var pull=CurseEffects.Pull(actor,dt);
            actor.Velocity+=pull;
            verticalDistance+=pull.y*dt;
            var desired=new Vector2(actor.vx*dt,verticalDistance);
            if(sky)
            {
                var bounded=CampaignFlight.Confine(room.BoundsAt(previous),hull,previous,desired);
                if(Mathf.Abs(bounded.x-desired.x)>.0001f)actor.vx=0;
                if(Mathf.Abs(bounded.y-desired.y)>.0001f)actor.vy=0;
                desired=bounded;
            }
            bool keepFlatPath=!flying && !swimming && actor.player && input.y<=.1f;
            bool passPlatforms=shaken || sky || suit && flying || downHeld && !ladder && !flying && (!physicalSupport || drop);
            var sweep=BodyMotion.Sweep(room,hull,previous,desired,ladder || swimming || passPlatforms,true,droppedSurface:droppedSurface,keepFlatPath:keepFlatPath);
            actor.Position=sweep.Feet;
            if(grounded && !actor.crouched && !ladder && !drop && !launched && !dashing &&
                ActorStepMotion.TryMove(room,hull,previous,desired,actor.Position,settings.stepHeight,out var stepped))
                actor.Position=stepped;
            else if(!small && actor.player && (grounded || water!=WaterDepth.Dry) && !actor.crouched && !ladder && !drop && !launched && !dashing &&
                input.y>.1f &&
                ActorLedgeClimbMotion.TryMove(room,hull,Anatomy.Crouching(actor.anatomy),previous,desired,actor.Position,
                    settings.ledgeClimbHeadBand,out var climbed,fromWater:!grounded))
            {
                actor.Position=climbed;
                if(!grounded)actor.vy=0;
                // Original W-climb temporarily shrinks the body, then attempts to stand
                // in the same simulation step. Keep the smaller hull only under a ceiling.
                actor.crouched=!ActorTerrainMotion.IsClear(room,hull,climbed);
                hull=Anatomy.Movement(actor);
            }
            else if(actor.player && !swimming && !grounded && !jumpSinceSupport && !actor.crouched && !ladder &&
                !passPlatforms && !drop && !droppedSurface.HasValue && !launched && descendingBeforeStep && desired.y<=0 &&
                (Mathf.Abs(input.x)>.1f || input.y>.1f && Mathf.Abs(actor.vx)>.1f) &&
                ActorStepMotion.TryAssist(room,hull,previous,desired,actor.Position,settings.stepHeight,out var assisted))
                actor.Position=assisted;
            bool spanning=stride && grounded && !drop && !ladder && !swimming && !launched && !dashing &&
                actor.y<previous.y && Mathf.Abs(actor.x-previous.x-desired.x)<.0001f &&
                ActorStepMotion.CanSpanGap(room,hull,new Vector2(actor.x,previous.y),Mathf.Abs(actor.vx));
            // The horizontal sweep already cleared the hull at previous.y.
            if(spanning) {actor.y=previous.y;actor.vy=0;}
            if(!swimming && !ladder && actor.Position==sweep.Feet)
            {
                ImpactCorner=sweep.Corner;
                ImpactVelocity=new Vector2(sweep.BlockedX?actor.vx:0,
                    Mathf.Abs(actor.y-sweep.Corner.y-desired.y)>.0001f?actor.vy:0);
            }
            BodyMotion.ResolveActor(actor,sweep,previous,desired);
            if(ladder)
            {
                float y=Mathf.Clamp(actor.y,selected.bottom,selected.top);
                actor.y=y;
            }
            bool supported=!sky && (spanning || ActorTerrainMotion.Supported(room,hull,actor.Position));
            if(supported && quake>0 && actor.vy>0 && !ladder)supported=false;
            if(supported && passPlatforms && actor.vy<0 && ActorTerrainMotion.CanDrop(room,hull,actor.Position))
                supported=false;
            if(!edgeEligible || supported || launched || airJump || actor.spendingMovementMana)edgeJumpRemaining=0;
            else if(physicalSupport && input.x*actor.vx>0 && actor.vy<=0)
            {
                edgeJumpRemaining=EdgeJumpSeconds;
                edgeDamage=actor.damageSequence;
            }
            else edgeJumpRemaining=Mathf.Max(0,edgeJumpRemaining-dt);
            edgePosition=actor.Position;
            if(supported) {flying=false;jumpSinceSupport=false;actor.airJumpUsed=false;}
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
            bool running=!dashing && sprint && grounded && supported && !ladder && !drop && !actor.crouched &&
                Mathf.Abs(input.x)>.1f && Mathf.Abs(actor.x-previous.x)>.00001f && Mathf.Abs(actor.vx)>.00001f;
            if(!dashing) PlayerStamina.Step(actor,running,launched,inCombat,dt);
            if(ActorPose.IsTacticallyProne(actor) &&
                (supported || !ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor.anatomy),actor.Position))) return;
            StanceAnimation.Select(actor,actor.crouched?(Mathf.Abs(actor.vx)>.1f?"crawl":"crouch"):ladder ? ladderEntry.Select(actor,room) : !supported ? AirbornePose.Select(actor,launched || airJump || dashing,grounded || wasClimbing || drop) : PlayerGait.GroundPose(actor,sprint,settings,runSpeedMultiplier,walkSpeedMultiplier,trot),wasCrouched,standingPose,room,slopePose);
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
