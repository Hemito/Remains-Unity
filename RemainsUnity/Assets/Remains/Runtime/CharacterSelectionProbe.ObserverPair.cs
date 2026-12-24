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
        bool ObserverPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".observer-pair");
        const string VillageLevel=ObserverDeparture.Level;
        double observedStart;

        IEnumerator PrepareObserver(bool host)
        {
            deadline=Time.unscaledTime+150;
            evidence.stage="observer-map";
            var session=runtime.Session;
            if(host)
            {
                var world=session.ServerWorld;
                var state=world.campaign;
                // Start after helping the village. Neither conversation with the robot is staged.
                state.objectives.Add(CampaignAllies.Community,new(){1,2,3,4,5,6,7,8});
                state.completed.Add(CampaignAllies.Community);
                state.objectives.Add(CampaignEnclave.Home,new(){1,2});
                state.objectives.Add(CampaignEnclave.Quest,new());
                state.conversations.AddRange(new[]{ZebraEncounter.Dialogue,"dialVelvet1","dialHelpCovert3","dialHelpCovert4"});
                FactoryPreparation.CreateRegion(world,VillageLevel);
                session.CommitWorld();
            }
            yield return Until(()=>ObserverDeparture.Offered(session.World.campaign) && WorldFactories.Find(session.World,VillageLevel)!=null);
            var map=session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map);
            PlacePairPlayer(map.Arrival);
            session.Travel.RequestRegion(map.id,VillageLevel);
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            Require(session.LocalActor.level==VillageLevel,"Переход к Наблюдателю отклонён.");
            yield return Until(()=>session.World.actors.Count(a=>a.player && a.connected && a.level==VillageLevel)==2);
            var (root,point,view)=ObserverScene();
            Require(view.gameObject.activeInHierarchy && !view.flipX,"Наблюдатель отсутствует при первой встрече.");
            PlacePairPlayer(Approach(root,point,session.LocalActor)+(host?Vector2.zero:Vector2.left*6.4f));
            evidence.stage="observer-first";
            if(host)
            {
                var panel=FactoryContentSources.Security(session.World,VillageLevel).Panel(point.Id);
                Require(panel?.Dialogue==ObserverDeparture.First && !runtime.Hud.Dialogue.IsOpen,"Недоступна необязательная беседа.");
                double seconds=panel.HoldSeconds(session.LocalActor);
                if(panel.RequiresHold)yield return new WaitForSecondsRealtime((float)seconds);
                session.RequestPanel(point.Id,seconds);
            }
            yield return Until(()=>runtime.Hud.Dialogue.Current==ObserverDeparture.First);
        }

        (FactoryLevelRoot root,FactoryPlacedObject point,SpriteRenderer view) ObserverScene()
        {
            var root=FactoryContentSources.Require(runtime.Session.World,VillageLevel).GetComponent<FactoryLevelRoot>();
            var point=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out var id) && id==ObserverDeparture.Npc);
            var scene=runtime.ActiveFactoryLighting;
            Require(scene && scene.GetComponent<FactoryLevelRoot>().Prepared.Level==VillageLevel,"Не показан Ковертсайн.");
            var view=scene.GetComponentsInChildren<SpriteRenderer>(true).Single(v=>v.name==point.Id);
            return (root,point,view);
        }

        IEnumerator ObserveFlight(bool host,bool last)
        {
            var session=runtime.Session;
            var (root,_,view)=ObserverScene();
            var route=root.Observer;
            evidence.stage=last?"observer-depart":"observer-reconnect";
            yield return Until(()=>session.World.campaign.departure!=null && !runtime.Hud.Dialogue.IsOpen &&
                session.LevelTime.HasLocal(VillageLevel) && session.LevelTime.ReadLocal(VillageLevel)>=session.World.campaign.departure.started+.18);
            var flight=session.World.campaign.departure;
            observedStart=flight.started;
            Require(flight.reader==(last?session.World.actors.Single(a=>a.player && a.character=="pony-guest").id:null),
                "Перехвачено управление другого игрока.");
            float previous=route.Dock.x;
            for(int i=0;i<2;i++)
            {
                yield return new WaitForEndOfFrame();
                double now=session.LevelTime.ReadLocal(VillageLevel);
                Vector2 actual=view.transform.localPosition;
                Require(view.enabled && view.gameObject.activeInHierarchy && view.flipX && actual.x<previous && actual.x>route.Exit.x &&
                    Vector2.Distance(actual,route.Position(flight,now))<.08f && runtime.Hud.BlocksGameplayInput==(last && !host) &&
                    CampaignProgress.Pending(session.World.campaign,VillageLevel)==null,
                    $"Отлёт {last}, t={now-flight.started:F3}, позиция {actual}, ожидалась {route.Position(flight,now)}, ввод заблокирован {runtime.Hud.BlocksGameplayInput}.");
                previous=actual.x;
                if(i==0)
                {
                    Capture(last?"observer-last":"observer-first");
                    yield return new WaitForSecondsRealtime(.14f);
                }
            }
            Debug.Log($"ObserverFlight PASS last={last} {session.LocalActor.character} t={session.LevelTime.ReadLocal(VillageLevel)-flight.started:F3} x={previous:F2}");
        }

        IEnumerator MeetObserverAgain(bool host)
        {
            deadline=Time.unscaledTime+150;
            var session=runtime.Session;
            yield return ObserveFlight(host,false);
            var (root,_,view)=ObserverScene();
            evidence.stage="observer-return";
            yield return Until(()=>session.World.campaign.departure==null && !view.gameObject.activeSelf);
            Require(!ObserverDeparture.Offered(session.World.campaign) && !runtime.Hud.Dialogue.IsOpen,"Повтор первой беседы.");
            if(host)
            {
                yield return Until(()=>session.Handoff.Ready);
                // Only advance the unrelated chapter in the command centre.
                var state=session.ServerWorld.campaign;
                state.objectives[CampaignEnclave.Quest].AddRange(new[]{1,2,3});
                state.completed.Add(CampaignEnclave.Quest);
                state.conversations.Add("dialEncl4");
                state.objectives[CampaignEnclave.Home].Add(3);
                session.CommitWorld();
            }
            else yield return ConsentToHandoff();
            yield return Until(()=>view.gameObject.activeInHierarchy && runtime.Hud.Dialogue.Current=="dialEncl6");
            Require(!view.flipX && Mathf.Abs(view.transform.localPosition.x-root.Observer.Dock.x)<.01f,"Наблюдатель не вернулся.");
            if(!host)
            {
                yield return ReadPairLines("dialEncl6","ObserverReturn");
                evidence.stage="observer-velvet";
                yield return ReadPairLines("dialVelvet5","ObserverVelvet");
            }
            evidence.stage="observer-last";
            yield return Until(()=>runtime.Hud.Dialogue.Current==ObserverDeparture.Last);
            if(!host)yield return ReadPairLines(ObserverDeparture.Last,"ObserverLast");
            yield return ObserveFlight(host,true);
        }

        IEnumerator FinishObserver()
        {
            var session=runtime.Session;
            evidence.stage="observer-transfer";
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld();
            var flight=saved.campaign.departure;
            double elapsed=saved.levelTimes.Single(t=>t.level==VillageLevel).elapsedSeconds-observedStart;
            var (root,_,view)=ObserverScene();
            Require(flight!=null && flight.reader==session.LocalActor.id && flight.started==observedStart &&
                elapsed>0 && elapsed<root.Observer.Duration && session.ServerWorld.campaign.departure?.started==observedStart,
                $"Передан другой отлёт, прошло {elapsed:F3} с.");
            yield return Until(()=>!view.gameObject.activeSelf && runtime.Hud.Dialogue.Current==ObserverDeparture.Epilogue);
            double finished=session.LevelTime.ReadServer(VillageLevel)-observedStart;
            Require(finished>=root.Observer.Duration && finished<root.Observer.Duration+.5,
                $"Отлёт завершён через {finished:F3} с вместо {root.Observer.Duration:F3}.");
            yield return ReadPairLines(ObserverDeparture.Epilogue,"ObserverEpilogue");
            yield return Until(()=>!runtime.Hud.Dialogue.IsOpen);
            var state=session.ServerWorld.campaign;
            Require(state.departure==null && !runtime.Hud.BlocksGameplayInput && !ObserverDeparture.Visible(state) &&
                state.Done(CampaignEnclave.Home,5) && new[]{ObserverDeparture.First,"dialEncl6","dialVelvet5",ObserverDeparture.Last,ObserverDeparture.Epilogue}
                    .All(line=>state.conversations.Count(d=>d==line)==1),"Не завершена встреча после передачи.");
            Debug.Log($"ObserverTransfer PASS elapsed={elapsed:F3} finished={finished:F3}");
        }
    }
}
