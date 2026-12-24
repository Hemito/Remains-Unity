using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool TrapPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".trap-pair");
        const string TrapLevel="hql";
        string wireRack;
        string[] plateRacks;
        readonly Dictionary<string,float> pausedFuses=new();

        static HazardState PairPlate(WorldState world)=>world.hazards.Single(h=>
            h.id.StartsWith("hql:3,0:",StringComparison.Ordinal) && h.definition=="trigplate" &&
            h.targets.Length==2 && h.targets.All(id=>world.hazards.Any(t=>t.id==id && t.definition=="damgren")));

        static GrenadeState[] CheckVolley(WorldState world,string[] racks)
        {
            var active=world.grenades.Where(g=>racks.Contains(g.attacker)).ToArray();
            Require(active.Length>0 && active.All(g=>g.level==TrapLevel && g.weapon=="item:hgren" &&
                g.remaining>0 && g.remaining<=1.5f),"Нет активных гранат плиты или неверный запал.");
            foreach(var rack in racks)
            {
                var state=world.hazards.SingleOrDefault(h=>h.id==rack)?.launcher;
                int fired=state?.fired??3;
                Require(fired+(state?.pending??0)==3 &&
                    active.Count(g=>g.attacker==rack)==fired &&
                    Enumerable.Range(1,fired).All(i=>active.Any(g=>g.id==rack+":drop:"+i && g.attacker==rack)),
                    $"Неполная очередь {rack}, выпущено {fired}, осталось {state?.pending??0}.");
            }
            return active;
        }

        IEnumerator HostTrapPair()
        {
            deadline=Time.unscaledTime+130;
            var session=runtime.Session;
            var world=session.ServerWorld;
            Require(world.seed==104,"Нужна новая кампания с seed 104.");
            world.campaign.objectives.Add(CampaignAllies.Community,new(){1,2,3});
            session.CommitWorld();
            evidence.stage="trap-host-travel";
            yield return Until(()=>session.ServerPlayers.Any(p=>p.connected && p.level==TrapLevel));
            var racks=PairPlate(world).targets;
            evidence.stage="trap-host-pause";
            yield return Until(()=>session.Pause.IsServerPaused(TrapLevel) && world.grenades.Any(g=>racks.Contains(g.attacker)));
            Require(session.ServerPlayers.Single(p=>p.connected && p.level==TrapLevel).character=="pony-guest",
                "На уровне должен быть только гость.");
            var active=CheckVolley(world,racks);
            Debug.Log($"TrapHostPair PASS {active.Length} в полёте, запалы {string.Join(", ",active.Select(g=>g.remaining))}");
        }

        string chargePlate,removedCharge;
        string[] chargeIds;

        // Isolated HQL probe. Move under the floor to reach the charge without crossing the pressure plate.
        IEnumerator PrepareChargePlate()
        {
            var session=runtime.Session;
            var world=session.World;
            var plate=world.hazards.Single(h=>h.id.StartsWith("hql:3,0:",StringComparison.Ordinal) &&
                h.definition=="trigplate" && h.targets.Length==2 &&
                h.targets.All(id=>world.hazards.Any(t=>t.id==id && t.definition=="damexpl1")));
            chargePlate=plate.id;
            chargeIds=plate.targets.ToArray();
            if(!File.Exists(runtime.Options.Report+".disarm-charge"))yield break;
            var charge=world.hazards.Where(h=>chargeIds.Contains(h.id)).OrderBy(h=>h.x).First();
            removedCharge=charge.id;
            evidence.stage="trap-disarm-skill";
            PlacePairPlayer(charge.Position-Vector2.up*1.6f);
            yield return new WaitForSecondsRealtime(.4f);
            var (skill,rank)=HazardRules.SkillRequirement(charge,HazardRules.Profile(charge));
            Require(skill=="explosives" && rank>0 && rank<=5,"Неверное требование для заряда "+charge.id);
            var profile=session.LocalActor.progression;
            int current=profile.SkillPointsIn(skill);
            int points=CharacterProgression.StandardRanks[rank-1]-current;
            Require(points>0 && !session.Hazards.RequestAction(charge.id) && !session.Hazards.Pending,
                "Обезвреживание доступно без навыка.");
            int missing=points-profile.skillPoints;
            for(int i=0;i<missing;i+=DebugItems.ShiftCount)
                session.RequestDebugGrant(DebugItems.SkillPoints,DebugItems.ShiftCount);
            yield return Until(()=>session.LocalActor.progression.skillPoints>=points);
            session.RequestSkillAllocation(new[]{new SkillAllocation {id=skill,amount=points,expected=current}});
            yield return Until(()=>HazardRules.MeetsSkillRequirement(session.LocalActor,skill,rank));
            evidence.stage="trap-disarm";
            Require(session.Hazards.RequestAction(charge.id),"Не отправлено обезвреживание "+charge.id);
            yield return Until(()=>!session.Hazards.Pending);
            yield return Until(()=>!session.World.hazards.Any(h=>h.id==removedCharge));
            CheckCharges(session.World,false);
            Debug.Log($"TrapDisarmPair PASS {charge.id}, навык {skill} {rank}, три шашки динамита.");
        }

        void CheckCharges(WorldState world,bool triggered)
        {
            foreach(var id in chargeIds)
            {
                Require(world.hazards.Count(h=>h.id==id)==(triggered || id==removedCharge?0:1),
                    "Неверное число зарядов "+id);
                var drops=world.containers.Where(c=>c.id.StartsWith("drop:hazard:"+id+":",StringComparison.Ordinal)).ToArray();
                Require(drops.Length==(id==removedCharge?3:0) && drops.All(c=>c.level==TrapLevel && c.items.Count==1 &&
                    c.items[0].definition=="item:dinamit" && c.items[0].count==1),"Неверная добыча заряда "+id);
            }
        }

        IEnumerator VerifyChargePlate(WorldState saved)
        {
            var session=runtime.Session;
            evidence.stage="trap-charge-plate";
            CheckCharges(saved,false);
            var plate=session.World.hazards.Single(h=>h.id==chargePlate);
            Require(!plate.closed && !plate.occupied && plate.targets.SequenceEqual(chargeIds),"Изменились связи плиты "+plate.id);
            var hits=new HashSet<string>();
            string duplicate=null;
            void Hit(DamageResult damage)
            {
                if(session.LocalActor is not {} player || damage.actor!=player.id)return;
                RestoreTestShooter(player);
                if(damage.amount>0 && chargeIds.Contains(damage.attack) && !hits.Add(damage.attack))duplicate=damage.attack;
            }
            int initial=session.Hazards.Explosions;
            var expected=chargeIds.Where(id=>id!=removedCharge).ToArray();
            var input=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            runtime.Combat.DamageApplied+=Hit;
            try
            {
                PlacePairPlayer(plate.Position);
                float until=Time.unscaledTime+5;
                while(Time.unscaledTime<until && hits.Count<expected.Length)yield return null;
                yield return new WaitForSecondsRealtime(.5f);
                int explosions=session.Hazards.Explosions-initial;
                Require(explosions==expected.Length && duplicate==null && hits.SetEquals(expected),
                    $"Плита {chargePlate}, ожидалось {expected.Length}, взрывов {explosions}, урон {string.Join(", ",hits)}, повтор {duplicate}.");
                CheckCharges(session.ServerWorld,true);
                Debug.Log($"TrapChargesPair PASS {chargePlate}, взрывов {explosions}, попаданий {hits.Count}, снят {removedCharge??"ни один"}.");
            }
            finally
            {
                runtime.Combat.DamageApplied-=Hit;
                runtime.CommandSource=input;
            }
        }

        IEnumerator GuestTrapPair()
        {
            deadline=Time.unscaledTime+130;
            var session=runtime.Session;
            evidence.stage="trap-guest-map";
            yield return Until(()=>session.World.campaign.Done(CampaignAllies.Community,3));
            var map=session.Travel.Find("original:hub:worldMap","hub");
            PlacePairPlayer(map.Arrival);
            yield return new WaitForSecondsRealtime(.4f);
            session.Travel.RequestRegion(map.id,TrapLevel);
            yield return Until(()=>session.LocalActor?.level==TrapLevel && !runtime.Hud.RoomPresentationPending && !session.Travel.Pending);
            yield return PrepareChargePlate();
            var wire=session.World.hazards.Single(h=>h.id.StartsWith("hql:4,0:",StringComparison.Ordinal) && h.definition=="trigridge");
            wireRack=wire.targets.Single();
            var plate=PairPlate(session.World);
            plateRacks=plate.targets;
            evidence.stage="trap-guest-wire";
            PlacePairPlayer(wire.Position);
            yield return ObserveTrapHits(new[]{wireRack},3);
            evidence.stage="trap-guest-plate";
            PlacePairPlayer(plate.Position);
            yield return Until(()=>session.World.grenades.Any(g=>plateRacks.Contains(g.attacker)));
            session.Pause.SetManual(true);
            yield return Until(()=>session.Pause.IsPaused(TrapLevel));
            foreach(var g in session.World.grenades.Where(g=>plateRacks.Contains(g.attacker)))
                pausedFuses.Add(g.id,g.remaining);
            Require(pausedFuses.Count>0,"Гость не успел остановить полёт гранат.");
            Debug.Log($"TrapGuestPair PASS растяжка {wireRack}, плита {plate.id}, в полёте {pausedFuses.Count}.");
        }

        IEnumerator VerifyRestoredTrapPair()
        {
            evidence.stage="trap-restore";
            var session=runtime.Session;
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld();
            var active=CheckVolley(saved,plateRacks);
            Require(session.LocalActor.level==TrapLevel && !session.Pause.IsServerPaused(TrapLevel) &&
                !saved.hazards.Any(h=>h.id==wireRack) && !saved.grenades.Any(g=>g.attacker==wireRack) &&
                pausedFuses.All(p=>active.Any(g=>g.id==p.Key && g.remaining<=p.Value+.001f)),
                "Откат очереди, запала или места игрока при передаче штаба.");
            yield return ObserveTrapHits(plateRacks,6);
            yield return VerifyChargePlate(saved);
            Debug.Log($"TrapRestorePair PASS из снимка {active.Length}, после передачи завершились обе очереди.");
        }

        IEnumerator ObserveTrapHits(string[] racks,int expected,bool healthOnly=false)
        {
            var session=runtime.Session;
            var flights=new HashSet<string>();
            var hits=new HashSet<string>();
            string duplicate=null;
            void Hit(DamageResult damage)
            {
                if(session.LocalActor is not {} player || damage.actor!=player.id)return;
                if(healthOnly)RestoreTestHealth(player);
                else RestoreTestShooter(player);
                if(damage.amount>0 && racks.Any(id=>damage.attack?.StartsWith(id+":drop:",StringComparison.Ordinal)==true)
                    && !hits.Add(damage.attack))duplicate=damage.attack;
            }
            var input=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            runtime.Combat.DamageApplied+=Hit;
            try
            {
                float until=Time.unscaledTime+18;
                while(Time.unscaledTime<until)
                {
                    foreach(var g in session.World.grenades)
                        if(racks.Contains(g.attacker) && g.owner==session.LocalOwner && g.weapon=="item:hgren")flights.Add(g.id);
                    if(flights.Count==expected && hits.Count>0 && !session.World.grenades.Any(g=>racks.Contains(g.attacker)))break;
                    yield return null;
                }
                Debug.Log($"TrapVolley {racks[0]}, полётов {flights.Count}, попаданий {hits.Count}, игрок {session.LocalActor.Position}.");
                Require(flights.Count==expected && hits.Count>0 && hits.IsSubsetOf(flights) && duplicate==null &&
                    !session.World.hazards.Any(h=>racks.Contains(h.id)) && !session.World.grenades.Any(g=>racks.Contains(g.attacker)),
                    $"Нарушена очередь {racks[0]}, полётов {flights.Count}/{expected}, попаданий {hits.Count}, повтор {duplicate}.");
            }
            finally
            {
                runtime.Combat.DamageApplied-=Hit;
                runtime.CommandSource=input;
            }
        }
    }
}
