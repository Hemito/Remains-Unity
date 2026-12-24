using System;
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
        const int CanterPlatformSeed=106;
        bool CanterPlatformProbe=>RegionPairProbe && File.Exists(runtime.Options.Report+".canter-platform");
        string drainsRoute,drainsStart,drainsStop;
        double drainsPhase;
        MovingPlatformState DrainsRoute(WorldState world)=>world.movingPlatforms.Single(p=>p.id==drainsRoute);
        MechanismButtonState DrainsButton(string id)=>runtime.Session.World.mechanismButtons.Single(b=>b.id==id);
        MovingPlatformSample DrainsSample()
        {
            Require(runtime.Platforms.TrySample(drainsRoute,out var sample),"Нет поверхности "+drainsRoute);
            return sample;
        }

        IEnumerator RepairDrains(string id)
        {
            var session=runtime.Session;
            var button=DrainsButton(id);
            PlacePairPlayer(new Vector2(button.x,button.y-.5f));
            var type=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition();
            var hold=new ButtonRepairProgress(session.Rules.ButtonRepair);
            var outcome=hold.Begin("mechanism:"+Guid.NewGuid().ToString("N"),session.LocalActor,button,
                button.RepairDuration(type.repairDurationSeconds),type.interactionRadius);
            double Clock()=>session.LevelTime.ReadLocal(button.level);
            double last=Clock();
            while(outcome.Outcome==ButtonRepairOutcome.InProgress)
            {
                Require(Time.unscaledTime<deadline,"Не закончен ремонт "+id);
                yield return null;
                double now=Clock();
                outcome=hold.Step(session.LocalActor,DrainsButton(id),true,session.Pause.IsPaused(button.level),Math.Max(0,now-last));
                last=now;
            }
            Require(outcome.Outcome==ButtonRepairOutcome.Completed && session.Mechanisms.RequestRepair(outcome.Candidate,outcome.ElapsedSeconds),
                $"Ремонт {id} прерван, {outcome.Outcome} {outcome.Reason}");
            yield return Until(()=>!session.Mechanisms.Pending);
            Debug.Log($"DrainsRepair PASS {id} held={outcome.ElapsedSeconds}");
        }

        IEnumerator PressDrains(string id,long revision)
        {
            var session=runtime.Session;
            var button=DrainsButton(id);
            PlacePairPlayer(new Vector2(button.x,button.y-.5f));
            var player=session.LocalActor;
            Require(session.Mechanisms.RequestActivation(id),
                $"Не отправлено нажатие {id}, игрок {player.id}, HP {player.health}, нокдаун {player.down}, пауза {session.Pause.IsPaused(player.level)}, ожидание {session.Mechanisms.Pending}.");
            yield return Until(()=>!session.Mechanisms.Pending && DrainsRoute(session.World).revision>=revision);
            Require(DrainsRoute(session.World).revision==revision,"Лишнее нажатие "+id);
        }

        IEnumerator CanterPlatformTogether(bool host,string level)
        {
            var session=runtime.Session;
            evidence.stage="drains-controls";
            var root=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
            var source=root.Objects.First(o=>o.Room.Template.Template=="remains:canter:stoki2" && o.Source.Code=="nfVdIexR7Ke3YmcK");
            drainsRoute=source.Id;
            string Control(string code)=>root.Objects.Single(o=>o.Room==source.Room && o.Source.Code==code).Id;
            drainsStart=Control("rCNEGWllFCzR7X4t");
            drainsStop=Control("r0R5zesNfZXl8KHF");
            var platform=DrainsRoute(session.World);
            Require(platform.repeating && platform.revision==0 && platform.segment==null &&
                platform.travelSeconds==6 && platform.waitSeconds==1 && platform.groupId=="d2" &&
                Mathf.Abs(Mathf.Abs(platform.End.x-platform.Start.x)-11.2f)<.001f,"Другой маршрут "+drainsRoute);
            foreach(string id in new[]{drainsStart,drainsStop})
            {
                var button=DrainsButton(id);
                Require(button.repairState==MechanismRepairStates.NeedsRepair && button.revision==0 &&
                    button.trial.platform.action=="pop" && button.trial.platform.targets.Single()==drainsRoute,
                    "Другой пульт "+id);
            }
            yield return ObservePairStep(host,"drains-loaded");
            for(int step=0;step<2;step++)
            {
                string id=step==0?drainsStart:drainsStop;
                evidence.stage="drains-repair-"+step;
                if(host==(step==1))yield return RepairDrains(id);
                yield return Until(()=>DrainsButton(id).revision>0);
                Require(DrainsButton(id) is {revision:1,pressed:false,repairState:MechanismRepairStates.Ready} &&
                    DrainsRoute(session.World).segment==null && (step==1 || DrainsButton(drainsStop).revision==0),
                    "Ремонт запустил платформу или изменил соседний пульт "+id);
                yield return ObservePairStep(host,"drains-repaired-"+step);
            }

            evidence.stage="drains-ride";
            var boarding=DrainsSample().SupportBounds;
            var input=runtime.CommandSource;
            try
            {
                if(!host)
                {
                    yield return PressDrains(drainsStart,1);
                    PlacePairPlayer(new Vector2(boarding.center.x,boarding.yMax));
                    runtime.CommandSource=()=>default;
                }
                yield return ObservePairStep(host,"drains-board");
                if(host)
                {
                    yield return Until(()=>DrainsSample().Moving && DrainsSample().Progress>=.4);
                    yield return PressDrains(drainsStop,2);
                }
                yield return Until(()=>DrainsRoute(session.World).segment?.pausedAt!=null && !DrainsSample().Moving);
                drainsPhase=DrainsSample().Progress;
                Require(drainsPhase>.3 && drainsPhase<.8,"Остановка вне середины пути "+drainsPhase);
                yield return new WaitForSecondsRealtime(.45f);
                CheckDrainsStop(session.World);
                var deck=DrainsSample().SupportBounds;
                Require(Math.Abs(DrainsSample().Progress-drainsPhase)<.0001,"После остановки изменилась фаза платформы.");
                if(!host)
                {
                    var player=session.LocalActor;
                    Require(Mathf.Abs(player.x-boarding.center.x)>3 && Mathf.Abs(player.x-deck.center.x)<.3f &&
                        Mathf.Abs(player.y-deck.yMax)<.1f,$"Потеря опоры {boarding} -> {deck}, игрок {player.Position}");
                    Debug.Log($"DrainsRide PASS from={boarding.center.x} to={player.x} surface={deck.center.x}");
                }
            }
            finally{runtime.CommandSource=input;}
            yield return ObservePairStep(host,"drains-stop");
            Debug.Log($"DrainsStop PASS {drainsRoute} phase={drainsPhase} start={drainsStart} stop={drainsStop}");
        }

        void CheckDrainsStop(WorldState world)
        {
            var route=DrainsRoute(world);
            var segment=route.segment;
            Require(route.revision==2 && segment?.pausedAt!=null &&
                Math.Abs((segment.pausedAt.Value-segment.startElapsedSeconds-route.waitSeconds)/route.travelSeconds-drainsPhase)<.0001,
                "Изменилась точка остановки "+route.id);
            foreach(string id in new[]{drainsStart,drainsStop})
                Require(world.mechanismButtons.Single(b=>b.id==id) is {revision:2,pressed:true,repairState:MechanismRepairStates.Ready},
                    "Потеря ремонта или нажатия "+id);
        }

        IEnumerator ResumeCanterPlatform()
        {
            var session=runtime.Session;
            evidence.stage="drains-resume";
            var saved=session.Lobby.Startup.Selected.CreateLiveWorld();
            CheckDrainsStop(saved);
            var rider=saved.Find(session.LocalActor.id);
            Require(rider is {health:>0,down:false} && rider.level==DrainsRoute(saved).level,
                $"В переданном мире гость не может управлять платформой, HP {rider?.health}, нокдаун {rider?.down}.");
            CheckDrainsStop(session.ServerWorld);
            yield return Until(()=>runtime.Platforms.TrySample(drainsRoute,out var sample) && Math.Abs(sample.Progress-drainsPhase)<.0001);
            Require(!DrainsSample().Moving,"Платформа поехала без команды после передачи.");
            yield return PressDrains(drainsStop,3);
            yield return Until(()=>DrainsSample().Moving);
            double resumed=DrainsSample().Progress;
            Require(resumed>=drainsPhase-.001 && resumed<drainsPhase+.2 && !DrainsButton(drainsStop).pressed &&
                DrainsButton(drainsStart).pressed,"Неверное продолжение маршрута "+resumed);
            yield return Until(()=>DrainsSample().Progress>.999 && !DrainsSample().Moving);
            yield return Until(()=>DrainsSample().Moving && DrainsSample().Progress<.8);
            Debug.Log($"DrainsResume PASS {drainsRoute} stopped={drainsPhase} resumed={resumed} return={DrainsSample().Progress}");
        }
    }
}
