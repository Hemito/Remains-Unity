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
        bool RegionPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".region-pair");
        string regionField,regionTerminal;

        IEnumerator CrossRegions(bool host)
        {
            deadline=Time.unscaledTime+190;
            var session=runtime.Session;
            evidence.stage="region-map";
            if(host)
            {
                var world=session.ServerWorld;
                Require(world.seed==104 && !world.campaign.objectives.ContainsKey("storyStable"),"Ожидался новый мир с seed 104.");
                // Skip the earlier chapters and unlock the first sewer only.
                world.campaign.objectives.Add("storyStable",new(){1});
                FactoryPreparation.CreateRegion(world,"sewer");
                session.CommitWorld();
            }
            yield return Until(()=>session.World.campaign.Done("storyStable",1) && WorldFactories.Find(session.World,"sewer")!=null);
            bool Together(string level)=>session.World.actors.Count(a=>a.player && a.connected && a.level==level)==2;
            IEnumerator Cross(string destination)
            {
                string source=session.LocalActor.level;
                var points=session.Travel.Points(source);
                var point=source=="hub"?points.Single(p=>p.kind==TravelPointKind.Map):
                    destination==null?points.First(p=>WorldFactories.IsExitRoom(p.destination)):
                    points.Single(p=>p.destination==destination && p.kind==TravelPointKind.Exit);
                destination??=point.destination;
                evidence.stage="region-"+destination;
                PlacePairPlayer(point.kind==TravelPointKind.Exit?point.Bounds.center:point.Arrival);
                Require(point.Rejection(session.LocalActor)==null,"Недоступен переход "+point.id);
                if(source=="hub")session.Travel.RequestRegion(point.id,destination);
                else session.Travel.RequestVia(point.id,point.holdSeconds);
                yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
                Require(session.LocalActor?.level==destination,$"Отклонён переход {point.id} из {source} в {destination}, сейчас {session.LocalActor?.level}");
                Debug.Log($"RegionPair переход {source} -> {destination}, точка {point.id}");
            }
            yield return Cross("sewer");
            yield return Cross(null);
            yield return Cross("sewer:stage:1");
            yield return Cross(null);
            yield return Cross("raiders");
            yield return Cross("stable");
            yield return Cross(null);
            yield return Cross("stable:stage:1");
            yield return Cross(null);
            string exit=session.LocalActor.level;
            evidence.stage="region-field-"+exit;
            var room=FactoryContentSources.Require(session.World,exit).GetComponent<FactoryLevelRoot>();
            var terminal=room.Objects.Single(FactorySecurity.DirectFieldTerminal);
            regionField=FactorySecurity.DirectField(room,terminal).Id;
            regionTerminal=terminal.Id;
            Require(session.World.FindDoor(regionField).Blocks && !FactorySecurity.Disabled(session.World,regionTerminal),
                "Поле изначально открыто "+regionField);
            PlacePairPlayer(Approach(room,terminal,session.LocalActor));
            yield return Until(()=>Together(exit));
            if(!host)
            {
                yield return new WaitForSecondsRealtime(.5f);
                session.RequestPanel(regionTerminal,0);
            }
            yield return Until(()=>session.World.FindDoor(regionField).open && FactorySecurity.Disabled(session.World,regionTerminal));
            evidence.stage="region-advice";
            var advice=FactoryContentSources.LevelAdvice(session.World,session.LocalActor);
            PlacePairPlayer(Approach(room,advice.Marker,session.LocalActor));
            var panel=runtime.Hud.Dialogue;
            yield return Until(()=>panel.AdviceDestination=="core" && panel.Continue.interactable);
            yield return UiPointerProbe.Click(Rect(panel.Continue));
            yield return Until(()=>!panel.IsOpen);
            yield return Cross("core");
            yield return Until(()=>Together("core"));
            CheckRegionWorld(session.World);
            Debug.Log($"RegionPair PASS {session.LocalActor.character} {regionField} {regionTerminal}");
        }

        void CheckRegionWorld(WorldState world)
        {
            foreach(string region in new[]{"sewer","sewer:stage:1","raiders","stable","stable:stage:1","core"})
                Require(world.factories.Count(entry=>entry.level==region)==1,"Нет единственной раскладки "+region);
            Require(world.campaign.Done("storyStable",2) && world.FindDoor(regionField)?.open==true &&
                FactorySecurity.Disabled(world,regionTerminal),"Потерян пульт, поле или задание "+regionTerminal);
        }

        void VerifyRegionTransfer()
        {
            var session=runtime.Session;
            CheckRegionWorld(session.Lobby.Startup.Selected.CreateLiveWorld());
            CheckRegionWorld(session.ServerWorld);
            Require(session.LocalActor.level=="core","Преемник вне центра Стойла.");
            Debug.Log($"RegionTransfer PASS {regionField} {regionTerminal}");
        }
    }
}
