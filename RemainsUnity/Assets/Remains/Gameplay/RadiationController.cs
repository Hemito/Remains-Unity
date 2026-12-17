using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    // The owner's side of PlayerRadiation for the player this peer controls: ten times a second it sums the doses of the
    // radioactive objects of the player's level around it (their list refreshed twice a second — the work is the active
    // level's few sources, not the world), accumulates them, lowers the health to its limit (knocking down at 0) and cuts
    // the radiation after a revival. The player is published when its whole radiation or its health changed.
    // Radioactive creatures (ActorTypeDefinition.radiationAura: the glowing ghoul) are sources as objects are; a touch of
    // a creature with radiationHit leaves the player its fading dose (UnitPlayer.drad2: −0.1 a frame).
    // The local room provides its background and water dose. Breathing uses the same active-time clock.
    public sealed class RadiationController
    {
        private const float Period=.1f,ListPeriod=.5f;
        private readonly CoopSession session;
        private readonly CombatController combat;
        private readonly SimulationGeometry geometry;
        private readonly List<PropState> sources=new();
        private readonly List<ActorState> creatures=new();
        private readonly RadioactiveTouches touches=new();
        private float lingering;
        private string sourcesWorld,sourcesLevel;
        private float clock,listAge=ListPeriod;
        private bool wasDown;
        // The local player's dose per frame (drad) — the Geiger counter's input.
        public float LocalDose {get;private set;}
        public RadiationController(CoopSession session,CombatController combat,SimulationGeometry geometry)
        {
            this.session=session;this.combat=combat;this.geometry=geometry;
            // A radioactive touch at the local player counts once its damage is applied here. The combat controller
            // applies it from the same AttackReceived, before or after this one hears it (subscription order).
            session.AttackReceived+=attack=>
            {
                if(attack?.naturalAttackType==null || attack.naturalAttackTarget!=session.LocalActor?.id) return;
                float hit=ActorTypes.Get(attack.naturalAttackType).radiationHit;
                if(hit>0) Linger(touches.Touched(attack.id,hit));
            };
            combat.DamageApplied+=result=>
            {
                if(result.actor==session.LocalActor?.id) Linger(touches.Damaged(result.attack));
            };
        }

        private void Linger(float hit) {if(hit>0) lingering=Mathf.Max(lingering,hit);}

        public void Step(float dt)
        {
            var world=session.World;var actor=session.LocalActor;
            if(world==null || actor==null || !actor.player || !actor.connected || session.Pause.IsPaused(actor.level)) {LocalDose=0;return;}
            clock+=dt;listAge+=dt;
            if(clock<Period) return;
            float elapsed=clock;clock=0;
            bool changed=false;
            if(wasDown && !actor.down) changed|=PlayerRadiation.LimitAfterRevival(actor);
            wasDown=actor.down;
            if(listAge>=ListPeriod || sourcesWorld!=world.worldId || sourcesLevel!=actor.level) Collect(world,actor.level);
            var centre=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.5f);
            var room=geometry.Get(actor.level);
            var depth=room.WaterAt(actor.Position,Anatomy.Movement(actor).height);
            int oxygen=PlayerBreathing.Remaining(actor);
            float spent=actor.oxygenSpent;
            float seconds=PlayerBreathing.Step(actor,depth,elapsed);
            if(oxygen!=PlayerBreathing.Remaining(actor) || spent>0 && actor.oxygenSpent==0)
            {
                actor.revision++;
                changed=true;
            }
            if(seconds>0)changed|=combat.Suffocate(actor,seconds);
            if(actor.poison>0 || actor.poisonElapsed>0 || PlayerPoison.Intoxicated(actor))changed|=combat.AdvancePoison(actor,elapsed);
            float dose=room.radiationAt?.Invoke(centre,depth!=WaterDepth.Dry)??0;
            foreach(var prop in sources)
                dose+=PlayerRadiation.Dose(PropCatalog.Get(prop.definition).radioactivity,Vector2.Distance(centre,prop.Center));
            foreach(var creature in creatures)
            {
                if(creature.down || creature.level!=actor.level || ActorPresence.Hidden(creature)) continue;
                var aura=ActorTypes.Get(creature.actorType).radiationAura;bool flaring=creature.creature?.mode==ZombieBrain.FlareMode;
                var at=creature.Position+Vector2.up*(Anatomy.Movement(creature).height*.5f);
                dose+=PlayerRadiation.Dose(aura.Strength(flaring),Vector2.Distance(centre,at),aura.Radius(flaring));
            }
            // drad2: the mean of the fading dose over this step.
            if(lingering>0)
            {
                float after=Mathf.Max(0,lingering-PlayerRadiation.LingeringFadePerSecond*elapsed);
                dose+=(lingering+after)*.5f;lingering=after;
            }
            LocalDose=actor.down?0:dose;
            int whole=Mathf.FloorToInt(actor.radiation);
            if(PlayerRadiation.Accumulate(actor,LocalDose,elapsed) && Mathf.FloorToInt(actor.radiation)!=whole)
            {
                actor.revision++;
                changed=true;
            }
            changed|=combat.LimitHealth(actor);
            bool regenerated=CarriedItems.Regenerate(actor,elapsed,session.LevelTime.ReadLocal(actor.level));
            if(HealingRules.AdvanceSelfHealing(actor,elapsed) || regenerated)
            {
                actor.revision++;
                changed=true;
            }
            if(changed) session.PublishActor(actor);
        }

        private void Collect(WorldState world,string level)
        {
            sources.Clear();creatures.Clear();listAge=0;sourcesWorld=world.worldId;sourcesLevel=level;
            foreach(var prop in world.props)
                if(prop.level==level && PropCatalog.Get(prop.definition).radioactivity>0) sources.Add(prop);
            foreach(var other in world.actors)
                if(!other.player && other.level==level && ActorTypes.Get(other.actorType).radiationAura is {strength:>0}) creatures.Add(other);
        }
    }
}
