using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class NpcController
    {
        private readonly CoopSession session;
        private readonly SimulationGeometry geometry;
        private readonly NpcSenses senses;
        internal RoomQuakes Quakes {get;set;}
        internal float HearingRadius=>senses.MaxHearingDistance;
        internal void HearQuake(ZombieQuakeMessage pulse,Rect bounds,IReadOnlyList<ActorState> listeners)
            =>senses.EmitNoise(pulse.source+":quake:"+pulse.serial,pulse.level,pulse.position,false,listeners,
                noiseVolume:ZombieQuake.Volume(pulse.start),bounds:bounds,exclude:pulse.source);
        internal void HearChime(HazardEventMessage message,IReadOnlyList<ActorState> listeners)
            =>senses.EmitNoise(message.hazard,message.level,new Vector2(message.x,message.y),false,listeners,message.kind==SessionHazards.Laser);
        internal void HearSiren(FactorySignal signal,int pulse,IReadOnlyList<ActorState> listeners)
            =>senses.EmitNoise(signal.id+":"+pulse,signal.level,signal.Position,true,listeners);
        public Func<string,Vector2,float?> LevelBrightness {set=>senses.LevelBrightness=value;}
        private readonly Remains.Content.MovementSettings movementSettings;
        private readonly Dictionary<(string level,string type),MovementController> movement=new();
        private readonly List<(string level,string type)> retiredMovement=new();
        private readonly NpcCreatureController creatures=new();
        private readonly NpcRaiderController raiders;
        internal GrenadeWarnings GrenadeWarnings {set=>raiders.Warnings=value;}
        private readonly Action<ActorState,Vector2,Vector2> terrainContact;
        private readonly Dictionary<string,List<ActorState>> downed=new(StringComparer.Ordinal);
        // A raider revives a downed ally of its kind within this distance on its level.
        private const float ReviveSearch=10;
        private readonly WeaponRechargeController recharge;
        // The owner's damage receiver: a spider mine destroys itself through it (NpcCreatureController.Detonates).
        private readonly CombatController combat;
        public NpcController(CoopSession session,SimulationGeometry geometry,CombatController combat=null)
        {
            this.session=session;this.geometry=geometry;this.combat=combat;
            creatures.VortexContact+=session.ReportVortexContact;
            terrainContact=session.ReportTerrainContact;
            creatures.TerrainContact+=terrainContact;
            recharge=new WeaponRechargeController(session);
            movementSettings=Remains.Content.MovementSettings.Load();
            raiders=new NpcRaiderController(movementSettings);
            senses=new NpcSenses(session,geometry);
            raiders.HeldObjects=senses.Levitated;
            if(combat!=null)
            {
                combat.NpcDamaged+=Alarm;
                combat.ContactObserved+=OnContact;
            }
            session.AttackReceived+=raiders.Heard;
            session.Changed+=()=>
            {
                retiredMovement.Clear();
                foreach(var pair in movement)
                    if(!ReferenceEquals(pair.Value.Room,geometry.Find(pair.Key.level))) retiredMovement.Add(pair.Key);
                foreach(var key in retiredMovement) movement.Remove(key);
            };
        }
        // The ground movement of an NPC type: the player's settings with a natural attacker's approach speed, or the walk
        // and jump of a walking family's own motion (spider mine, roller: AllData move). Unity serializes the motion of
        // every type, so an unauthored one is all zeros and keeps the player's values.
        public static Remains.Content.MovementSettings Movement(Remains.Content.MovementSettings player,Remains.Content.ActorTypeDefinition definition)
        {
            var settings=Remains.Serialization.StateJson.Copy(player);
            bool walks=!NpcCreatureBehaviours.Flies(definition.behavior);
            if(definition.naturalAttack!=null && !NpcCreatureBehaviours.Immobile(definition.behavior)) {settings.walkSpeed=definition.naturalAttack.approachSpeed;settings.runSpeed=Math.Max(settings.runSpeed,settings.walkSpeed);}
            else if(walks && definition.motion?.walkSpeed>0) {settings.walkSpeed=definition.motion.walkSpeed;settings.runSpeed=Math.Max(settings.runSpeed,settings.walkSpeed);}
            if(definition.behavior==NpcCreatureBehaviours.Hellhound)settings.runSpeed=definition.motion.runSpeed;
            if(definition.id=="bossnecr")settings.runSpeed=settings.walkSpeed*3;
            if(walks && definition.motion?.jumpSpeed>0) settings.jumpSpeed=definition.motion.jumpSpeed;
            return settings;
        }
        private readonly System.Random turretRandom=new();
        private readonly ConnectedPlayers connected=new();
        // Unit.damage calls alarma: a turret shot from behind must not go on sweeping.
        private void OnContact(AttackEvent attack,ActorState target)
        {
            if(attack.naturalAttackType!="bloat6" || attack.naturalAttackTarget!=target.id)return;
            var source=session.World.Find(attack.attacker);
            if(source!=null && source.owner==session.LocalOwner)BloatCombat.Bite(source,target);
        }
        readonly PhoenixTarget phoenix=new();
        ActorState Bird()
        {
            var pose=session.PhoenixSample;
            var world=session.World;
            if(!pose.Matches(world,pose.level) ||
                world.Find(pose.friend) is not {player:true,connected:true,down:false,health:>0} owner ||
                owner.level!=pose.level || geometry.Find(owner.level) is not {} room ||
                !PhoenixCompanion.CanFollow(owner,room))return null;
            return phoenix.Read(world.campaign.phoenix,pose.level,pose.position);
        }
        private void Alarm(ActorState actor,AttackEvent attack)
        {
            var type=Remains.Content.ActorTypes.Get(actor.actorType);
            var attacker=session.World.Find(attack.attacker);
            if(actor.down || attacker==null) return;
            if(attack.weapon==PhoenixFlame.Weapon && attack.attacker==session.PhoenixSample.friend &&
                senses.TrackPhoenix(actor,Bird()))
            {
                actor.revision++;
                return;
            }
            if(attacker.player && attack.weapon!=PhoenixFlame.Weapon && session.PhoenixSample.Targets(actor.target))
            {
                actor.target=null;
                actor.revision++;
            }
            if(ZombiePull.Enabled(type.raider?.zombieSuper??0) && !NpcPost.PlayerSide(actor))
            {
                if(!attacker.player && senses.TrackPullAttacker(actor,attacker))
                    actor.revision++;
                else if(attacker.player && actor.target!=null && ZombiePull.CanAnswer(actor,session.World.Find(actor.target)))
                {
                    actor.target=null;
                    actor.revision++;
                }
                return;
            }
            if(NpcPost.Guard(actor))
            {
                if(!NpcPost.HostileNpc(attacker) || actor.turretControl!=TurretControl.Normal)return;
                if(NpcCreatureBehaviours.Fixed(type.behavior))NpcTurret.Alarm(actor,type,attacker.Position);
                senses.Alarm(actor,attacker);
                actor.revision++;
                return;
            }
            if(!NpcCreatureBehaviours.Fixed(type.behavior) || !attacker.player)return;
            if(NpcTurret.Alarm(actor,type,attacker.Position)) {senses.Alarm(actor,attacker);actor.revision++;}
        }
        bool StepSentinel(ActorState actor,ActorState target,RoomLayout room)
        {
            if(!session.LevelTime.HasLocal(actor.level))return true;
            double now=session.LevelTime.ReadLocal(actor.level);
            var action=SentinelAttack.Select(actor,target,now);
            if(action==SentinelAttack.Action.None)return true;
            var attack=action==SentinelAttack.Action.Launch
                ? CreatureSpells.Shot(actor,target,SentinelAttack.Rocket,room)
                : NpcNaturalAttack.Touch(actor,target,NpcNaturalAttack.Variation(1,turretRandom));
            if(attack==null)return true;
            bool rocket=action==SentinelAttack.Action.Launch;
            var volley=rocket?session.PrepareVolley(attack):null;
            if(rocket && volley==null)return true;
            SentinelAttack.Record(actor,action,now,target.player);
            if(rocket)session.FireVolley(volley);
            else session.FirePrepared(attack);
            return PublishAndRetain(actor);
        }

        void FireBattery(ActorState ship,int slot)
        {
            var volley=session.PrepareVolley(ThunderBatteryShot.Create(ship,slot));
            if(volley==null)return;
            var flight=ship.creature.thunder;
            foreach(var shot in volley)
                if(shot.weapon==ThunderSalvo.Weapon)
                    shot.fuseDistance=ThunderSalvo.Distance(shot,flight.battery.aimedPoint,flight.Scale,turretRandom);
            session.FireVolley(volley);
        }

        void StepScythe(ActorState actor,float dt)
        {
            var flight=actor.creature?.scythe??throw new System.InvalidOperationException("Без траектории "+actor.id);
            var room=geometry.Get(actor.level);
            if(room.alicornArena is not {} origin)throw new System.InvalidOperationException("Нет зала "+actor.id);
            var fight=AlicornFight.At(actor.level)??throw new System.InvalidOperationException("Нет владельца лезвия "+actor.id);
            var boss=session.World.Find(fight.Boss);
            if(!session.LevelTime.HasLocal(actor.level))return;
            double now=session.LevelTime.ReadLocal(actor.level);
            if(!flight.Move(actor,boss,room.BoundsAt(origin+Vector2.one),now,out bool armed))
            {
                if(combat==null)throw new System.InvalidOperationException("Нет обработчика исчезновения "+actor.id);
                if(combat.SelfDestruct(actor,"end:"+actor.id+":"+actor.lifecycleSequence))session.PublishActor(actor);
                return;
            }
            actor.attackCooldown=Mathf.Max(0,actor.attackCooldown-dt);
            if(armed && flight.Touch(actor,session.World.Find(flight.victim),turretRandom) is {} attack)
                session.Fire(attack);
        }
        void AdvanceWeapon(ActorState actor,float dt,bool natural)
        {
            if(!natural) recharge.Step(actor,dt,actor.attackBusy?dt:actor.attackCooldown);
            actor.attackCooldown=Mathf.Max(0,actor.attackCooldown-dt);
        }

        void AdvanceAttack(ActorState actor,ActorState target,RoomLayout room,float dt,bool raider,bool drone,MineState mine=null)
        {
            actor.attackRemaining-=dt;
            if(actor.attackRemaining<=0)
            {
                // The shot as its volley, as a player's (pellet weapons fire all their pellets).
                System.Collections.Generic.List<AttackEvent> volley=null;
                var attack=NpcAttackRules.Complete(actor,target,room,session.Rules.NpcWeaponTiming,
                    shot=>(volley=session.PrepareVolley(shot))!=null &&
                        (!raider || !SapientPonies.Is(actor) ||
                            NpcLineOfFire.SafeVolley(session.World.actors,volley,room,session.World.friendlyFire)),mine);
                if(attack!=null)
                {
                    if(NpcNaturalAttack.IsNatural(attack))
                    {
                        if(drone && actor.actorType!=DroneCombat.Boss)actor.creature.drone.retreat=turretRandom.Next(20,40);
                        session.FirePrepared(attack);
                    }
                    else session.FireVolley(volley);
                }
                session.PublishActor(actor);
            }
        }

        void HeldFire(ActorState actor,Content.ActorTypeDefinition type,float dt,ActorFrameIndex index)
        {
            AdvanceWeapon(actor,dt,false);
            var room=geometry.Get(actor.level);
            var id=actor.hold.holder;
            var holder=index!=null?index.Find(id):session.World.Find(id);
            bool stunned=actor.stunRemaining>0;
            if(stunned)actor.stunRemaining=Mathf.Max(0,actor.stunRemaining-dt);
            bool eligible=!stunned && !actor.climbing && actor.health>0 && actor.turretControl!=TurretControl.Offline &&
                NpcAttackRules.ActiveTarget(holder) && holder.level==actor.level && !ActorPresence.Hidden(holder) &&
                (holder.player?!NpcPost.PlayerSide(actor):ZombiePull.Holding(actor) && ZombiePull.Valid(holder,actor));
            bool ready=eligible && !actor.attackBusy && actor.attackCooldown<=0 && !raiders.Striking(actor) &&
                !string.IsNullOrEmpty(actor.weapon) && !Content.WeaponCatalog.IsMelee(actor.weapon);
            bool shoot=raiders.HeldShot(actor,type,room,dt,ready);
            if(actor.attackBusy)
            {
                if(!eligible || actor.attackTarget!=id)
                {
                    NpcAttackRules.Cancel(actor);
                    session.PublishActor(actor);
                }
                else AdvanceAttack(actor,holder,room,dt,true,false);
                return;
            }
            if(!shoot || !NpcAttackRules.SeesTarget(actor,holder,room,WeaponPose.RangedAnchor(actor),.55f))return;
            NpcWeaponAim.Apply(actor,holder.BodyPosition+Vector2.up*.55f,room);
            if(NpcAttackRules.TryBegin(actor,holder,session.Rules.NpcWeaponTiming))session.PublishActor(actor);
        }

        // Publishing a new target on the shared host can synchronously hand the NPC
        // to that player's client. Never begin a second action on the old authority.
        bool PublishAndRetain(ActorState actor)
        {
            var generation=actor.generation;
            session.PublishActor(actor);
            return actor.generation==generation && actor.owner==session.LocalOwner &&
                ReferenceEquals(session.World?.Find(actor.id),actor);
        }

        public void Step(float dt,ActorFrameIndex index=null,ConnectedPlayers framePlayers=null)
        {
            if(session.World==null) return;
            if(framePlayers==null) {connected.Refresh(session.World);framePlayers=connected;}
            var bird=Bird();
            senses.UpdatePlayerReveal(framePlayers.Players);
            var actors=index?.Frame??session.World.actors;
            // Downed sapient NPCs by level, once a frame: the raiders' allies to revive (a short list, not all against all).
            foreach(var list in downed.Values) list.Clear();
            senses.Guards.Clear();
            foreach(var body in actors)
            {
                senses.UpdateBodyHoldReveal(body);
                if(GuardTelekinesis.Guard(body) && !string.IsNullOrEmpty(body.target) && !body.down &&
                    framePlayers.OnLevel(body.level) && NpcActivity.Awake(framePlayers.Players,body) && !session.Pause.IsPaused(body.level))
                    senses.Guards.Report(body,session.World.Find(body.target),geometry.Get(body.level));
                if(body.down && !body.player && !NpcPost.PreplacedBody(body) && framePlayers.OnLevel(body.level) && SapientPonies.Is(body))
                {if(!downed.TryGetValue(body.level,out var list)) downed[body.level]=list=new List<ActorState>();list.Add(body);}
            }
            foreach(var actor in actors)
            {
                if(actor.player || actor.owner!=session.LocalOwner) continue;
                if(actor.down)
                {
                    if(MachineDestruction.Pending(actor) && framePlayers.OnLevel(actor.level) &&
                        !session.Pause.IsPaused(actor.level) && MachineDestruction.Step(actor,dt))
                        session.PublishActor(actor);
                    else if(ZombieRevival.Pending(actor) && framePlayers.OnLevel(actor.level) &&
                        !session.Pause.IsPaused(actor.level) && NpcActivity.Awake(framePlayers.Players,actor) &&
                        ZombieRevival.Step(actor,dt))session.PublishActor(actor);
                    continue;
                }
                // The cheap activity filters first: most NPCs of a factory sleep far from every player.
                if(!framePlayers.OnLevel(actor.level) || !NpcActivity.Awake(framePlayers.Players,actor)) continue;
                var type=Remains.Content.ActorTypes.Get(actor.actorType);
                if(ActorHoldRules.Active(actor) && !NpcCreatureBehaviours.Fixed(type.behavior))
                {
                    BloatCombat.Release(actor);
                    if(type.combatAi && NpcCreatureBehaviours.UsesRaiderBrain(type.behavior) &&
                        !session.Pause.IsPaused(actor.level) && session.LevelTime.HasLocal(actor.level) &&
                        raiders.Speech.Try(actor,NpcSpeechClock.Source(actor.actorType),SpeechCue.Held,session.LevelTime.ReadLocal(actor.level)))
                    {
                        actor.revision++;
                        if(!PublishAndRetain(actor))continue;
                    }
                    if(type.combatAi && type.behavior==NpcCreatureBehaviours.Raider &&
                        type.raider is {heldShotChance:>0,robot:false,zombie:false} &&
                        !session.Pause.IsPaused(actor.level))
                        HeldFire(actor,type,dt,index);
                    continue;
                }
                if(actor.id==CampaignFinal.ShipId)
                {
                    if(session.Pause.IsPaused(actor.level))continue;
                    var flight=(actor.creature??=new NpcCreatureState()).thunder??=new ThunderFlight();
                    flight.battery??=ThunderBattery.Start(turretRandom);
                    var pilotTarget=ThunderBattery.Target(actor,flight.Sky,framePlayers.Players);
                    if(flight.Step(actor,geometry.Get(actor.level),dt,pilotTarget,FireBattery)){actor.revision++;session.PublishActor(actor);}
                    continue;
                }
                if(actor.actorType==Transmitter.Standing)
                {
                    if(!session.Pause.IsPaused(actor.level) && TransmitterFall.Step(actor,geometry.Get(actor.level),movementSettings,dt))
                    {
                        actor.revision++;
                        session.PublishActor(actor);
                    }
                    continue;
                }
                if(!type.combatAi || actor.turretControl==TurretControl.Offline) continue;
                bool natural=type.naturalAttack!=null;
                if(session.Pause.IsPaused(actor.level)) continue;
                if(AlarmArrival.Step(actor,dt,out bool publishArrival))
                {
                    if(publishArrival){actor.revision++;session.PublishActor(actor);}
                    continue;
                }
                if(actor.actorType==ScytheFlight.Type)
                {
                    StepScythe(actor,dt);
                    continue;
                }
                if(actor.actorType==DroneCombat.Escort && DroneCombat.RestoreEscort(actor))
                {
                    actor.revision++;
                    if(!PublishAndRetain(actor))continue;
                }
                var key=(actor.level,actor.actorType);
                if(!movement.TryGetValue(key,out var controller))
                    movement[key]=controller=new MovementController(geometry.Get(actor.level),Movement(movementSettings,type)) {Quakes=Quakes};
                if(actor.level=="surf" && actor.id.StartsWith("surf:12,0:",System.StringComparison.Ordinal) &&
                    session.World.campaign?.conversations.Contains("dialCalam1")==false)continue;
                if(CampaignEnclave.Waiting(session.World.campaign,actor.id))continue;
                if(actor.level=="mbase" && actor.id.StartsWith("mbase:0,0:",System.StringComparison.Ordinal) &&
                    session.World.campaign?.conversations.Contains("dialRanger2")==false)continue;
                if(!NecromancerCombat.Active(session.World.campaign,actor))continue;
                if(NecromancerCombat.Recovering(actor))
                {
                    actor.vx=0;
                    controller.Step(actor,Vector2.zero,false,dt);
                    if(actor.creature.necromancer.AdvanceRevival(dt)){actor.revision++;session.PublishActor(actor);}
                    continue;
                }
                if(type.behavior==NpcCreatureBehaviours.Alicorn &&
                    !CampaignProgress.AlicornActive(session.World.campaign,actor,controller.Room))continue;
                if(actor.creature?.alicorn is {arrival:>0} arriving && arriving.Arriving(dt))
                {
                    if(arriving.arrival<=0){actor.revision++;session.PublishActor(actor);}
                    continue;
                }
                if(ConcealedSlime.Stationary(actor))
                {
                    actor.stunRemaining=Mathf.Max(0,actor.stunRemaining-dt);
                    if(combat==null)throw new InvalidOperationException($"Нет обработчика контакта слизи {actor.id}.");
                    if(ConcealedSlime.TryActivate(actor,controller.Room,framePlayers.Players,dt,session.FirePrepared))
                    {
                        if(combat.SelfDestruct(actor,ConcealedSlime.DetonationId(actor)))session.PublishActor(actor);
                    }
                    else if(ConcealedSlime.Step(actor,controller.Room,framePlayers.Players,dt))session.PublishActor(actor);
                    continue;
                }
                if(ZombieBrain.ScriptedBurial(session.World,controller.Room,actor,out bool emerging))
                {
                    if(emerging)session.PublishActor(actor);
                    continue;
                }
                if(type.behavior==NpcCreatureBehaviours.Turret)NpcTurret.Prepare(actor,type.turret,controller.Room);
                if(actor.level=="surf" && SurfaceIntroduction.Wait(session.World.campaign,actor))continue;
                if(actor.level==CampaignCaptives.Level && FallsSprings.Wait(session.World.campaign,actor))continue;
                bool absoluteSight=NpcCreatureBehaviours.AbsoluteSight(actor);
                if(!absoluteSight && senses.Step(actor,dt,framePlayers.Players,index,bird))
                {
                    actor.revision++;
                    if(!PublishAndRetain(actor))continue;
                }
                if(RaiderAlarm.HoldColdSight(session.World.campaign,actor))continue;
                if(actor.level==CampaignCaptives.Level && FallsSprings.Wait(session.World.campaign,actor))continue;
                if(actor.level=="surf" && SurfaceIntroduction.Wait(session.World.campaign,actor))continue;
                bool aimingAtMine=NpcAttackRules.AimingAtMine(actor);
                string targetId=actor.attackBusy?actor.attackTarget:actor.target;
                var target=aimingAtMine?null:bird!=null && targetId==bird.id?bird:index!=null?index.Find(targetId):session.World.Find(targetId);
                bool wing=type.behavior==NpcCreatureBehaviours.Enclave;
                bool ultra=type.behavior==NpcCreatureBehaviours.Ultra;
                if(!actor.attackBusy && ultra)
                    target=UltraCombat.SelectTarget(actor,target,controller.Room,framePlayers.Players,session.Rules.ProximityOwnership,dt);
                else if(!actor.attackBusy && (absoluteSight || wing || actor.actorType is DroneCombat.Boss or DroneCombat.Escort))
                    target=DroneCombat.Closest(actor,controller.Room,framePlayers.Players);
                if(NpcPost.PlayerSide(actor) && target!=null &&
                    (!NpcPost.HostileNpc(target) || target.down || target.health<=0 || ActorPresence.Hidden(target))) target=null;
                bool visible=target!=null && target.level==actor.level && NpcAttackRules.SeesTarget(actor,target,geometry.Get(actor.level),
                    natural?NpcNaturalAttack.Origin(actor):WeaponPose.RangedAnchor(actor),PhoenixTarget.AimHeight(target,natural?type.perception.targetHeight:.55f));
                if(GutsyAttack.AdvanceReload(actor,dt) && !PublishAndRetain(actor))continue;
                AdvanceWeapon(actor,dt,natural);
                bool family=NpcCreatureBehaviours.IsFamily(type.behavior);
                bool raider=NpcCreatureBehaviours.UsesRaiderBrain(type.behavior);
                // A raider moves with a controller of its own (RaiderBrain); the others share their type's.
                if(raider)
                {
                    controller=raiders.Movement(actor,type,controller.Room);
                    controller.Quakes=Quakes;
                }
                if(BloatCombat.Weapon(actor.actorType) is {} spit)
                {
                    var mind=(actor.creature??=new NpcCreatureState()).bloat??=new BloatCombat();
                    if(mind.Step(actor,dt,visible && target.connected && !target.down,turretRandom) &&
                        CreatureSpells.Shot(actor,target,spit,controller.Room) is {} shot)session.Fire(shot);
                }
                if(actor.stunRemaining>0f)
                {
                    if(wing && actor.creature?.wing is {} pilot)pilot.delay=3;
                    actor.stunRemaining=Mathf.Max(0f,actor.stunRemaining-dt);
                    if(family && NpcCreatureBehaviours.Flies(type.behavior)) creatures.Coast(actor,type,controller.Room,dt);
                    else if(!NpcCreatureBehaviours.Immobile(type.behavior)) controller.Step(actor,Vector2.zero,false,dt);
                    continue;
                }
                if(actor.actorType=="bossnecr" && !actor.attackBusy)
                {
                    var mind=(actor.creature??=new NpcCreatureState()).necromancer??=new NecromancerCombat();
                    var enemy=visible && target.connected && !target.down?target:null;
                    var previous=mind.ward;
                    bool wasCasting=mind.phase==NecromancerCombat.Phase.Burst;
                    int attacks=mind.attacks,invocation=mind.invocation,curse=mind.curseCount;
                    bool fire=mind.Step(actor,enemy,dt,turretRandom,out bool jump,out bool drop);
                    bool run=mind.phase==NecromancerCombat.Phase.Running;
                    controller.Step(actor,run?Vector2.right*mind.direction:Vector2.zero,jump,dt,sprint:run,
                        lookAtX:mind.phase==NecromancerCombat.Phase.Burst?enemy?.x:null,dropThrough:drop);
                    mind.TurnFromWall(actor,controller.ImpactVelocity.x);
                    if(previous!=mind.ward || attacks!=mind.attacks || invocation!=mind.invocation || curse!=mind.curseCount ||
                        wasCasting && mind.phase!=NecromancerCombat.Phase.Burst)
                    {actor.revision++;if(!PublishAndRetain(actor))continue;}
                    if(fire && CreatureSpells.Shot(actor,enemy,NecromancerCombat.Bolt,controller.Room) is {} bolt)session.Fire(bolt);
                    continue;
                }
                bool drone=type.behavior==NpcCreatureBehaviours.Drone;
                if(drone)
                {
                    var pilot=(actor.creature??=new NpcCreatureState()).drone??=new DroneCombat();
                    bool shoot=pilot.Step(actor,type.motion,controller.Room,target,dt);
                    // A world tick or handoff can fall between simulation and the next pose publication.
                    if(session.SharedHostWorld)WorldChanges.MarkMotion(session.ServerWorld,actor);
                    if(shoot && visible &&
                        CreatureSpells.Shot(actor,target,DroneCombat.Gun(actor),controller.Room) is {} missile)
                    {
                        if(actor.actorType==DroneCombat.Escort)
                        {
                            var salvo=session.PrepareVolley(missile);
                            if(salvo!=null)session.FireVolley(salvo);
                        }
                        else session.Fire(missile);
                    }
                }
                bool wingFire=false;
                if(wing)
                {
                    var pilot=(actor.creature??=new NpcCreatureState()).wing??=new EnclaveFlight();
                    wingFire=pilot.Step(actor,type.motion,controller.Room,target,EnclaveBattle.State(session.World,actor.level),dt,turretRandom);
                    if(actor.attackBusy && !wingFire && actor.npcWeaponAction?.kind==NpcWeaponActions.Shot)
                    {
                        NpcAttackRules.Cancel(actor);
                        if(!PublishAndRetain(actor))continue;
                    }
                }
                if(ultra)
                {
                    var mind=(actor.creature??=new NpcCreatureState()).ultra??=new UltraCombat();
                    var previousPhase=mind.phase;
                    if(mind.Track(actor,type.motion,controller.Room,visible?target:null,dt,turretRandom))
                    {
                        if(previousPhase!=mind.phase && mind.phase==UltraCombat.Phase.Burst && session.LevelTime.HasLocal(actor.level))
                            raiders.Speech.Try(actor,"bossultra",SpeechCue.Attack,session.LevelTime.ReadLocal(actor.level));
                        actor.revision++;
                        if(!PublishAndRetain(actor))continue;
                    }
                }
                // The independent launcher and contact attack also work during a main gun burst.
                if(visible && SentinelAttack.Model(actor.actorType) && !StepSentinel(actor,target,controller.Room))continue;
                if((wing || ultra) && FlyingRam.Step(actor,visible?target:null,dt,turretRandom) is {} ram)
                {
                    session.FirePrepared(ram);
                    actor.revision++;
                    if(!PublishAndRetain(actor))continue;
                }
                // Contact recovery must neither pull a hanging slime down nor pause its independent drip.
                bool ceilingStep=type.behavior==NpcCreatureBehaviours.Slime && (actor.creature==null || actor.creature.inverted);
                if(ceilingStep)
                {
                    creatures.Step(actor,type,target,null,controller.Room,controller,dt);
                    if(CreatureSpells.Drip(actor,turretRandom) is {} drop)
                    {
                        actor.revision++;
                        if(!PublishAndRetain(actor))continue;
                        session.Fire(drop);
                    }
                }
                if(actor.attackBusy)
                {
                    Vector2 minePoint=default;
                    var mine=aimingAtMine && session.LevelTime.HasLocal(actor.level)?
                        senses.Levitated.VisibleMine(actor,session.LevelTime.ReadLocal(actor.level),controller.Room,out minePoint):null;
                    if(aimingAtMine && mine==null)actor.perception.levitation=default;
                    if(!wing && !drone && !ultra && family && NpcCreatureBehaviours.Flies(type.behavior)) creatures.Coast(actor,type,controller.Room,dt);
                    else if(!ceilingStep && !wing && !drone && !ultra && !NpcCreatureBehaviours.Immobile(type.behavior) &&
                        !(raider && GriffonFlight.Move(actor,type.raider,controller.Room,
                            visible?target.Position+Vector2.up*type.perception.targetHeight:null,dt)) &&
                        !(raider && actor.perception.escape.direction!=0 && session.LevelTime.HasLocal(actor.level) &&
                            raiders.RunDuringAttack(actor,type,controller.Room,dt,session.LevelTime.ReadLocal(actor.level))))
                        controller.Step(actor,Vector2.zero,false,dt,lookAtX:!natural && visible?target.x:(float?)null);
                    if(NpcCreatureBehaviours.Fixed(type.behavior)) NpcTurret.Follow(actor,type,target,visible,controller.Room,dt);
                    // A raider's swing is swept by its owner over the action; the weapon is not re-aimed meanwhile.
                    else if(raider && actor.npcWeaponAction?.kind==NpcWeaponActions.Swing) raiders.Swing(actor,type,controller.Room,dt,session.Fire);
                    else if(!natural) NpcWeaponAim.Apply(actor,mine!=null?minePoint:
                        visible?target.BodyPosition+Vector2.up*PhoenixTarget.AimHeight(target,.55f):null,controller.Room);
                    AdvanceAttack(actor,target,controller.Room,dt,raider,drone,mine);
                    continue;
                }
                Vector2? destination=visible?target.Position:
                    actor.perception.hasKnownPosition?actor.perception.KnownPosition:null;
                if(NpcCreatureBehaviours.Fixed(type.behavior))
                {
                    // A turret neither walks nor falls: it watches, notices, attacks and searches (NpcTurret).
                    bool fire=NpcTurret.Step(actor,type,target,visible,actor.perception.hasKnownPosition?actor.perception.KnownPosition:(Vector2?)null,controller.Room,dt,turretRandom);
                    if(fire && NpcAttackRules.ActiveTarget(target) && NpcAttackRules.TryBegin(actor,target,session.Rules.NpcWeaponTiming))
                        session.PublishActor(actor);
                    continue;
                }
                if(family)
                {
                    bool alicorn=type.behavior==NpcCreatureBehaviours.Alicorn;
                    bool crossing=alicorn && actor.creature?.alicorn?.passage?.crossing==true;
                    bool cloaked=alicorn && actor.creature?.alicorn?.cloak>0;
                    bool boss=alicorn && actor.actorType=="bossalicorn";
                    bool wants=wing?wingFire:ultra?actor.creature.ultra.GunActive:
                        boss || drone || ceilingStep || creatures.Step(actor,type,target,destination,controller.Room,controller,dt);
                    if(alicorn)
                    {
                        var magic=(actor.creature??=new NpcCreatureState()).alicorn??=new AlicornCombat();
                        int previous=magic.emitted,alertBefore=magic.alertTicks;
                        bool pulling=magic.Grabbing,protectedBefore=magic.shield>0;
                        if(pulling && boss && AlicornFight.At(actor.level)?.CurrentGrip(session.World) is {miss:true} grip && grip.serial==magic.grabs)
                            magic.ticks=Mathf.Min(magic.ticks,15);
                        if(magic.passage?.crossing==true)visible=false;
                        var next=magic.Step(actor,controller.Room,pulling || visible && target.connected && !target.down,dt,turretRandom,out var moved,target);
                        if(boss)
                        {
                            ActorPose.Select(actor,"jump");
                            if(destination.HasValue)actor.facing=destination.Value.x<actor.x?-1:1;
                            if(!moved && visible)magic.Hover(actor,controller.Room,dt,true);
                            wants=magic.phase==3 && !magic.Vanished;
                        }
                        var cast=next==null?null:CreatureSpells.Shot(actor,target,next,controller.Room);
                        bool flash=cast!=null && magic.cloak>0;
                        if(flash)magic.flashes++;
                        if((alertBefore>=0 && magic.alertTicks<0) || crossing!=(magic.passage?.crossing==true) || moved || magic.emitted!=previous || pulling!=magic.Grabbing || cloaked!=(magic.cloak>0) ||
                            protectedBefore!=(magic.shield>0) || flash){actor.revision++;if(!PublishAndRetain(actor))continue;}
                        if(cast!=null)session.Fire(cast);
                    }
                    if(type.behavior==NpcCreatureBehaviours.SpiderMine)
                    {
                        if(NpcCreatureController.Detonates(actor,target))
                        {
                            if(combat==null) throw new InvalidOperationException($"Самоподрыв мины-паука без получателя урона: actor={actor.id}.");
                            if(combat.SelfDestruct(actor,"self-destruct:"+actor.id+":"+actor.lifecycleSequence)) session.PublishActor(actor);
                        }
                        continue;
                    }
                    // A flying gun (spritebot) turns its gun to the target it sees, else holds it ahead.
                    if(type.hasWeapon) NpcWeaponAim.Apply(actor,visible?target.BodyPosition+Vector2.up*.55f:(Vector2?)null,controller.Room);
                    if(wants && visible && target.connected && !target.down && NpcAttackRules.TryBegin(actor,target,session.Rules.NpcWeaponTiming))
                        session.PublishActor(actor);
                    continue;
                }
                if(natural)
                {
                    if(actor.actorType==FireAnt.Type && FireAnt.Breathing(actor,target,visible,
                        controller.Room.WaterAt(actor.Position,Anatomy.Movement(actor).height)==WaterDepth.Swimming,dt,turretRandom))
                    {
                        controller.Step(actor,Vector2.zero,false,dt,lookAtX:target.x);
                        if(RoomVisibility.Clear(controller.Room,NpcNaturalAttack.Origin(actor),
                            target.BodyPosition+Vector2.up*PhoenixTarget.AimHeight(target,type.perception.targetHeight)))
                        {
                            var shot=FireAnt.Shot(actor,target);
                            if(shot!=null)session.Fire(shot);
                        }
                        continue;
                    }
                    if(type.behavior!=NpcCreatureBehaviours.Nest) controller.Step(actor,new Vector2(NpcNaturalAttack.Approach(actor,destination,type.naturalAttack.approachSpeed),0),false,dt,
                        lookAtX:destination.HasValue && Mathf.Abs(destination.Value.x-actor.x)>.01f?destination.Value.x:(float?)null);
                    if(visible && target.connected && !target.down && NpcAttackRules.TryBegin(actor,target,session.Rules.NpcWeaponTiming))
                        session.PublishActor(actor);
                    continue;
                }
                if(destination.HasValue)
                {
                    var door=NpcDoorIntent.Select(actor,destination.Value,session.World.doors,geometry.Get(actor.level));
                    if(door!=null) session.Doors.RequestNpcOpen(actor,door.id);
                }
                if(raider)
                {
                    var wants=raiders.Step(actor,type,target,visible && target.level==actor.level,controller.Room,dt,NearestDowned(actor),session.World.actors,
                        session.LevelTime.HasLocal(actor.level)?session.LevelTime.ReadLocal(actor.level):double.NaN);
                    if(wants.changed && !PublishAndRetain(actor))continue;
                    if(wants.mine!=null)
                    {
                        if(wants.weapon && !raiders.Striking(actor) && NpcAttackRules.TryBeginMine(actor,wants.mine,session.Rules.NpcWeaponTiming))
                            session.PublishActor(actor);
                        continue;
                    }
                    if(actor.actorType=="zombie5" && ZombieQuake.Force(actor,controller.ImpactVelocity.y)>0)
                        NpcTerrainImpact.Report(actor,controller.ImpactCorner,controller.ImpactVelocity,terrainContact);
                    if(wants.revive!=null) session.RequestNpcRevive(actor,wants.revive);
                    if(wants.heal) session.RequestNpcSelfHeal(actor);
                    if(wants.grenade.valid) session.RequestNpcThrow(actor,wants.grenade);
                    bool ready=visible && target.level==actor.level && NpcAttackRules.ActiveTarget(target);
                    if(raiders.Striking(actor)) continue;
                    bool contact=wants.bodyHit>0 && ready;
                    if(contact && GutsyAttack.Armed(actor))
                    {
                        if(raiders.Touch(actor,type,target,controller.Room,wants.bodyHit) is {} robotHit)session.FirePrepared(robotHit);
                        contact=false;
                    }
                    if(wants.spit!=null && ready && CreatureSpells.Shot(actor,target,wants.spit,controller.Room) is {} glob)
                    {
                        if(session.PrepareVolley(glob) is {} volley)
                        {
                            if(glob.weapon==GutsyAttack.Flame)
                            {
                                var burner=Content.WeaponCatalog.Get(glob.weapon);
                                GutsyAttack.Consume(actor,burner.magazineSize,burner.reloadSeconds);
                                session.PublishActor(actor);
                            }
                            if(glob.weapon==ZombieBrain.Necro)
                            {
                                actor.attackCooldown=Content.WeaponCatalog.Get(glob.weapon).cooldown;
                                session.PublishActor(actor);
                            }
                            session.FireVolley(volley);
                        }
                    }
                    else if(wants.weapon && ready && actor.attackCooldown<=0 && NpcAttackRules.TryBegin(actor,target,session.Rules.NpcWeaponTiming))
                        session.PublishActor(actor);
                    else if(contact && type.raider.hoverDistance<=0 && !ChiefCombat.IsChief(actor.actorType) && PonyStrikeRules.Allowed(actor)) raiders.Strike(actor,type,target,controller.Room);
                    else if(contact && raiders.Touch(actor,type,target,controller.Room,wants.bodyHit) is {} touch)
                        session.FirePrepared(touch);
                    continue;
                }
                if(!visible || target.level!=actor.level || target.down || !target.connected)
                {
                    var memory=actor.perception;
                    float search=memory.hasKnownPosition?memory.knownX-actor.x:0;
                    controller.Step(actor,new Vector2(Mathf.Abs(search)>.25f?Mathf.Sign(search)*.5f:0,0),false,dt,
                        lookAtX:memory.hasKnownPosition && Mathf.Abs(search)>.01f?memory.knownX:(float?)null);
                    NpcWeaponAim.Apply(actor,memory.hasKnownPosition?memory.KnownPosition+Vector2.up*.55f:null,controller.Room);
                    continue;
                }
                float distance=target.x-actor.x;
                controller.Step(actor,new Vector2(Mathf.Abs(distance)>5?Mathf.Sign(distance)*0.5f:0,0),false,dt,lookAtX:target.x);
                NpcWeaponAim.Apply(actor,target.BodyPosition+Vector2.up*.55f,controller.Room);
                if(visible && Mathf.Abs(distance)<7 && actor.attackCooldown<=0)
                {
                    if(NpcAttackRules.TryBegin(actor,target,session.Rules.NpcWeaponTiming)) session.PublishActor(actor);
                }
            }
            raiders.StepStrikes(session.World,session.LocalOwner,dt,session.Pause.IsPaused,session.Fire);
            raiders.EndFrame(dt);
        }

        private ActorState NearestDowned(ActorState actor)
        {
            if(!downed.TryGetValue(actor.level,out var list)) return null;
            ActorState best=null;float nearest=ReviveSearch*ReviveSearch;
            foreach(var body in list)
            {
                float d=(body.Position-actor.Position).sqrMagnitude;
                if(body.id!=actor.id && NpcPost.PlayerSide(body)==NpcPost.PlayerSide(actor) && d<nearest) {nearest=d;best=body;}
            }
            return best;
        }
    }
}
