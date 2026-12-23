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
        const string LiftLevel="nio";
        bool LiftPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".lift-pair");

        static MechanismButtonState LiftButton(WorldState world,string action)=>
            world.mechanismButtons.Single(b=>b.level==LiftLevel && b.trial?.action==action);

        static bool LiftStopped(WorldState world)=>LiftButton(world,"liftOn") is {pressed:false,revision:2} &&
            LiftButton(world,"liftOff") is {pressed:true,revision:1};

        const string ResearchHatch="nio:5,0:wdLAWd18MBQPtMIx";
        static bool HatchReleased(WorldState world)=>
            world.FindDoor(ResearchHatch) is {open:true,CanInteract:true,revision:1};

        IEnumerator HostLiftPair()
        {
            evidence.stage="lift-host-access";
            deadline=Time.unscaledTime+100;
            var session=runtime.Session;
            var world=session.ServerWorld;
            yield return Until(()=>session.ServerPlayers.Any(p=>p.connected && p.level==LiftLevel));
            Require(ResearchVisited(world),"Сервер не сохранил оба разговора на заводе.");
            Require(PlantAttempts(world),"На сервере потеряны попытки пополнения запасов завода.");
            evidence.stage="lift-host-pause";
            yield return Until(()=>session.Pause.IsServerPaused(LiftLevel) && LiftStopped(world));
            Require(HatchReleased(world),"Сервер не открыл люк по сигналу гостя.");
            var stop=LiftButton(world,"liftOff");
            Require(stop.trial.until>session.LevelTime.ReadServer(LiftLevel),"Кнопка уже отпущена до паузы.");
            Debug.Log($"LiftHostPair PASS {stop.id}, сброс в {stop.trial.until:F3}.");
        }

        bool LiftRunning()=>runtime.Geometry.Get(LiftLevel).lifts.Single(
            x=>x.SwitchId==LiftButton(runtime.Session.World,"liftOn").id).Active;

        static bool ResearchVisited(WorldState world)=>world.campaign.Done("storyMain",2) &&
            world.campaign.conversations.Contains("plantNextLevel") && world.campaign.conversations.Contains("plantNio") &&
            WorldFactories.Find(world,LiftLevel)!=null;

        static bool PlantAttempts(WorldState world)=>world.campaign.vendorRefills==0 &&
            world.campaign.plantSupplyAttempts is {Count:2} visits &&
            visits[1]==WorldFactories.ResearchExit(visits[0]);

        IEnumerator VisitResearch()
        {
            var session=runtime.Session;
            IEnumerator Cross(TravelPoint point)
            {
                evidence.stage="lift-enter-"+point.destination;
                PlacePairPlayer(point.kind==TravelPointKind.Exit?point.Bounds.center:point.Arrival);
                yield return new WaitForSecondsRealtime(.4f);
                Require(point.Interactable(session.World,session.LocalActor,null),"Недоступен переход "+point.id);
                session.Travel.RequestVia(point.id);
                yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
                Require(session.LocalActor?.level==point.destination,"Отклонён переход "+point.id+" из "+session.LocalActor?.level);
                Debug.Log($"ResearchPair переход {point.id} в {point.destination}");
            }
            IEnumerator ReadZone(string marker,string dialogue)
            {
                evidence.stage="lift-"+dialogue;
                var room=FactoryContentSources.Require(session.World,session.LocalActor.level).GetComponent<FactoryLevelRoot>();
                var zone=room.Objects.Single(p=>p.Source.Id==marker ||
                    p.Source.Params.TryGetValue("scr",out var key) && key==marker);
                PlacePairPlayer(Approach(room,zone,session.LocalActor));
                yield return ReadPairLines(dialogue,"ResearchDialogue");
            }
            IEnumerator SupplyZone(string code)
            {
                string level=session.LocalActor.level;
                evidence.stage="lift-supply-"+code;
                var room=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
                var zone=room.Objects.Single(p=>p.Source.Code==code);
                PlacePairPlayer(Approach(room,zone,session.LocalActor));
                yield return Until(()=>session.World.campaign.plantSupplyAttempts?.Contains(level)==true);
                Require(session.World.campaign.vendorRefills==0,"Бесплатное снабжение без боя в "+level);
            }
            var map=session.Travel.Find("original:hub:worldMap","hub");
            yield return Cross(map);
            var first=session.Travel.Points("factory:0").First(p=>WorldFactories.IsPlantExit(p.destination) && p.Available(session.World));
            yield return Cross(first);
            yield return ReadZone("plantStory1","plantNextLevel");
            yield return SupplyZone("bifwMI5678tzNde");
            var later=session.Travel.Points(first.destination).Single(p=>p.destination==WorldFactories.ResearchExit(first.destination));
            Require(first.Available(session.World) && !TravelRules.RegionOnMap(session.World,map,LiftLevel),"Неверный вход после планов.");
            yield return Cross(later);
            yield return SupplyZone("hjklMIi40h2tzNde");
            yield return ReadZone("trig_plantNio","plantNio");
            evidence.stage="lift-advice";
            var root=FactoryContentSources.Require(session.World,later.destination).GetComponent<FactoryLevelRoot>();
            var advice=FactoryContentSources.LevelAdvice(session.World,session.LocalActor);
            PlacePairPlayer(Approach(root,advice.Marker,session.LocalActor));
            var panel=runtime.Hud.Dialogue;
            yield return Until(()=>panel.AdviceDestination==LiftLevel && panel.Continue.interactable);
            yield return UiPointerProbe.Click(Rect(panel.Continue));
            yield return Until(()=>!panel.IsOpen);
            yield return Cross(session.Travel.Points(later.destination).Single(p=>p.destination==LiftLevel));
            Require(ResearchVisited(session.World) && TravelRules.RegionOnMap(session.World,map,LiftLevel),"Не открыт повторный вход в отдел.");
            Debug.Log("ResearchPair PASS "+later.destination);
        }

        IEnumerator GuestLiftPair()
        {
            deadline=Time.unscaledTime+100;
            evidence.stage="lift-map";
            var session=runtime.Session;
            yield return VisitResearch();
            evidence.stage="lift-hatch";
            Require(session.World.FindDoor(ResearchHatch) is {switchLocked:true,Blocks:true,revision:0},
                "До сигнала гостя люк должен быть заперт.");
            var control=session.World.mechanismButtons.Single(b=>b.level==LiftLevel && b.doors.Contains(ResearchHatch));
            PlacePairPlayer(new Vector2(control.x-1.2f,control.y-.82f));
            Require(session.Mechanisms.RequestActivation(control.id),"Не отправлена команда "+control.id);
            yield return Until(()=>!session.Mechanisms.Pending && HatchReleased(session.World));
            Require(!LiftRunning(),"В исходном состоянии подъёмник уже включён.");
            foreach(var action in new[]{"liftOn","liftOff"})
            {
                evidence.stage="lift-request-"+action;
                var button=LiftButton(session.World,action);
                PlacePairPlayer(new Vector2(button.x,button.y-.5f));
                Require(session.Mechanisms.RequestActivation(button.id),"Не отправлена команда "+button.id);
                yield return Until(()=>!session.Mechanisms.Pending && LiftButton(session.World,action).pressed);
                Require(LiftRunning()==(action=="liftOn"),"Расхождение состояния и физики подъёмника "+action);
            }
            session.Pause.SetManual(true);
            yield return Until(()=>session.Pause.IsPaused(LiftLevel));
            Require(LiftStopped(session.World),"Не зафиксирована остановка подъёмника на стороне гостя.");
            Debug.Log("LiftGuestPair PASS — подъёмник включён и остановлен по командам гостя.");
        }

        IEnumerator VerifyRestoredLift()
        {
            evidence.stage="lift-restored";
            var session=runtime.Session;
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld();
            Require(HatchReleased(saved) && HatchReleased(session.ServerWorld) && HatchReleased(session.World),
                "При передаче мира потерян сигнал открытия люка.");
            Debug.Log("HatchRestorePair PASS "+ResearchHatch);
            Require(PlantAttempts(saved) && PlantAttempts(session.ServerWorld) && PlantAttempts(session.World),
                "При передаче мира потеряны попытки пополнения запасов завода.");
            Debug.Log("PlantSupplyPair PASS — обе попытки без боя сохранены после смены хозяина.");
            var stop=LiftButton(saved,"liftOff");
            double remaining=stop.trial.until-saved.levelTimes.Single(t=>t.level==LiftLevel).elapsedSeconds;
            Require(ResearchVisited(saved) && ResearchVisited(session.World) && LiftStopped(saved) && remaining>0 && remaining<=stop.trial.duration+.0001 &&
                session.LocalActor.level==LiftLevel && !LiftRunning(),"После передачи потеряна остановка или остаток времени "+remaining);
            yield return Until(()=>!LiftButton(session.ServerWorld,"liftOff").pressed && !LiftButton(session.World,"liftOff").pressed);
            var released=LiftButton(session.ServerWorld,"liftOff");
            Require(released.revision==2 && released.trial.until==0 && !LiftRunning() &&
                session.LevelTime.ReadServer(LiftLevel)>=stop.trial.until,"Кнопка сброшена раньше срока, повторно или включила подъёмник.");
            Debug.Log($"LiftRestorePair PASS {stop.id}, оставалось {remaining:F3} с, кнопка отпущена один раз.");
        }
    }
}
