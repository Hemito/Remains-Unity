using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    public sealed class GrenadeTelekinesis
    {
        private readonly CoopSession session;
        private readonly InteractionAdapter adapter;
        private readonly SimulationGeometry geometry;
        private readonly GrenadeController flights;
        private PropState body;
        private string selected;
        private int requestedGeneration;
        private float waiting;

        public GrenadeTelekinesis(CoopSession session,InteractionAdapter adapter,SimulationGeometry geometry,GrenadeController flights)
        {this.session=session;this.adapter=adapter;this.geometry=geometry;this.flights=flights;}

        public GrenadeState Candidate(ActorState actor,Vector2 cursor,float nearest)
        {
            GrenadeState best=null;
            foreach(var flight in flights.Flights)
            {
                var grenade=flight.state;
                if(grenade.level!=actor.level || grenade.holder!=null || grenade.remaining<=0) continue;
                float distance=Vector2.Distance(grenade.Position,cursor);
                if(distance<nearest) {nearest=distance;best=grenade;}
            }
            return best;
        }

        public void Begin(ActorState actor,GrenadeState grenade)
        {
            body=GrenadeRules.TelekinesisBody(grenade,body);
            var rule=session.Rules.Telekinesis;
            string rejection=TelekinesisGrab.Rejection(rule,actor,body,geometry.Get);
            if(rejection!=null) {session.ShowNotice(rejection);return;}
            selected=grenade.id;requestedGeneration=grenade.generation;waiting=0;
            adapter.RequestGrenadeHold(selected,requestedGeneration,false);
        }

        public bool TryPowerThrow()
        {
            var actor=session.LocalActor;
            if(selected==null || actor==null || session.Pause.IsPaused(actor.level) ||
                session.Rules.Telekinesis is not MassLimitedTelekinesisRule rule) return false;
            var flight=flights.Find(selected)?.state;
            if(flight==null || flight.holder!=actor.id || flight.owner!=actor.owner || flight.remaining<=0 ||
                ProgressionCatalog.Original.TelekineticThrow(actor.progression).impulseSpeed<=0 ||
                rule.Rejection(actor,GrenadeRules.TelekinesisBody(flight,body),true)!=null) return false;
            Release(actor,flight,true);
            return true;
        }

        private void Release(ActorState actor,GrenadeState flight,bool powerThrow)
        {
            flight.angularVelocity=GrenadeLaunch.AngularVelocity(flight.Velocity,actor.facing,WeaponCatalog.Get(flight.weapon));
            adapter.SendGrenade(flight,false);
            adapter.RequestGrenadeHold(selected,flight.generation,true,powerThrow);
            selected=null;
        }

        public float Step(ActorState actor,bool key,Vector2 aim,float dt,out bool holding)
        {
            holding=false;
            if(selected==null) return 0;
            var grenade=flights.Find(selected)?.state;
            if(grenade==null || grenade.level!=actor.level || grenade.remaining<=0) {selected=null;return 0;}
            if(grenade.holder!=actor.id || grenade.owner!=actor.owner)
            {
                if(grenade.holder!=null || grenade.generation!=requestedGeneration) {selected=null;return 0;}
                waiting+=dt;
                if(!key || waiting>=1)
                {
                    // Release also covers a successful capture whose reply is still in transit.
                    adapter.RequestGrenadeHold(selected,requestedGeneration+1,true);
                    if(key) session.ShowNotice(Remains.Content.GameLocalization.UiText("source.GrenadeTelekinesis.6170ab3347e77d13", "Захват гранаты не подтверждён.", "RemainsUnity/Assets/Remains/Gameplay/GrenadeTelekinesis.cs"));
                    selected=null;
                }
                return 0;
            }
            body=GrenadeRules.TelekinesisBody(grenade,body);
            var rule=session.Rules.Telekinesis;
            string rejection=rule.Rejection(actor,body,true);
            if(!key || rejection!=null)
            {
                if(rejection!=null) session.ShowNotice(rejection);
                Release(actor,grenade,false);
                return 0;
            }
            var limits=TelekinesisFollow.Limits(rule,actor);
            GrenadeRules.MoveHeld(grenade,geometry.Get(grenade.level),rule.Target(actor,aim),dt,limits.responseScale,limits.axisSpeed);
            holding=true;
            return rule.ManaPerSecond(actor,body)*dt;
        }
    }
}
