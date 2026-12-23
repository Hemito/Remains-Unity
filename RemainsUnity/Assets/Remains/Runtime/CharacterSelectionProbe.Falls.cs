using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        const string FallsLevel=CampaignCaptives.Level;
        // The layout from the solo route has all five arrivals and enough time to pause between them.
        const int FallsSeed=1037715653;
        bool FallsProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".falls");
        string[] guardsBeforeTransfer;
        double alarmBeforeTransfer;

        static bool GateGuard(ActorState actor)=>actor.level==FallsLevel && actor.id.Contains(":alarm:");
        static string[] GateRoster(WorldState world)=>world.actors.Where(GateGuard)
            .Select(a=>a.id+"="+a.actorType).OrderBy(id=>id,System.StringComparer.Ordinal).ToArray();

        IEnumerator HostFalls()
        {
            deadline=Time.unscaledTime+130;
            var session=runtime.Session;
            var world=session.ServerWorld;
            Require(world.seed==FallsSeed && !world.campaign.objectives.ContainsKey("storyStable"),"Нужна новая кампания для заставы.");
            // Skip the intervening story chapters. Travel, alarm, spawning and transfer are ordinary commands.
            world.campaign.objectives.Add("storyStable",new(){1});
            session.CommitWorld();
            evidence.stage="falls-host-travel";
            yield return Until(()=>session.ServerPlayers.Any(p=>p.connected && p.level==FallsLevel));
            evidence.stage="falls-host-pause";
            yield return Until(()=>session.Pause.IsServerPaused(FallsLevel) && world.campaign.fallsAlarm!=null);
            var active=GateRoster(world);
            Require(active.Length is >0 and <5 && session.Mechanisms.Trials.Falls.Capacity==5,
                $"Передача вне вызова охраны, в строю {active.Length}.");
            Debug.Log($"FallsHostPair PASS начало {world.campaign.fallsAlarm.started:R}, пауза {session.LevelTime.ReadServer(FallsLevel):R}, {string.Join(", ",active)}");
        }

        IEnumerator GuestFalls()
        {
            deadline=Time.unscaledTime+130;
            var session=runtime.Session;
            void Place(Vector2 position)
            {
                var player=session.LocalActor;
                player.Position=position;player.Velocity=Vector2.zero;player.revision++;
                runtime.WorldCamera.transform.position=new Vector3(position.x,position.y+1,-10);
                session.PublishActor(player);
                session.PublishPose(player);
            }
            if(GroupHandoff && File.Exists(runtime.Options.Report+".slow-start"))
                session.Handoff.BatchSuccessorDelay=2.5f;
            evidence.stage="falls-guest-map";
            yield return Until(()=>session.World.campaign.Done("storyStable",1));
            var map=session.Travel.Find("original:hub:worldMap","hub");
            Place(map.Arrival);
            yield return new WaitForSecondsRealtime(.4f);
            session.Travel.RequestRegion(map.id,FallsLevel);
            yield return Until(()=>session.LocalActor?.level==FallsLevel && !runtime.Hud.RoomPresentationPending && !session.Travel.Pending);
            var root=FactoryContentSources.Require(session.World,FallsLevel).GetComponent<FactoryLevelRoot>();
            var zone=CampaignAreas.AreaBounds(root.Objects.Single(p=>p.Source.Id==FallsAlarm.Trigger));
            Require(session.World.campaign.fallsAlarm==null,"Застава вызвала охрану до подхода.");
            evidence.stage="falls-guest-trigger";
            Place(zone.center);
            yield return Until(()=>session.World.campaign.fallsAlarm!=null && session.World.actors.Any(GateGuard));
            session.Pause.SetManual(true);
            evidence.stage="falls-guest-pause";
            yield return Until(()=>session.Pause.IsPaused(FallsLevel));
            guardsBeforeTransfer=GateRoster(session.World);
            alarmBeforeTransfer=session.World.campaign.fallsAlarm.started;
            Require(guardsBeforeTransfer.Length is >0 and <5,"Гость не прервал вызов вовремя.");
            Debug.Log($"FallsGuestPair PASS начало {alarmBeforeTransfer:R}, {string.Join(", ",guardsBeforeTransfer)}");
        }

        IEnumerator VerifyRestoredFalls()
        {
            evidence.stage="falls-restore";
            var session=runtime.Session;
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld();
            var world=session.ServerWorld;
            var before=GateRoster(saved);
            double pausedAt=saved.levelTimes.Single(t=>t.level==FallsLevel).elapsedSeconds;
            Require(before.Length is >0 and <5 && !guardsBeforeTransfer.Except(before).Any() &&
                saved.campaign.fallsAlarm?.started==alarmBeforeTransfer && world.campaign.fallsAlarm?.started==alarmBeforeTransfer &&
                session.LocalActor.level==FallsLevel && session.LevelTime.ReadServer(FallsLevel)>=pausedAt,
                $"Откат тревоги, часов или участников после передачи, в снимке {before.Length}, уровень {session.LocalActor.level}.");
            Require(!session.Pause.IsServerPaused(FallsLevel),"Пауза прошлого сеанса заблокировала карту после передачи.");
            yield return Until(()=>session.LevelTime.ReadServer(FallsLevel)>=alarmBeforeTransfer+8);
            var final=GateRoster(world);
            Require(final.Length==5 && final.Distinct().Count()==5 && !before.Except(final).Any() &&
                world.contentPatches.Count(id=>id.StartsWith(FallsLevel+":",System.StringComparison.Ordinal) && id.Contains(":alarm-v1:"))==5 &&
                world.campaign.fallsAlarm.started==alarmBeforeTransfer,"Подкрепление потеряно или вызвано повторно.");
            Debug.Log($"FallsRestorePair PASS начало {alarmBeforeTransfer:R}, передано {before.Length}, в строю {final.Length}, время {session.LevelTime.ReadServer(FallsLevel):R}");
        }
    }
}
