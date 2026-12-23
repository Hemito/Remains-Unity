using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class ProjectileState : ExtensibleState
    {
        public AttackEvent launch;
        public string owner;
        public int generation;
        public uint sequence;
        public float flightSpeed,traveled;
        public bool finished;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool phoenixHit;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public ushort[] bearings;
        // A pre-207 flight keeps its angle-only integrator until impact.
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool boundedGuidance;
        internal float Range()
        {
            float range=Vector2.Distance(launch.Origin,launch.End);
            if(launch.weapon==PhoenixFlame.Weapon)
                return Mathf.Min(range,flightSpeed*new PhoenixFlame(launch.id).Frames/30);
            if(launch.fuseDistance==0)return range;
            if(launch.attacker!=CampaignFinal.ShipId || launch.weapon!=ThunderSalvo.Weapon ||
                !(launch.fuseDistance>0 && launch.fuseDistance<=range))
                throw new InvalidOperationException($"Некорректная дистанция подрыва {launch.fuseDistance} у {launch.weapon}, выстрел {launch.id}.");
            return launch.fuseDistance;
        }
        public LinearProjectilePath Path()
        {
            if(launch==null || string.IsNullOrEmpty(launch.id) || string.IsNullOrEmpty(launch.level) || string.IsNullOrEmpty(launch.attacker))
                throw new InvalidOperationException("Сохранённый полёт не содержит ID выстрела, уровня или автора.");
            var delta=launch.End-launch.Origin;
            float range=Range();
            var profile=Content.WeaponCatalog.Contains(launch.weapon)?Content.WeaponCatalog.Get(launch.weapon):null;
            if(launch.weapon==PhoenixFlame.Weapon)
                return new LinearProjectilePath(launch.Origin,delta,flightSpeed,range,traveled,finished)
                    {Flame=new PhoenixFlame(launch.id)};
            if(launch.guidedTarget!=null)
            {
                var path=new LinearProjectilePath(launch.Origin,delta,flightSpeed,range,traveled,finished);
                path.Course=new GuidedCourse(path,launch.weapon,profile.flightAcceleration,bearings,boundedGuidance);
                return path;
            }
            return new LinearProjectilePath(launch.Origin,delta,flightSpeed,range,traveled,finished,
                profile?.flightGravity??0,EnclaveWing.Rocket(launch.attacker,launch.weapon)?10.8f:profile?.flightAcceleration??0);
        }
        public ProjectileState Copy()=>StateJson.Copy(this);
    }
    public static class ProjectileLifecycle
    {
        public static void BeginSession(WorldState world)
        {
            foreach(var flight in world.projectiles)
            {flight.Path();flight.owner=null;flight.generation++;flight.sequence=0;}
        }
        public static void Reassign(WorldState world,IReadOnlyCollection<string> owners)
            =>ReassignAndReportChanges(world,owners);
        public static bool ReassignAndReportChanges(WorldState world,IReadOnlyCollection<string> owners)
        {
            bool changed=false;
            var players=world.actors.Where(a=>a.player && a.connected && owners.Contains(a.owner)).ToArray();
            foreach(var flight in world.projectiles)
            {
                if(flight.finished) continue;
                if(players.Any(a=>a.owner==flight.owner && a.level==flight.launch.level)) continue;
                string next=NearbySimulationClient.Select(players,flight.launch.level,flight.Path().Position);
                if(next==flight.owner) continue;
                flight.owner=next;flight.generation++;flight.sequence=0;
                changed=true;
            }
            return changed;
        }
        public static bool AcceptProgress(ProjectileState flight,string owner,int generation,uint sequence,float traveled,bool finished,ushort[] bearings=null)
        {
            float range=flight.Range();
            if(flight.finished || string.IsNullOrEmpty(owner) || owner!=flight.owner || generation!=flight.generation ||
                unchecked((int)(sequence-flight.sequence))<=0 || !float.IsFinite(traveled) || traveled<flight.traveled || traveled>range) return false;
            if(flight.launch.guidedTarget!=null)
            {
                if(bearings==null || !GuidedCourse.Matches(traveled,range,bearings.Length) ||
                    flight.bearings is {} before && (before.Length>bearings.Length ||
                        !before.AsSpan().SequenceEqual(bearings.AsSpan(0,before.Length))))return false;
                flight.bearings=bearings;
            }
            else if(bearings!=null)return false;
            flight.traveled=traveled;flight.finished=finished || traveled==range;flight.sequence=sequence;
            return true;
        }
    }
}
