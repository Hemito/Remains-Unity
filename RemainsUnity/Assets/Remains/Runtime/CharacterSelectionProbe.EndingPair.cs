using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Presentation;
using Remains.Domain;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool goodPairEnding;

        void CheckReputation(CampaignState state)
        {
            var catalog=CampaignCatalog.Load();
            int awarded=state.completed.Sum(id=>catalog.quests[id].reputation);
            Require(awarded==(goodPairEnding?70:0) && state.reputation==awarded,
                $"Репутация {state.reputation}, сумма наград {awarded}, хорошая концовка {goodPairEnding}.");
        }

        const string GraveBook="item:blackbook";

        void VerifyEnding(WorldState world)
        {
            var state=world.campaign;
            CheckReputation(state);
            var players=world.actors.Where(p=>p.player).ToArray();
            Require(players.Length==2 && players.All(p=>p.level=="hub" &&
                InventoryJournal.Count(p,GraveOpening.Reward)==1 && !p.inventory.Any(i=>CampaignArmory.Issued(i.id))) &&
                players.Sum(p=>InventoryJournal.Count(p,GraveBook))==1 &&
                InventoryJournal.Count(players.Single(p=>p.character=="pony-guest"),GraveBook)==1 &&
                PiConversations.All.Where(t=>t.Level==GraveOpening.Level).All(t=>state.conversations.Count(x=>x==t.Dialogue)==1) &&
                !state.descending && state.completed.Count(q=>q==CampaignStorm.Battle)==1 &&
                !state.pending.ContainsKey(CampaignFinal.Reactor) && !state.pending.ContainsKey(GraveOpening.Level) &&
                new[]{"dialFB6","dialFB7","dialFB8",CampaignFinal.LastLine,GraveOpening.Dialogue,CampaignFinal.Ending}
                    .All(line=>state.conversations.Count(x=>x==line)==1),"Не сохранены оба участника, награда или финальные диалоги.");
        }

        IEnumerator FinishTogether(bool host)
        {
            deadline=Time.unscaledTime+365;
            var session=runtime.Session;
            var hud=runtime.Hud;
            var panel=hud.Dialogue;
            const string reactor=CampaignFinal.Reactor,grave=GraveOpening.Level;
            void CheckLanding(string level)
            {
                var players=session.World.actors.Where(p=>p.player && p.level==level).ToArray();
                Require(players.Length==2 && !InventorySource.BodyBounds(players[0]).Overlaps(InventorySource.BodyBounds(players[1])),
                    "Участники пересеклись в "+level);
                Debug.Log($"EndingLanding PASS {level} {players[0].Position} {players[1].Position}");
            }
            bool Together(string level)=>!hud.RoomPresentationPending &&
                session.World.actors.Count(p=>p.player && p.level==level && p.connected)==2;
            void MoveTo(string level,string marker)
            {
                var root=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
                var point=root.Objects.First(p=>p.Source.Params.TryGetValue("scr",out string id) && id==marker);
                PlacePairPlayer(Approach(root,point,session.LocalActor));
            }
            float? initialDose=null;
            double? initialTime=null;
            IEnumerator Read(string line,bool reader,int clips=0)
            {
                evidence.stage="ending-"+line;
                yield return Until(()=>panel.Current==line && panel.FallClipsPlayed>=clips);
                Require(panel.PageIndex==0,"Пропущено начало "+line);
                // Only the first three clips pause the reactor. The fourth ends on the grave map.
                if(clips is >0 and <4)
                {
                    Require(session.LocalActor.level==reactor,"Переход до конца падения "+line);
                    float dose=session.LocalActor.radiation;
                    initialDose??=dose;
                    Require(session.Pause.IsPaused(reactor) && dose==initialDose,"Облучение во время падения "+line);
                    if(host)
                    {
                        double clock=session.LevelTime.ReadServer(reactor);
                        initialTime??=clock;
                        Require(clock==initialTime,"Часы реактора продолжают идти под роликом "+line);
                    }
                    Debug.Log($"EndingPause PASS {line} dose={dose} time={initialTime}");
                }
                Debug.Log($"EndingPage PASS {line} clips={panel.FallClipsPlayed}");
                if(reader)
                {
                    yield return Until(()=>File.Exists(DeckSignal(line)));
                    yield return ReadPairLines(line,"EndingRead");
                }
                else
                {
                    File.WriteAllText(DeckSignal(line),line);
                    yield return Until(()=>session.World.campaign.conversations.Contains(line));
                }
            }

            // Teleport past the garrison and simulate the reactor loss. Both players
            // use the actual door. From lp_fall onward no travel command is issued.
            evidence.stage="ending-deck";
            var button=session.World.mechanismButtons.Single(b=>b.id==CampaignFinal.Control);
            if(host)
            {
                PlacePairPlayer(CampaignGunneryProbe.Deck(button.x).Last());
                yield return null;
                Require(session.Mechanisms.RequestActivation(button.id),"Отказ пульта палубы");
            }
            yield return Until(()=>button.doors.All(key=>session.World.FindDoor(key)?.Blocks==false));
            evidence.stage="ending-door";
            var door=session.Travel.Find("thunder:onward","thunder");
            PlacePairPlayer(door.Arrival);
            yield return new WaitForSecondsRealtime(.25f+(float)door.holdSeconds);
            session.Travel.RequestVia(door.id,door.holdSeconds);
            yield return Until(()=>!session.Travel.Pending);
            Require(session.LocalActor.level==reactor,"Отказ двери реактора для "+session.CharacterId);
            yield return Until(()=>Together(reactor));
            evidence.stage="ending-core";
            var core=session.World.Find(CampaignFinal.CoreId);
            if(core.owner==session.LocalOwner && !core.down)
            {
                core.health=0;core.down=true;core.revision++;
                session.PublishActor(core);
                Debug.Log("ReactorDefeat simulated "+core.id);
            }
            yield return Read("dialFB6",host);
            int lifecycle=session.LocalActor.lifecycleSequence;
            if(host)MoveTo(reactor,"lp_fall");
            yield return Read("dialFB7",!host,1);
            yield return Read("dialFB8",host,2);
            yield return Read(CampaignFinal.LastLine,!host,3);
            evidence.stage="ending-arrival";
            yield return Until(()=>Together(grave) && panel.FallClipsPlayed==4);
            Require(session.LocalActor.lifecycleSequence==lifecycle+1 && !CampaignSuit.Active(session.LocalActor) &&
                !session.LocalActor.inventory.Any(i=>CampaignArmory.Issued(i.id)),"Ошибка перехода в эпилог");
            Debug.Log($"EndingArrival PASS {session.CharacterId} clips={panel.FallClipsPlayed}");
            CheckLanding(grave);
            var root=FactoryContentSources.Require(session.World,grave).GetComponent<FactoryLevelRoot>();
            var route=new ResidentRoute(this,grave,"Grave",(line,reader)=>Read(line,reader,4));
            var previous=runtime.CommandSource;
            runtime.CommandSource=route.Command;
            try
            {
                if(host)
                {
                    yield return Until(()=>File.Exists(DeckSignal("grave")));
                    var opening=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out string id) && id=="vse");
                    yield return route.WalkUntil("vse",CampaignAreas.AreaBounds(opening).center.x,()=>panel.Current==GraveOpening.Dialogue);
                }
                else File.WriteAllText(DeckSignal("grave"),grave);
                yield return Read(GraveOpening.Dialogue,host,4);
                yield return Until(()=>!hud.BlocksGameplayInput && InventoryJournal.Count(session.LocalActor,GraveOpening.Reward)==1);
                Require(InventoryJournal.Count(session.LocalActor,GraveBook)==0,"Книга уже есть до беседы с профессором.");

                // From the central gathering the guest walks west, the host east.
                yield return route.Visit("sc4",!host);
                yield return Until(()=>InventoryJournal.Count(session.LocalActor,GraveBook)==(host?0:1));
                yield return route.Visit("velvet_end",!host);
                yield return route.Visit("sc2",!host);
                yield return route.Visit("sc1",!host);
                yield return route.Visit("sc3",!host);
                yield return route.Visit("calam_end",host);
                yield return route.Visit("steel_end",host);
                yield return route.Visit("askari_end",host);
                yield return route.Visit("observer_end",host);
                Debug.Log($"GraveVisit PASS player={session.LocalActor.character} book={InventoryJournal.Count(session.LocalActor,GraveBook)}");
                evidence.stage="ending-screen";
                CheckReputation(session.World.campaign);
                if(!host)
                {
                    var zones=root.Objects.Where(CampaignAreas.EndingMusicZone).OrderBy(p=>p.Position.x).ToArray();
                    Require(zones.Length==2,"Зоны выхода с кладбища");
                    var gate=zones[goodPairEnding?1:0];
                    var exit=root.Objects.Single(p=>p.Room==gate.Room &&
                        p.Source.Params.TryGetValue("scr",out string id) && id=="endgame");
                    yield return route.WalkUntil("music",CampaignAreas.AreaBounds(gate).center.x,
                        ()=>FactoryContentSources.InEndingMusicZone(session.World,session.LocalActor));
                    yield return route.WalkUntil("endgame",CampaignAreas.AreaBounds(exit).center.x,()=>panel.Ending && panel.Ending.Waiting);
                }
            }
            finally{runtime.CommandSource=previous;}
            yield return Until(()=>panel.Ending && panel.Ending.Waiting);
            string track=goodPairEnding?"music_fall_2":"music_end";
            Require(runtime.Music.CurrentTrack==track,"Музыка эпилога "+runtime.Music.CurrentTrack+", ожидалась "+track);
            Debug.Log($"EndingVariant PASS rep={session.World.campaign.reputation} track={track}");
            string key=goodPairEnding?"gui:end_good[0]/n[0]":"gui:end_norm[0]/n[0]";
            Require(panel.Ending.Story.text==CampaignText.Read(key).Replace("@lp",session.LocalActor.character),
                "Эпилог другого персонажа");
            Capture("epilogue");
            yield return UiPointerProbe.Click(Rect(panel.Ending.Continue));
            yield return Read(CampaignFinal.Ending,!host);
            evidence.stage="ending-hub";
            yield return Until(()=>Together("hub") && !panel.IsOpen);
            Require(session.LocalActor.lifecycleSequence==lifecycle+2,"Повторный перенос в лагерь");
            CheckLanding("hub");
            VerifyEnding(session.World);
            Debug.Log($"EndingPair PASS {session.CharacterId} {key}");
            if(host)yield return Until(()=>File.Exists(DeckSignal("hub")));
            else File.WriteAllText(DeckSignal("hub"),session.World.worldId);
        }
    }
}
