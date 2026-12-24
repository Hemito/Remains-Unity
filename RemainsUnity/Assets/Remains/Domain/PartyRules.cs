using System.Collections.Generic;
using System.Linq;

namespace Remains.Domain
{
    public static class PartyRules
    {
        public static bool ResolveDefeat(WorldState world,IPartyDefeatRule rule=null)
            =>ResolveDefeat(world,rule,out _);

        internal static bool ResolveDefeat(WorldState world,IPartyDefeatRule rule,
            out List<ActorState> defeatedPilots)
        {
            defeatedPilots=null;
            rule??=new HubPartyDefeatRule();
            var players=world.actors.Where(a=>a.player && a.connected).ToArray();
            var statuses=players.Select(a=>new PartyMemberStatus(a)).ToArray();
            if(players.Length==0 || !rule.IsDefeated(statuses)) return false;
            // Validate every result before applying any: one bad mod result cannot half-recover a party.
            var recoveries=statuses.Select((member,index)=>rule.Recovery(member,index)).ToArray();
            foreach(var recovery in recoveries)
            {
                if(string.IsNullOrWhiteSpace(recovery.level) || float.IsNaN(recovery.health) || float.IsInfinity(recovery.health) || recovery.health<=0 ||
                    float.IsNaN(recovery.position.x) || float.IsInfinity(recovery.position.x) || float.IsNaN(recovery.position.y) || float.IsInfinity(recovery.position.y))
                    throw new System.InvalidOperationException($"Правило поражения вернуло некорректное восстановление: level={recovery.level}, health={recovery.health}, position={recovery.position}.");
            }
            // Returning players reserve a place in order. Disconnected bodies stay where they were.
            var occupied=rule is HubPartyDefeatRule?world.actors.Where(p=>p.player && !p.connected && p.level=="hub").ToList():null;
            var hub=occupied!=null?RoomLayout.Load("hub",world):null;
            if(hub==null)
                foreach(string level in recoveries.Select(r=>r.level).Distinct()) RoomLayout.Load(level,world);
            if(hub!=null && world.campaign!=null && players.Any(p=>p.level==ThunderBoarding.Level))
                EndFlightAttempt(world);
            for(int i=0;i<players.Length;i++)
            {
                var actor=players[i];var recovery=recoveries[i];
                // World.ggDieStep checks the suit before it is removed. In co-op a
                // single incapacitated player can still be rescued by a teammate.
                if(hub!=null && world.campaign!=null && CampaignSuit.Active(actor))
                    (defeatedPilots??=new()).Add(actor);
                CampaignSuit.Transfer(actor,recovery.level);
                actor.health=recovery.health;actor.down=false;PropImpactCooldown.Clear(actor);actor.level=recovery.level;
                OrganHealth.RestoreAfterDefeat(actor);
                actor.Position=recovery.position;actor.Velocity=UnityEngine.Vector2.zero;ActorPose.Select(actor,"idle");
                if(hub!=null)
                {
                    CharacterPlacement.SeparateInHub(world,actor,hub,occupied);
                    occupied.Add(actor);
                }
                if(recovery.removePeriodicInjuries) actor.injuries.RemoveAll(injury=>injury.periodicDamage);
                actor.lifecycleSequence++;actor.revision++;
            }
            world.revision++;
            return true;
        }

        // Suspended rooms keep their projectiles. After a wipe the previous volley
        // must not resume homing on the same actor IDs at the next deployment.
        private static void EndFlightAttempt(WorldState world)
        {
            var cancelled=new HashSet<string>();
            world.projectiles.RemoveAll(flight=>
            {
                if(flight.finished || flight.launch.level!=ThunderBoarding.Level)return false;
                cancelled.Add("projectile:"+flight.launch.id);
                return true;
            });
            if(cancelled.Count>0)world.completedTransactions.RemoveAll(cancelled.Contains);
        }
    }
}
