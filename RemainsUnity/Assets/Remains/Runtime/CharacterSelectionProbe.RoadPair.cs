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
        bool RoadPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".road-pair");
        int roadExperience;

        IEnumerator SelectCanter(string destination)
        {
            var session=runtime.Session;
            var map=session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map);
            Require(TravelRules.RegionOnMap(session.World,map,"canter") &&
                !TravelRules.RegionOnMap(session.World,map,ZebraEncounter.Road) &&
                TravelRules.RegionOnMap(session.World,map,ZebraEncounter.Village)==(destination=="canter"),
                "Неверные направления на карте до "+destination);
            PlacePairPlayer(map.Arrival);
            session.Travel.RequestRegion(map.id,"canter");
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            Require(session.LocalActor.level==destination,"Поездка в Кантерлот привела в "+session.LocalActor.level);
        }

        IEnumerator BeginRoadMeeting()
        {
            evidence.stage="road-open";
            deadline=Time.unscaledTime+140;
            var session=runtime.Session;
            var state=session.ServerWorld.campaign;
            // Skip the earlier chapters, but leave the road and village unvisited.
            state.objectives.Add("storyCanter",new(){1});
            state.objectives.TryAdd(CampaignSearch.Quest,new());
            state.conversations.Add("dialCanter1");
            session.CommitWorld();
            yield return SelectCanter(ZebraEncounter.Road);
            var road=CheckRoadParty();
            Require(CampaignProgress.Pending(session.World.campaign,ZebraEncounter.Road)==null,"Встреча запущена на входе.");
            var area=road.Objects.Single(p=>p.Source.Code=="dJCIuOyFRZU1LsQP");
            PlacePairPlayer(Approach(road,area,session.LocalActor));
            yield return Until(()=>runtime.Hud.Dialogue.Current==ZebraEncounter.Dialogue);
            Capture("road-first");
            Debug.Log("RoadHost PASS "+area.Id);
        }

        FactoryLevelRoot CheckRoadParty()
        {
            var session=runtime.Session;
            Require(WorldFactories.Find(session.World,"canter")==null &&
                WorldFactories.Find(session.World,ZebraEncounter.Village)==null,"Лишняя локация до конца встречи.");
            var root=FactoryContentSources.Require(session.World,ZebraEncounter.Road).GetComponent<FactoryLevelRoot>();
            var targets=root.Objects.Where(p=>p.Source.Type==CampaignCast.ZebraType).OrderBy(p=>p.Position.x).ToArray();
            Require(targets.Select(p=>p.Source.Params["tr"]).SequenceEqual(new[]{"4","1","5","2","3"}) &&
                targets[0].Source.Params["name"]==ZebraEncounter.Guide,"Неверный состав группы Аскари.");
            var scene=runtime.ActiveFactoryLighting;
            Require(scene && scene.GetComponent<FactoryLevelRoot>().Prepared.Level==ZebraEncounter.Road,
                "Нет активной сцены дороги.");
            var views=scene.GetComponentsInChildren<SpriteRenderer>(true);
            foreach(var target in targets)
            {
                var view=views.SingleOrDefault(v=>v.name==target.Id);
                Require(view && view.enabled && view.gameObject.activeInHierarchy && view.flipX &&
                    view.sprite==CampaignCast.Zebra(target).sprite,"Не показана зебра "+target.Id);
            }
            return root;
        }

        IEnumerator EnterRoadLate()
        {
            var session=runtime.Session;
            deadline=Time.unscaledTime+150;
            evidence.stage="road-late";
            yield return Until(()=>session.World?.campaign is {} state && CampaignProgress.Pending(state,ZebraEncounter.Road)==ZebraEncounter.Dialogue);
            Require(!runtime.Hud.Dialogue.IsOpen,"Разговор на дороге появился у участника в лагере.");
            yield return SelectCanter(ZebraEncounter.Road);
            yield return Until(()=>runtime.Hud.Dialogue.Current==ZebraEncounter.Dialogue);
            CheckRoadParty();
            Debug.Log("RoadLate PASS "+session.LocalActor.Position);
            // The common KCP probe now disconnects the guest without acknowledging this dialogue.
        }

        IEnumerator VisitVillage(bool host)
        {
            var session=runtime.Session;
            deadline=Time.unscaledTime+150;
            evidence.stage="road-reconnect";
            roadExperience=session.LocalActor.progression.experience;
            if(!host)
            {
                yield return Until(()=>runtime.Hud.Dialogue.Current==ZebraEncounter.Dialogue);
                CheckRoadParty();
                Capture("road-reconnected");
                yield return ReadPairLines(ZebraEncounter.Dialogue,"RoadRead");
            }
            evidence.stage="road-arrival";
            yield return Until(()=>session.LocalActor.level==ZebraEncounter.Village && !runtime.Hud.RoomPresentationPending &&
                session.World.actors.Count(a=>a.player && a.connected && a.level==ZebraEncounter.Village)==2);
            var visitors=session.World.actors.Where(a=>a.player && a.connected).ToArray();
            float spacing=Mathf.Abs(visitors[0].x-visitors[1].x);
            Require(spacing>=(Anatomy.Movement(visitors[0]).width+Anatomy.Movement(visitors[1]).width)*.5f &&
                CampaignProgress.Pending(session.World.campaign,ZebraEncounter.Road)==null,
                $"Наложение после перехода или зависшая встреча, {visitors[0].Position} и {visitors[1].Position}.");
            Debug.Log($"RoadArrival PASS {session.LocalActor.character} {visitors[0].Position} {visitors[1].Position}");
            if(!host)
            {
                yield return new WaitForSecondsRealtime(.5f);
                Capture("road-arrival");
                var village=FactoryContentSources.Require(session.World,ZebraEncounter.Village).GetComponent<FactoryLevelRoot>();
                evidence.stage="road-welcome";
                var guide=village.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out var npc) && npc==ZebraEncounter.Guide);
                PlacePairPlayer(Approach(village,guide,session.LocalActor));
                var panel=FactoryContentSources.Security(session.World,ZebraEncounter.Village).Panel(guide.Id);
                Require(panel?.Dialogue==ZebraEncounter.Welcome,"Не подключено знакомство с Аскари.");
                double seconds=panel.HoldSeconds(session.LocalActor);
                if(panel.RequiresHold)yield return new WaitForSecondsRealtime((float)seconds);
                session.RequestPanel(guide.Id,seconds);
                yield return ReadPairLines(ZebraEncounter.Welcome,"RoadWelcome");
                evidence.stage="road-velvet";
                var zone=village.Objects.Single(p=>p.Source.Code=="eR63VKk4AMDqqhch");
                PlacePairPlayer(Approach(village,zone,session.LocalActor));
                yield return Until(()=>runtime.Hud.Dialogue.Current=="dialVelvet1");
                Capture("road-velvet");
                yield return ReadPairLines("dialVelvet1","RoadVelvet");
            }
            evidence.stage="road-reward";
            yield return Until(()=>session.LocalActor.progression.experience>=roadExperience+10000 && !runtime.Hud.Dialogue.IsOpen);
            CheckRoadReward(session.World,session.LocalActor.id);
            Debug.Log($"RoadReward PASS {session.LocalActor.character} {roadExperience} -> {session.LocalActor.progression.experience}");
        }

        void CheckRoadReward(WorldState world,string actor)
        {
            var state=world.campaign;
            Require(state.Done(CampaignSearch.Quest,4) && state.completed.Count(q=>q==CampaignSearch.Quest)==1 &&
                new[]{ZebraEncounter.Dialogue,ZebraEncounter.Welcome,"dialVelvet1"}.All(d=>state.conversations.Count(x=>x==d)==1) &&
                world.Find(actor).progression.experience==roadExperience+10000,"Потеря или повтор награды за встречу с Вельвет.");
        }

        IEnumerator ResumeVillage()
        {
            evidence.stage="road-return";
            var session=runtime.Session;
            var actor=session.LocalActor;
            CheckRoadReward(session.Lobby.Startup.Selected.CreateLiveWorld(),actor.id);
            CheckRoadReward(session.ServerWorld,actor.id);
            var exit=session.Travel.Find("covert:entrance:hub-exit",ZebraEncounter.Village);
            PlacePairPlayer(exit.Bounds.center);
            if(exit.holdSeconds>0)yield return new WaitForSecondsRealtime((float)exit.holdSeconds);
            session.Travel.RequestVia(exit.id,exit.holdSeconds);
            yield return Until(()=>session.LocalActor.level=="hub" && !session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            yield return SelectCanter("canter");
            CheckRoadReward(session.ServerWorld,actor.id);
            Debug.Log("RoadTransfer PASS "+session.ServerWorld.worldId);
        }
    }
}
