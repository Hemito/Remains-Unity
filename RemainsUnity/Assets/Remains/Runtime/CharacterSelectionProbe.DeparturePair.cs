using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Gameplay;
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
                if(File.Exists(report+".flight"))
                {
                    flightTrial=File.ReadAllText(report+".flight").Trim();
                    Require(Application.isBatchMode && boardingMode=="fire" && flightTrial is "hold" or "evade",
                        "Замер выживаемости требует фонового боя двух пилотов.");
                }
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
                        if(DronePairProbe)
                        {
                            PrepareFlyingPair(world);
                            InventoryStacks.Add(session.ServerWorld.Find(session.LocalActor.id),SharedInventory.Create("grenade",12));
                        }
                        state.objectives.Add("storyRanger",new(){1,8});
                        state.conversations.AddRange(new[]{"dialCanter5","dialRanger1","vendor_armor_quest3"});
                        break;
                    case CampaignRoute.EnclaveDeparture:
                        state.objectives.Add(CampaignEnclave.Quest,new());
                        if(!PostPairProbe)state.conversations.Add(EnclavePostState.Dialogue);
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
                        state.conversations.Add("alicornArmor");
                        if(boardingMode!=null)state.conversations.AddRange(new[]{"dialFB1","dialFB2"});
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
            if(PostPairProbe)
            {
                Require(source==EnclavePostState.Level,"Встреча требует поездки на пост.");
                yield return SimulatePost(PostTogether(host));
                yield break;
            }
            if(line==CampaignRoute.Flight)
            {
                if(boardingMode==null)yield return InspectSurface(host);
                evidence.stage="departure-gun";
                if(boardingMode=="fire")
                {
                    yield return Until(()=>session.LocalActor.progression.skillPoints>=34);
                    session.RequestSkillAllocation(new[]{
                        new SkillAllocation{id="smallguns",expected=0,amount=20},
                        new SkillAllocation{id="medic",expected=0,amount=14}});
                    yield return Until(()=>session.LocalActor.progression.SkillPointsIn("smallguns")==20 &&
                        session.LocalActor.progression.SkillPointsIn("medic")==14);
                    if(flightTrial!=null)
                    {
                        evidence.stage="flight-regeneration";
                        deadline=Time.unscaledTime+240;
                        // The skipped chapters gave XP, but levelling up does not fill the new HP.
                        // Let the suit regenerate both players before starting either measurement.
                        yield return Until(()=>session.LocalActor.health>=PlayerRadiation.HealthLimit(session.LocalActor));
                        File.WriteAllText(DeckSignal(host?"fit1":"fit2"),session.LocalActor.id);
                        yield return Until(()=>File.Exists(DeckSignal(host?"fit2":"fit1")));
                    }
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
            if(line==CampaignRoute.Flight)
            {
                if(!host)yield return ContactSurface(marker,"dialFB3");
                yield return Briefing("dialFB3");
                if(!host)yield return ContactSurface(marker,line);
            }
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
            if(line==CampaignRoute.Flight)
            {
                var pilots=session.World.actors.Where(p=>p.player).ToArray();
                Require(Mathf.Abs(pilots[0].x-pilots[1].x)>=1.99f &&
                    Mathf.Abs(pilots[0].y-pilots[1].y)<.01f &&
                    pilots.All(p=>runtime.Geometry.Get(target).IsOpenSkyAt(p.Position)),
                    $"Неверные позиции при вылете {pilots[0].Position} и {pilots[1].Position}.");
            }
            Debug.Log($"DeparturePair PASS {source} {target} {line} {session.LocalActor.character} {session.LocalActor.Position}");
            if(line==CampaignRoute.MilitaryDeparture)yield return Briefing("dialRanger2");
            if(DronePairProbe)yield return DroneTogether(host);
            if(EnclaveHuntProbe)yield return WithFortHealing(EnclaveHunt(host));
            if(!host)File.WriteAllText(report+".arrived",line);
            else
            {
                string ready=Path.Combine(Path.GetDirectoryName(report),"guest.json.arrived");
                yield return Until(()=>File.Exists(ready));
            }
        }

        static ActorState[] SurfaceBodies(WorldState world)
        {
            var bodies=world.actors.Where(a=>a.level=="pis" && NpcPost.PreplacedBody(a)).OrderBy(a=>a.x).ToArray();
            Require(bodies.Length==4 && bodies.All(a=>a.id.StartsWith("pis:6,0:",System.StringComparison.Ordinal) &&
                a.actorType.StartsWith("encl",System.StringComparison.Ordinal) && a.health==0 && a.down &&
                a.inventory.Count==0 && string.IsNullOrEmpty(a.weapon) && !ActorPresence.Hidden(a)),
                "На поверхности Стойла Пи пропали погибшие или появилась новая добыча.");
            return bodies;
        }

        IEnumerator ContactSurface(string npc,string expected)
        {
            evidence.stage="surface-interact-"+expected;
            var session=runtime.Session;
            var world=session.World;
            var root=FactoryContentSources.Require(world,"pis").GetComponent<FactoryLevelRoot>();
            var point=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out string id) && id==npc);
            var contact=FactoryContentSources.Security(world,"pis").Panel(point.Id);
            var previous=runtime.CommandSource;
            var input=new PlayerCommand {hasAim=true,aim=contact.area.center};
            runtime.CommandSource=()=>input;
            try
            {
                yield return Until(()=>runtime.InteractionFocus.Target.panel?.id==point.Id && !runtime.Hud.BlocksGameplayInput);
                Require(CampaignProgress.Pending(session.World.campaign,"pis")==null,"Разговор запущен без обращения "+npc);
                input.interact=true;
                yield return null;
                input=default;
                yield return null;
                yield return Until(()=>runtime.Hud.Dialogue.Current==expected);
                Debug.Log($"SurfaceUse PASS {npc} {expected}");
            }
            finally{runtime.CommandSource=previous;}
        }

        IEnumerator InspectSurface(bool host)
        {
            var session=runtime.Session;
            var root=FactoryContentSources.Require(session.World,"pis").GetComponent<FactoryLevelRoot>();
            var panel=runtime.Hud.Dialogue;
            Vector2 Viewpoint(string npc,int offset=0)
            {
                var point=root.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out string id) && id==npc);
                return Approach(root,point,session.LocalActor)+Vector2.right*(offset*(float)point.Room.Template.Cell);
            }
            IEnumerator Meet(string npc,string line,bool reader)
            {
                evidence.stage="surface-"+line;
                string ready=DeckSignal(line);
                if(reader)
                {
                    PlacePairPlayer(Viewpoint(npc));
                    yield return ContactSurface(npc,line);
                }
                yield return Until(()=>panel.Current==line && panel.PageIndex==0);
                if(reader)
                {
                    yield return Until(()=>File.Exists(ready));
                    if(CampaignProgress.Repeatable(line))
                    {
                        Require(CampaignCatalog.Load().Length(line)==1,"Ожидалась короткая реплика "+line);
                        yield return Until(()=>panel.Continue.interactable);
                        yield return UiPointerProbe.Click(Rect(panel.Continue));
                    }
                    else yield return ReadPairLines(line,"SurfaceRead");
                }
                else File.WriteAllText(ready,line);
                yield return Until(()=>CampaignProgress.Pending(session.World.campaign,"pis")==null && !panel.IsOpen);
                Require(session.World.campaign.conversations.Contains(line)!=CampaignProgress.Repeatable(line),"Ошибочная запись "+line);
            }

            yield return Meet("steel3","dialFB1",host);
            yield return Meet("steel3","dialFC1",host);
            // View the two halves of room (6,0) from both clients before speaking to Askari.
            for(int pass=0;pass<2;pass++)
            {
                bool left=host==(pass==0);
                string side=left?"left":"right";
                evidence.stage="surface-"+side;
                // Leave both zebras visible instead of standing on their sprites.
                var west=Viewpoint("zeb1",-3);
                var east=Viewpoint("zeb2",4);
                PlacePairPlayer(left?west:east);
                string signal=DeckSignal($"surface-{pass}-");
                File.WriteAllText(signal+side,side);
                yield return Until(()=>File.Exists(signal+(left?"right":"left")));
                yield return Until(()=>session.World.actors.Any(a=>a.player && a.connected && a.level=="pis" &&
                    a.id!=session.LocalActor.id && Mathf.Abs(a.x-(left?east:west).x)<.1f));
                // Test placement skips the walk. Let the following camera settle at the observation point.
                yield return Until(()=>Mathf.Abs(runtime.WorldCamera.transform.position.x-session.LocalActor.x)<.1f);
                yield return new WaitForEndOfFrame();
                foreach(var actor in SurfaceBodies(session.World).Skip(left?0:2).Take(2))
                {
                    var view=runtime.FindActorVisual(actor.id) as AtlasActorVisual;
                    var bounds=default(Bounds);
                    Require(view && view.TryGetDrawnBounds(out bounds),"Нет изображения тела "+actor.id);
                    var sprites=view.GetComponentsInChildren<SpriteRenderer>().Where(s=>s.enabled && !s.forceRenderingOff && s.sprite).ToArray();
                    var center=runtime.WorldCamera.WorldToViewportPoint(bounds.center);
                    Debug.Log($"SurfaceBody {actor.id} {actor.Position} eye={center} sprites={string.Join(",",sprites.Select(s=>s.sprite.name))} bounds={bounds}");
                    Require(sprites.Any(s=>s.sprite.name=="down:19") && !view.HeldGlowVisible &&
                        center.x>0 && center.x<1 && center.y>0 && center.y<1 &&
                        ActorTerrainMotion.SupportedByStaticSurface(root.Prepared.Physics,Anatomy.Movement(actor),actor.Position),
                        "Неверная поза, опора или видимость погибшего "+actor.id);
                }
                Capture("surface-"+side);
                Debug.Log($"SurfaceBodies PASS {side} {session.LocalActor.character}");
                File.WriteAllText(signal+side+"-seen",side);
                yield return Until(()=>File.Exists(signal+(left?"right":"left")+"-seen"));
            }
            yield return Meet("askari4","dialFB2",!host);
            yield return Meet("askari4","dialFC2",!host);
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
            {
                if(boardingMode==null)
                {
                    SurfaceBodies(world);
                    foreach(var line in new[]{"dialFB1","dialFB2"})
                        Require(state.conversations.Count(x=>x==line)==1,"Повтор или пропуск встречи на поверхности "+line);
                }
                Require((afterBattle?world.Find(CampaignFinal.ShipId) is {health:0,down:true}:
                    world.Find(CampaignFinal.ShipId) is {health:200000}) &&
                    players.All(p=>CampaignSuit.Active(p) && p.inventory.Count(i=>CampaignArmory.Issued(i.id))==5) &&
                    players.Single(p=>p.character==runtime.Session.LocalActor.character).equippedWeaponItem==departureWeapon,
                    "Потеря оружия, брони или цели после вылета.");
            }
        }

        void VerifyResumedDeparture()
        {
            VerifyDeparture(runtime.Session.Lobby.Startup.Selected.CreateLiveWorld(),boardingMode!=null);
            VerifyDeparture(runtime.Session.ServerWorld,boardingMode!=null);
            if(EnclaveHuntProbe)VerifyEnclaveHunt();
            if(DronePairProbe)
            {
                VerifyDrone(runtime.Session.Lobby.Startup.Selected.CreateLiveWorld());
                VerifyDrone(runtime.Session.ServerWorld);
                VerifyDrone(runtime.Session.World);
                Debug.Log("DroneRestore PASS "+runtime.Session.World.worldId);
            }
            Debug.Log($"DepartureTransfer PASS {departureLine} {runtime.Session.LocalActor.level}");
        }
    }
}
