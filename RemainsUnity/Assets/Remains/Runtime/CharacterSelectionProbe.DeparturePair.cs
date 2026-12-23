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
        bool DeparturePairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".departure");
        string departureLine,departureWeapon;

        IEnumerator DepartTogether(bool host)
        {
            deadline=Time.unscaledTime+160;
            var session=runtime.Session;
            var hud=runtime.Hud;
            var panel=hud.Dialogue;
            string report=runtime.Options.Report;
            string source=File.ReadAllText(report+".departure").Trim();
            var (line,marker)=source switch
            {
                "src"=>(CampaignRoute.MilitaryDeparture,"steel"),
                "post"=>(CampaignRoute.EnclaveDeparture,"postStory3"),
                "pis"=>(CampaignRoute.Flight,"calam6"),
                _=>throw new System.InvalidOperationException("Неизвестный пункт отправления "+source)
            };
            if(line==CampaignRoute.Flight && File.Exists(report+".boarding"))
            {
                boardingMode=File.ReadAllText(report+".boarding").Trim();
                goodPairEnding=File.Exists(report+".good");
                Require(!goodPairEnding || (boardingMode=="finale" && Application.isBatchMode),
                    "Проверка репутации требует фонового парного эпилога.");
                Require(boardingMode is "transfer" or "together" or "fire" or "finale","Неизвестный режим высадки "+boardingMode);
            }
            departureLine=line;
            string target=CampaignRoute.Departure(line);
            evidence.stage="departure-consent-"+source;
            if(host)
            {
                yield return Until(()=>session.Handoff.Ready);
                var world=session.ServerWorld;
                var state=world.campaign;
                Require(world.seed==104 && WorldFactories.Find(world,target)==null,"Ожидался новый мир 104 до "+target);
                // Skip earlier chapters. Leave the meeting and the entire destination to the game.
                switch(line)
                {
                    case CampaignRoute.MilitaryDeparture:
                        state.objectives.Add("storyRanger",new(){1,8});
                        state.conversations.AddRange(new[]{"dialCanter5","dialRanger1","vendor_armor_quest3"});
                        break;
                    case CampaignRoute.EnclaveDeparture:
                        state.objectives.Add(CampaignEnclave.Quest,new());
                        state.conversations.Add(EnclavePostState.Dialogue);
                        break;
                    case CampaignRoute.Flight:
                        if(boardingMode=="fire")
                        {
                            foreach(var pilot in world.actors.Where(p=>p.player && p.connected))
                            {
                                // The pair skips the chapters that normally fund these skills.
                                pilot.progression.AwardExperience(600000);
                                pilot.revision++;
                                WorldChanges.Mark(world,pilot);
                            }
                        }
                        if(goodPairEnding)
                        {
                            ReputationProbe.Earn(state,false);
                            Debug.Log($"EndingOrders PASS rep={state.reputation} quests={string.Join(",",state.completed)}");
                        }
                        if(boardingMode=="finale")state.conversations.Add("dialEncl4");
                        state.objectives.Add(CampaignStorm.Battle,new(){1,2});
                        state.conversations.AddRange(new[]{"alicornArmor","dialFB1","dialFB2"});
                        break;
                }
                FactoryPreparation.CreateRegion(world,source);
                session.CommitWorld();
            }
            else yield return ConsentToHandoff();

            evidence.stage="departure-map-"+source;
            yield return Until(()=>WorldFactories.Find(session.World,source)!=null);
            var map=session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map);
            PlacePairPlayer(map.Arrival);
            session.Travel.RequestRegion(map.id,source);
            yield return Until(()=>!session.Travel.Pending && !hud.RoomPresentationPending);
            Require(session.LocalActor?.level==source,$"Не состоялась поездка в {source}, уровень {session.LocalActor?.level}.");
            bool Together(string level)=>session.World.actors.Count(a=>a.player && a.connected && a.level==level)==2;
            yield return Until(()=>Together(source));
            if(line==CampaignRoute.Flight)
            {
                evidence.stage="departure-gun";
                if(boardingMode=="fire")
                {
                    yield return Until(()=>session.LocalActor.progression.skillPoints>=34);
                    session.RequestSkillAllocation(new[]{
                        new SkillAllocation{id="smallguns",expected=0,amount=20},
                        new SkillAllocation{id="medic",expected=0,amount=14}});
                    yield return Until(()=>session.LocalActor.progression.SkillPointsIn("smallguns")==20 &&
                        session.LocalActor.progression.SkillPointsIn("medic")==14);
                }
                departureWeapon=session.LocalActor.inventory.Single(i=>CampaignArmory.Issued(i.id) &&
                    i.definition==OriginalWeaponIds.Runtime("a_fire",0)).id;
                hud.EquipWeaponItem(departureWeapon);
                yield return Until(()=>session.LocalActor.equippedWeaponItem==departureWeapon);
            }
            var actor=session.LocalActor;
            var prior=actor.lifecycleSequence;
            evidence.stage="departure-approach-"+source;
            if(!host)
            {
                var root=FactoryContentSources.Require(session.World,source).GetComponent<FactoryLevelRoot>();
                var point=root.Objects.Single(p=>p.Source.Params.TryGetValue(source=="post"?"scr":"npc",out var id) && id==marker);
                PlacePairPlayer(Approach(root,point,actor));
                Debug.Log($"Departure approach {point.Id} {actor.Position}");
            }
            IEnumerator Briefing(string topic)
            {
                evidence.stage="departure-briefing-"+topic;
                if(host)
                {
                    yield return Until(()=>panel.Current==topic && panel.PageIndex==0);
                    Debug.Log($"BriefingWaiting PASS {topic} page={panel.PageIndex}");
                    File.WriteAllText(report+".briefing",topic);
                    yield return Until(()=>session.World.campaign.conversations.Contains(topic) && panel.Current!=topic);
                }
                else
                {
                    string ready=Path.Combine(Path.GetDirectoryName(report),"host.json.briefing");
                    yield return Until(()=>File.Exists(ready));
                    yield return ReadPairLines(topic,"DepartureBriefing");
                }
            }
            if(line==CampaignRoute.Flight)yield return Briefing("dialFB3");
            evidence.stage="departure-first-page-"+line;
            yield return Until(()=>panel.Current==line && panel.PageIndex==0 && panel.Continue.interactable);
            Require(WorldFactories.Find(session.World,target)==null && CampaignRoute.CanDepart(session.World.campaign,source,line),
                "Преждевременное открытие "+target);
            // The other reader must still have page one on screen when the first one finishes.
            bool reader=source=="post"?!host:host;
            if(reader)
            {
                evidence.stage="departure-read-"+line;
                string other=Path.Combine(Path.GetDirectoryName(report),host?"guest.json.reading":"host.json.reading");
                yield return Until(()=>File.Exists(other));
                yield return ReadPairLines(line,"DepartureRead");
            }
            else
            {
                Debug.Log($"DepartureWaiting PASS {line} page={panel.PageIndex}");
                File.WriteAllText(report+".reading",line);
            }
            evidence.stage="departure-arrival-"+source;
            yield return Until(()=>Together(target) && !hud.RoomPresentationPending && panel.Current!=line);
            Require(session.LocalActor.lifecycleSequence==prior+1 &&
                session.World.campaign.conversations.Count(x=>x==line)==1 && !session.World.campaign.pending.ContainsKey(source),
                "Повтор или потеря перехода "+line);
            VerifyDeparture(session.World);
            Debug.Log($"DeparturePair PASS {source} {target} {line} {session.LocalActor.character} {session.LocalActor.Position}");
            if(line==CampaignRoute.MilitaryDeparture)yield return Briefing("dialRanger2");
            if(!host)File.WriteAllText(report+".arrived",line);
            else
            {
                string ready=Path.Combine(Path.GetDirectoryName(report),"guest.json.arrived");
                yield return Until(()=>File.Exists(ready));
            }
        }

        void VerifyDeparture(WorldState world,bool afterBattle=false)
        {
            var state=world.campaign;
            var target=CampaignRoute.Departure(departureLine);
            var players=world.actors.Where(p=>p.player).ToArray();
            Require(players.Length==2 && players.All(p=>p.level==target) &&
                state.conversations.Count(x=>x==departureLine)==1 &&
                world.factories.Count(entry=>entry.level==target)==1,"Потеря группы, диалога или уровня "+target);
            if(departureLine==CampaignRoute.EnclaveDeparture)
                Require(state.objectives[CampaignEnclave.Quest].SequenceEqual(new[]{1}),"Неверный этап Анклава.");
            if(departureLine==CampaignRoute.Flight)
                Require((afterBattle?world.Find(CampaignFinal.ShipId) is {health:0,down:true}:
                    world.Find(CampaignFinal.ShipId) is {health:200000}) &&
                    players.All(p=>CampaignSuit.Active(p) && p.inventory.Count(i=>CampaignArmory.Issued(i.id))==5) &&
                    players.Single(p=>p.character==runtime.Session.LocalActor.character).equippedWeaponItem==departureWeapon,
                    "Потеря оружия, брони или цели после вылета.");
        }

        void VerifyResumedDeparture()
        {
            VerifyDeparture(runtime.Session.Lobby.Startup.Selected.CreateLiveWorld(),boardingMode!=null);
            VerifyDeparture(runtime.Session.ServerWorld,boardingMode!=null);
            Debug.Log($"DepartureTransfer PASS {departureLine} {runtime.Session.LocalActor.level}");
        }
    }
}
