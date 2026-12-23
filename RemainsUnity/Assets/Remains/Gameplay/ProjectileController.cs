using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class ProjectileFlight
    {
        public ProjectileState state;
        public LinearProjectilePath path;
        public AttackEvent segment;
        public bool contact,cancelled,awaitingConfirmation;
        public float finishedAge;
        internal uint phoenixSample;
        internal float phoenixAt;
        public readonly ReplicationCadence progressCadence=new(.05);
        public readonly HashSet<string> hit=new();
        internal readonly HashSet<string> missed=new();
        internal readonly HashSet<string> observedContacts=new();
        internal readonly List<(AttackEvent attack,AttackTargetSnapshot target)> pendingContacts=new();
    }
    public sealed class ProjectileController
    {
        private readonly CoopSession session;
        private readonly SimulationGeometry geometry;
        private readonly Action<AttackEvent,AttackTargetSnapshot,string> apply;
        private readonly Dictionary<string,ProjectileFlight> flights=new();
        private readonly List<string> expired=new();
        private readonly ThunderHullTrace hullTrace=new();
        public IEnumerable<ProjectileFlight> Flights=>flights.Values;
        public event Action<ProjectileFlight> Created;
        public event Action<ProjectileContact> ContactObserved;
        public int Contacts {get;private set;}
        public ProjectileController(CoopSession session,SimulationGeometry geometry,Action<AttackEvent,AttackTargetSnapshot,string> apply)
        {
            this.session=session;this.geometry=geometry;this.apply=apply;
            session.Changed+=Reconcile;session.Projectiles.Launched+=Reconcile;
            session.Projectiles.Rejected+=id=>
            {if(flights.Remove(id,out var flight)) {flight.cancelled=true;flight.pendingContacts.Clear();}};
        }
        private void Reconcile()
        {
            if(session.World==null) {flights.Clear();hullTrace.Reset();return;}
            foreach(var state in session.World.projectiles)
            {
                if(NpcNaturalAttack.IsNatural(state.launch)) throw new InvalidOperationException("Естественная атака не может быть снарядом: "+state.launch.id);
                if(flights.TryGetValue(state.launch.id,out var existing))
                {
                    if(state.generation>existing.state.generation)
                    {
                        existing.state=state.Copy();existing.path=state.Path();existing.contact=false;existing.finishedAge=0;
                        // A previous observer may already have predicted this contact without
                        // owning its decision. Re-evaluate from canonical progress; the target's
                        // durable attack receipts, not this visual cache, prevent double damage.
                        existing.hit.Clear();
                        existing.phoenixSample=0;
                        existing.missed.Clear();
                        existing.pendingContacts.Clear();existing.awaitingConfirmation=false;
                    }
                    else if(existing.awaitingConfirmation && !session.Projectiles.IsPending(state.launch.id))
                    {
                        // Confirm the same flight without resetting path, contacts, age or sequence.
                        existing.awaitingConfirmation=false;
                        existing.state.launch.friendlyFireDecision=state.launch.friendlyFireDecision;
                        existing.segment.friendlyFireDecision=state.launch.friendlyFireDecision;
                        existing.state.launch.progressionDamageMultiplier=state.launch.progressionDamageMultiplier;
                        existing.segment.progressionDamageMultiplier=state.launch.progressionDamageMultiplier;
                        existing.state.launch.progressionFlatDamage=state.launch.progressionFlatDamage;
                        existing.segment.progressionFlatDamage=state.launch.progressionFlatDamage;
                        existing.state.launch.ammoVariant=state.launch.ammoVariant;
                        existing.state.launch.progressionArmorPiercing=state.launch.progressionArmorPiercing;
                        existing.segment.ammoVariant=state.launch.ammoVariant;
                        existing.segment.progressionArmorPiercing=state.launch.progressionArmorPiercing;
                        existing.state.launch.disintegrationChance=state.launch.disintegrationChance;
                        existing.segment.disintegrationChance=state.launch.disintegrationChance;
                        existing.state.launch.projectileAccuracy=state.launch.projectileAccuracy;
                        existing.segment.projectileAccuracy=state.launch.projectileAccuracy;
                        existing.state.launch.weaponImpact=state.launch.weaponImpact;
                        existing.segment.weaponImpact=state.launch.weaponImpact;
                        existing.state.launch.criticalHit=state.launch.criticalHit;
                        existing.segment.criticalHit=state.launch.criticalHit;
                    }
                    continue;
                }
                if(state.finished) continue;
                var flight=new ProjectileFlight {state=state.Copy(),path=state.Path(),segment=Remains.Serialization.StateJson.Copy(state.launch),
                    awaitingConfirmation=session.Projectiles.IsPending(state.launch.id)};
                flights.Add(state.launch.id,flight);Created?.Invoke(flight);
            }
        }
        private readonly ConnectedPlayers connected=new();
        public void Step(float dt)
        {
            if(session.World==null) return;
            expired.Clear();connected.Refresh(session.World);
            foreach(var pair in flights)
            {
                var flight=pair.Value;var state=flight.state;
                if(state.owner==null || !connected.OnLevel(state.launch.level) || session.Pause.IsPaused(state.launch.level)) continue;
                if(!flight.awaitingConfirmation && flight.pendingContacts.Count>0)
                {
                    foreach(var pending in flight.pendingContacts)
                    {
                        pending.attack.friendlyFireDecision=state.launch.friendlyFireDecision;
                        pending.attack.progressionDamageMultiplier=state.launch.progressionDamageMultiplier;
                        pending.attack.progressionFlatDamage=state.launch.progressionFlatDamage;
                        pending.attack.ammoVariant=state.launch.ammoVariant;
                        pending.attack.progressionArmorPiercing=state.launch.progressionArmorPiercing;
                        pending.attack.disintegrationChance=state.launch.disintegrationChance;
                        pending.attack.projectileAccuracy=state.launch.projectileAccuracy;
                        pending.attack.weaponImpact=state.launch.weaponImpact;
                        pending.attack.criticalHit=state.launch.criticalHit;
                        apply(pending.attack,pending.target,state.owner);Contacts++;
                    }
                    flight.pendingContacts.Clear();
                }
                if(flight.path.Finished)
                {
                    flight.finishedAge+=dt;
                    // Retain local receipt until the canonical state has also finished.
                    if(flight.finishedAge>1 && session.World.projectiles.Find(p=>p.launch.id==pair.Key)?.finished!=false) expired.Add(pair.Key);
                    continue;
                }
                Vector2? target=null;
                if(flight.path.Course!=null && session.World.Find(state.launch.guidedTarget) is {player:true} pilot &&
                    pilot.level==state.launch.level)
                    target=pilot.Position+Vector2.up*(Anatomy.Movement(pilot).height*.5f);
                var result=flight.path.Advance(dt,(start,end)=>Resolve(flight,start,end),target);
                flight.contact|=result.contact;
                if(state.owner==session.LocalOwner && (flight.phoenixSample!=0 || flight.path.Finished || flight.progressCadence.TryAdvance(Time.unscaledTimeAsDouble)))
                {
                    session.Projectiles.Publish(state,flight.path.Traveled,flight.path.Finished,flight.path.Course?.Capture(),
                        flight.phoenixSample,flight.phoenixAt);
                    flight.phoenixSample=0;
                }
            }
            foreach(string id in expired) flights.Remove(id);
        }
        private float? Resolve(ProjectileFlight flight,Vector2 start,Vector2 end)
        {
            // This per-flight scratch segment is consumed synchronously; launch stays immutable.
            var attack=flight.segment;
            // Saved launch.speed in older worlds was a hitscan estimate. The actual
            // restored trajectory is the source of contact speed for damage rules.
            attack.speed=flight.path.Course?.Speed??flight.path.Speed;
            attack.originX=start.x;attack.originY=start.y;attack.endX=end.x;attack.endY=end.y;
            var definition=WeaponCatalog.Get(attack.weapon);
            if(definition.flightGravity>0 || flight.path.Flame.HasValue)
            {attack.curveFrom=flight.path.Traveled;attack.curveTo=flight.path.StepEnd;}
            RoomSurface surface=null;
            float? terrain=definition.stopAtTerrain?ShotObstacles.FirstContact(geometry.Get(attack.level),start,end,out surface):null;
            float? mineStop=definition.stopAtFirstActor?
                MineRules.FirstProjectileContact(session.World.mines,attack,terrain??float.PositiveInfinity,out _,AcceptMineContact):null;
            float? stop=mineStop??terrain;
            bool through=AmmoVariants.Find(attack.ammoVariant)?.retained>0;
            var pose=session.PhoenixSample;
            float? bird=null;
            if(!attack.sourcePlayer && !flight.state.phoenixHit && pose.Matches(session.World,attack.level) &&
                PhoenixHealth.Hostile(session.World,attack) && session.World.Find(pose.friend) is {connected:true,down:false} owner &&
                PhoenixCompanion.CanFollow(owner,geometry.Get(attack.level)))
            {
                bird=SurfaceContact.Entry(PhoenixHealth.Bounds(pose.position),start,end);
                if(bird>=(stop??float.PositiveInfinity))bird=null;
                if(bird.HasValue && definition.stopAtFirstActor && !through)stop=bird;
            }
            bool skyShot=attack.sourcePlayer && attack.level=="thunder" && !definition.explosive;
            if(skyShot)hullTrace.Prepare(session.World.Find(CampaignFinal.ShipId),attack,flight.path);
            var contacts=AttackContacts.Capture(session.World.actors,attack,session.World.friendlyFire,definition.stopAtFirstActor && !through,
                stop??float.PositiveInfinity,AcceptContact);
            if(through && contacts.Count>1)
            {
                contacts.Sort((left,right)=>
                {
                    Anatomy.Contact(session.World.Find(left.id),attack,out float a);
                    Anatomy.Contact(session.World.Find(right.id),attack,out float b);
                    return a!=b?a.CompareTo(b):string.CompareOrdinal(left.id,right.id);
                });
            }
            bool stoppedAtActor=false;
            foreach(var target in contacts)
            {
                var actor=session.World.Find(target.id);
                Anatomy.Contact(actor,attack,out float entry);
                if(definition.stopAtFirstActor && !through) {stop=entry;stoppedAtActor=true;}
                if(flight.hit.Add(target.id))
                {
                    if(through)attack.precedingContacts=flight.hit.Count-1;
                    // NPC contact is a report, not a local health change. The reliable
                    // launch precedes this report on the same connection, so the host can
                    // validate it and route it to the NPC owner without a return trip first.
                    // Player contacts still wait for the confirmed friendly-fire policy.
                    if(flight.awaitingConfirmation && target.player) flight.pendingContacts.Add((Remains.Serialization.StateJson.Copy(attack),target));
                    else {apply(attack,target,flight.state.owner);Contacts++;}
                }
                Observe(flight,"actor:"+target.id,Vector2.Lerp(start,end,entry),target.id,actor.actorType,null);
            }
            if(bird.HasValue && !stoppedAtActor)
            {
                flight.state.phoenixHit=true;
                if(flight.state.owner==session.LocalOwner)
                {
                    flight.phoenixSample=pose.sequence;
                    flight.phoenixAt=Mathf.Lerp(flight.path.Traveled,flight.path.StepEnd,bird.Value);
                }
                stoppedAtActor=definition.stopAtFirstActor && !through;
            }
            if(terrain.HasValue && !stoppedAtActor && !mineStop.HasValue)
            {
                var point=Vector2.Lerp(start,end,terrain.Value);
                Observe(flight,"terrain",point,null,null,surface.texture,surface.sourceDoorId);
                if(flight.state.owner==session.LocalOwner && !string.IsNullOrEmpty(surface.sourceDoorId))
                    session.DoorDamage.Report(attack,surface.sourceDoorId,point,flight.state.generation);
                if(flight.state.owner==session.LocalOwner && definition.wallBlockDamage>0 &&
                    TerrainDurability.Target(geometry.Get(attack.level),surface,point) is {} blockId)
                    session.SendToServer(new WallBlockHitMessage
                    {
                        world=session.World.worldId, attack=attack.id, block=blockId,
                        generation=flight.state.generation,
                        segmentStart=flight.path.Traveled,
                        segmentEnd=flight.path.StepEnd
                    });
            }
            if(flight.state.owner==session.LocalOwner) session.Lamps.ReportContacts(attack,stop??1,flight.state.generation);
            if(flight.state.owner==session.LocalOwner)
                session.Hazards.ReportContacts(attack,stop??1,flight.state.generation,acceptMine:AcceptMineContact);
            if(skyShot)hullTrace.Finish(attack,stop??1);
            return stop;

            bool AcceptContact(ActorState actor,float entry)
            {
                if(flight.awaitingConfirmation || !attack.projectileAccuracy.HasValue) return true;
                if(flight.missed.Contains(actor.id)) return false;
                if(ProjectileAccuracy.AllowsContact(attack,actor,entry)) return true;
                flight.missed.Add(actor.id);
                return false;
            }

            bool AcceptMineContact(MineState mine,float entry)
            {
                if(flight.awaitingConfirmation || !attack.projectileAccuracy.HasValue) return true;
                string key="mine:"+mine.id;
                if(flight.missed.Contains(key)) return false;
                if(MineRules.AllowsProjectileContact(mine,attack,entry)) return true;
                flight.missed.Add(key);
                return false;
            }
        }
        private void Observe(ProjectileFlight flight,string key,Vector2 position,string target,string targetType,string texture,string sourceDoorId=null)
        {
            // Keep observation receipts across ownership recovery; damage receipts remain separate.
            if(!flight.observedContacts.Add(key)) return;
            var launch=flight.state.launch;
            ContactObserved?.Invoke(new ProjectileContact(launch.id,launch.weapon,launch.level,position,target,targetType,texture,sourceDoorId,
                flight.segment.End-flight.segment.Origin));
        }
    }
}
