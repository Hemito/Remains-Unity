using System.Collections;
using System.IO;
using System.Linq;
using Mirror;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        string boardingMode;
        string DeckSignal(string name)=>Path.Combine(Path.GetDirectoryName(runtime.Options.Report),"deck-"+name);

        IEnumerator BoardTogether(bool host)
        {
            // Campaign probes normally suspend movement and NPC simulation between commands.
            var saved=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            try{yield return FlyTogether(host);}
            finally{runtime.CommandSource=saved;}
        }

        IEnumerator FlyTogether(bool host)
        {
            evidence.stage="boarding-"+boardingMode;
            var session=runtime.Session;
            var panel=runtime.Hud.Dialogue;
            const string line=ThunderBoarding.Dialogue;
            const string level=ThunderBoarding.Level;
            int prior=session.LocalActor.lifecycleSequence;
            // Wait for the departure snapshot before changing the ship.
            if(host)File.WriteAllText(DeckSignal("ready"),evidence.worldId);
            yield return Until(()=>File.Exists(DeckSignal("ready")));
            evidence.stage="boarding-approach";
            yield return Until(()=>session.World?.Find(CampaignFinal.ShipId) is {} boss &&
                ThunderFlight.Of(boss) is {distance:<4500});
            var ship=session.World.Find(CampaignFinal.ShipId);
            if(boardingMode=="fire")
            {
                yield return FireTogether(host);
                if(flightDefeat)
                {
                    evidence.stage="flight-recovery";
                    yield return Until(()=>session.World.actors.Count(p=>p.player && p.level=="hub" && !p.down)==2 &&
                        !runtime.Hud.RoomPresentationPending);
                    VerifyFlightDefeat(session.World);
                    Require(session.LocalActor.lifecycleSequence==prior+1,"Повторный перенос после поражения.");
                    Debug.Log($"FlightRecovery PASS {session.LocalActor.id} hull={session.World.Find(CampaignFinal.ShipId).health}");
                    evidence.stage="flight-ending";
                    yield return Until(()=>panel.Defeat && panel.Defeat.Waiting);
                    Require(panel.Defeat.Story.text==Remains.Presentation.CampaignText.Read("gui:end_bad[0]/n[0]").Replace("@lp",session.LocalActor.character)
                        && !panel.Defeat.Story.text.Contains("@lp"),"После поражения показан другой финал.");
                    Capture("defeat");
                    yield return UiPointerProbe.Click(Rect(panel.Defeat.Continue));
                    yield return Until(()=>!panel.IsOpen);
                    Debug.Log($"FlightEnding PASS {session.LocalActor.id}");
                    if(host)yield return Until(()=>File.Exists(DeckSignal("defeat")));
                    else File.WriteAllText(DeckSignal("defeat"),session.World.worldId);
                    yield break;
                }
            }
            else if(ship.owner==session.LocalOwner && !ship.down)
            {
                ship.health=0;ship.down=true;ship.revision++;
                session.PublishActor(ship);
                Debug.Log($"BoardingDefeat simulated {ship.id} {ship.Position}");
            }
            evidence.stage="boarding-dialogue";
            yield return Until(()=>panel.Current==line && panel.PageIndex==0);
            Require(session.World.campaign.boarding?.phase==ThunderBoarding.Phase.Talking &&
                runtime.Geometry.Get(level).IsOpenSkyAt(session.LocalActor.Position),"Нет общей беседы в небе.");
            if(host)
            {
                yield return Until(()=>File.Exists(DeckSignal("reader")));
                yield return ReadPairLines(line,"BoardingRead");
            }
            else File.WriteAllText(DeckSignal("reader"),line);
            evidence.stage="boarding-pull";
            yield return Until(()=>session.World.campaign.boarding?.phase==ThunderBoarding.Phase.Pulling && !panel.IsOpen);
            Require(runtime.Hud.BlocksGameplayInput && session.LocalActor.lifecycleSequence==prior,
                "Управление или переход до окончания сцены.");
            var from=session.LocalActor.Position;
            var direction=(ThunderFlight.Center(session.World.Find(CampaignFinal.ShipId))-from).normalized;
            yield return Until(()=>Vector2.Dot(session.LocalActor.Position-from,direction)>.04f);
            Require(session.World.campaign.boarding?.phase==ThunderBoarding.Phase.Pulling &&
                session.LocalActor.lifecycleSequence==prior,"Пропущено притяжение к кораблю.");
            Debug.Log($"BoardingPull PASS {session.CharacterId} {from} -> {session.LocalActor.Position}");
            if(boardingMode=="transfer")yield break;
            yield return Until(()=>session.World.campaign.boarding==null &&
                session.World.actors.Count(p=>p.player && p.connected && OnDeck(session.World,p))==2);
            Require(session.LocalActor.lifecycleSequence==prior+1,"Повторная высадка пилота.");
            Debug.Log($"BoardingTogether PASS {session.CharacterId} {session.LocalActor.Position}");
            Capture("deck");
            if(host)yield return Until(()=>File.Exists(DeckSignal("both")));
            else File.WriteAllText(DeckSignal("both"),line);
        }

        bool OnDeck(WorldState world,ActorState pilot)=>pilot?.level==ThunderBoarding.Level &&
            !runtime.Geometry.Get(ThunderBoarding.Level).IsOpenSkyAt(pilot.Position) &&
            CampaignCheckpoints.Current(world.campaign,pilot.id,pilot.level)=="G4LVPTIIy6KLZwpQ";

        IEnumerator VerifyTransferredDeck()
        {
            var session=runtime.Session;
            var snapshot=session.Lobby.Startup.Selected.CreateLiveWorld();
            bool transfer=boardingMode=="transfer";
            Require((transfer?snapshot.campaign.boarding?.phase==ThunderBoarding.Phase.Pulling:
                snapshot.campaign.boarding==null) && snapshot.campaign.conversations.Count(d=>d==ThunderBoarding.Dialogue)==1,
                "В архив попал другой этап высадки.");
            evidence.stage="boarding-successor";
            yield return Until(()=>session.ServerWorld.campaign.boarding==null && OnDeck(session.ServerWorld,session.LocalActor));
            if(transfer)
            {
                string id="player:pony-one";
                Require(session.ServerWorld.Find(id) is {connected:false} old &&
                    runtime.Geometry.Get(ThunderBoarding.Level).IsOpenSkyAt(old.Position),
                    "Отключённый хозяин перемещён до возвращения.");
                File.WriteAllText(DeckSignal("successor"),snapshot.worldId);
                yield return Until(()=>session.ServerWorld.Find(id) is {connected:true} back && OnDeck(session.ServerWorld,back));
                yield return Until(()=>File.Exists(DeckSignal("returned")) && !session.ServerWorld.Find(id).connected);
            }
            Require(session.ServerWorld.actors.Count(p=>p.player && OnDeck(session.ServerWorld,p))==2 &&
                session.ServerWorld.campaign.conversations.Count(d=>d==ThunderBoarding.Dialogue)==1,
                "На палубе нет обоих пилотов или беседа повторилась.");
            Debug.Log($"BoardingSuccessor PASS {boardingMode} {snapshot.worldId}");
        }

        IEnumerator RetryFlight(bool formerHost)
        {
            deadline=Time.unscaledTime+120;
            var session=runtime.Session;
            evidence.stage="flight-rejoin";
            if(formerHost)
            {
                yield return Until(()=>File.Exists(DeckSignal("retry")));
                session.networkAddress="127.0.0.1";
                session.StartClient();
            }
            else File.WriteAllText(DeckSignal("retry"),evidence.worldId);
            yield return Until(()=>session.LocalActor?.level=="hub" && !runtime.Hud.RoomPresentationPending &&
                session.World.actors.Count(p=>p.player && p.connected && p.level=="hub")==2);
            Require(NetworkServer.active!=formerHost && session.World.worldId==evidence.worldId &&
                session.LocalActor.character==(formerHost?"pony-one":"pony-guest"),"При повторном вылете изменился мир или персонаж.");
            VerifyFlightDefeat(session.World);
            float hull=session.World.Find(CampaignFinal.ShipId).health;
            var hud=runtime.Hud;
            var actor=session.LocalActor;
            int sequence=actor.lifecycleSequence;
            const string level=ThunderBoarding.Level;
            File.WriteAllText(DeckSignal(formerHost?"first":"second"),actor.id);
            yield return Until(()=>File.Exists(DeckSignal(formerHost?"second":"first")));
            if(formerHost)yield return Until(()=>session.World.Find("player:pony-guest")?.level==level);
            evidence.stage="flight-map";
            var map=session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map);
            PlacePairPlayer(map.Arrival);
            yield return Until(()=>map.Rejection(session.LocalActor)==null);
            Require(!hud.Dialogue.IsOpen,"После смены хоста снова открылась сцена.");
            hud.WorldMap.Open(map);
            yield return Until(()=>hud.WorldMap.IsOpen);
            var button=hud.WorldMap.CampaignRect(level);
            Require(button.gameObject.activeInHierarchy,"После поражения на карте нет Тандерхеда.");
            yield return UiPointerProbe.Click(button);
            yield return Until(()=>hud.WorldMap.CanTravel);
            Capture("retry-map");
            yield return UiPointerProbe.Click(hud.WorldMap.TravelRect);
            evidence.stage="flight-return";
            yield return Until(()=>!session.Travel.Pending && !hud.RoomPresentationPending && session.LocalActor?.level==level);
            yield return Until(()=>session.World.actors.Count(p=>p.player && p.connected && p.level==level)==2);
            var pilots=session.World.actors.Where(p=>p.player).ToArray();
            Require(session.LocalActor.lifecycleSequence==sequence+1 &&
                session.World.Find(CampaignFinal.ShipId) is {down:false} ship && ship.health==hull &&
                session.World.campaign.boarding==null && !session.World.campaign.conversations.Contains(ThunderBoarding.Dialogue) &&
                pilots.All(p=>CampaignSuit.Active(p) && !p.down && runtime.Geometry.Get(level).IsOpenSkyAt(p.Position) &&
                    p.inventory.Where(item=>CampaignArmory.Issued(item.id)).Select(item=>item.definition).Distinct().Count()==5) &&
                Mathf.Abs(pilots[0].Position.y-pilots[1].Position.y)<.01f &&
                !InventorySource.BodyBounds(pilots[0]).Overlaps(InventorySource.BodyBounds(pilots[1])),
                "При вылете с карты изменился корабль, пропала броня или пилоты пересеклись.");
            Debug.Log($"FlightRetry PASS {session.LocalActor.id} hull={hull} position={session.LocalActor.Position}");
            if(formerHost)
            {
                yield return Until(()=>File.Exists(DeckSignal("flying")));
                session.StopClient();
                yield return Until(()=>!NetworkClient.active && session.LocalActor==null);
            }
            else
            {
                File.WriteAllText(DeckSignal("flying"),actor.id);
                yield return Until(()=>!session.ServerWorld.Find("player:pony-one").connected);
            }
        }

        IEnumerator ReturnToDeck()
        {
            var session=runtime.Session;
            evidence.stage="boarding-rejoin";
            deadline=Time.unscaledTime+90;
            yield return Until(()=>File.Exists(DeckSignal("successor")));
            session.networkAddress="127.0.0.1";
            session.StartClient();
            yield return Until(()=>session.LocalActor!=null && !runtime.Hud.RoomPresentationPending &&
                OnDeck(session.World,session.LocalActor));
            Require(!NetworkServer.active && session.World.worldId==evidence.worldId &&
                session.LocalActor.character=="pony-one" && session.LocalActor.equippedWeaponItem==departureWeapon &&
                session.World.actors.Count(p=>p.player && p.connected && OnDeck(session.World,p))==2,
                "Вернувшийся хозяин потерял вооружение, мир или напарника.");
            Debug.Log($"BoardingRejoin PASS {session.LocalActor.id} {session.LocalActor.Position}");
            Capture("rejoined");
            File.WriteAllText(DeckSignal("returned"),session.LocalActor.id);
            session.StopClient();
            yield return Until(()=>!NetworkClient.active && session.LocalActor==null);
        }
    }
}
