using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class GrenadeFlight
    {
        public GrenadeState state;
        public GrenadeMessage message;
        public bool requested;
        internal bool explosive;
        public Func<Vector2,Vector2,bool> lightContact;
        public readonly ReplicationCadence progressCadence=new(.1);
        public Vector2 position=>state.Position;
    }
    public sealed class GrenadeController
    {
        public IReadOnlyList<GrenadeFlight> Flights=>flights;
        internal GrenadeWarnings Warnings {get;}=new();
        public GrenadeFlight Find(string id)=>flights.Find(flight=>flight.state.id==id);
        public event Action<GrenadeFlight> Created;
        public event Action<GrenadeState,float> Impact;
        private readonly List<GrenadeFlight> flights=new();
        private readonly CoopSession session;
        private readonly InteractionAdapter adapter;
        private readonly SimulationGeometry geometry;
        private readonly LightBallContacts lightContacts;
        private readonly Dictionary<string,Vector2> observedExplosions=new();
        private readonly SimulationTimer throwCooldown=new();
        private string localActorId;
        private int localGeneration,localLifecycle;
        public bool TryThrow(Vector2 aim,bool timedFuse=false)
        {
            if(!throwCooldown.Ready || !adapter.ThrowGrenade(aim,session.LocalActor is { } actor?geometry.Get(actor.level):null,timedFuse)) return false;
            throwCooldown.Restart(Remains.Content.WeaponCatalog.Get("grenade").cooldown);
            return true;
        }
        public GrenadeController(CoopSession session,InteractionAdapter adapter,CombatController combat,SimulationGeometry geometry)
        {
            this.geometry=geometry;
            this.session=session;this.adapter=adapter;
            lightContacts=new LightBallContacts(session);
            session.Changed+=Reconcile;
            adapter.GrenadeUpdated+=Accept;
            combat.LocalExplosionPosition=(id,generation)=>
            {
                if(observedExplosions.TryGetValue(id+":"+generation,out var position)) return position;
                var active=flights.Find(f=>f.state.id==id && f.state.generation==generation);
                return active==null?(Vector2?)null:active.position;
            };
        }
        private void Reconcile()
        {
            var local=session.LocalActor;
            if(localActorId!=local?.id || localGeneration!=local?.generation || localLifecycle!=local?.lifecycleSequence)
            {
                localActorId=local?.id;localGeneration=local?.generation??0;localLifecycle=local?.lifecycleSequence??0;
                throwCooldown.Restart(0);
            }
            if(session.World==null) {Warnings.Clear();flights.Clear();observedExplosions.Clear();return;}
            foreach(var state in session.World.grenades) Accept(state);
            flights.RemoveAll(f=>!session.World.grenades.Any(g=>g.id==f.state.id));
        }
        private void Accept(GrenadeState state)
        {
            var flight=flights.Find(f=>f.state.id==state.id);
            if(flight==null)
            {
                flight=new GrenadeFlight {state=state.Copy(),explosive=Remains.Content.WeaponCatalog.Get(state.weapon).explosive,
                    message=new GrenadeMessage {id=state.id,attacker=state.attacker,level=state.level}};
                if(LightTestItems.IsContactProjectile(state.weapon))
                {
                    lightContacts.Prepare(state.level);
                    var captured=flight;
                    flight.lightContact=(from,to)=>lightContacts.Hit(captured.state,geometry.Get(captured.state.level),from,to);
                }
                flights.Add(flight);Created?.Invoke(flight);return;
            }
            if(state.generation<flight.state.generation) return;
            if(state.generation!=flight.state.generation || (state.owner!=session.LocalOwner && unchecked((int)(state.sequence-flight.state.sequence))>0))
            {flight.state=state.Copy();flight.requested=false;}
        }
        private readonly ConnectedPlayers connected=new();
        public void Step(float dt,ConnectedPlayers framePlayers=null)
        {
            Warnings.Clear();
            if(session.World==null) return;
            if(session.LocalActor is { } local && !session.Pause.IsPaused(local.level)) throwCooldown.Advance(dt);
            if(flights.Count==0) return;
            if(framePlayers==null) {connected.Refresh(session.World);framePlayers=connected;}
            foreach(var flight in flights)
            {
                var state=flight.state;
                if(state.owner==null || !framePlayers.OnLevel(state.level)) continue;
                if(session.Pause.IsPaused(state.level)) continue;
                if(state.remaining>0)
                {
                    float speed=GrenadeRules.Step(state,geometry.Get(state.level),dt,
                        state.owner==session.LocalOwner?flight.lightContact:null);
                    if(speed>0 && state.owner==session.LocalOwner) Impact?.Invoke(state,speed);
                }
                if(flight.explosive)Warnings.Add(state);
                if(state.remaining<=0)
                {
                    bool light=Remains.Content.WeaponCatalog.Get(state.weapon).IsThrowableLight;
                    if(!light)observedExplosions[state.id+":"+state.generation]=state.Position;
                    if(state.owner==session.LocalOwner && !flight.requested)
                    {
                        flight.requested=true;
                        var attack=state.Attack();
                        var hits=light?null:session.World.actors.Where(a=>!a.player && AttackScope.Includes(attack,a) && HitGeometry.Contacts(a,attack)).Select(a=>a.id).ToArray();
                        adapter.SendGrenade(state,true,hits);
                    }
                }
                else if(state.owner==session.LocalOwner && flight.progressCadence.TryAdvance(Time.unscaledTimeAsDouble))
                    adapter.SendGrenade(state,false);
            }
        }
    }
}
