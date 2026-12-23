using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // Resolve source areas once, while loading a level. The host samples only this small list.
    internal sealed class CampaignAreas
    {
        private readonly List<(Rect bounds,string dialogue)> areas=new();
        private readonly List<Rect> musicZones=new();
        private readonly TravelPoint[] stations;
        private readonly CheckpointSignals entrance;
        private readonly ObserverRoute observer;
        private readonly CouncilRooms council;
        private readonly RoomLayout airspace;
        private readonly ThunderDeck deck;
        private readonly Rect? jumpHint,exitHint;

        internal string TunnelHint(CampaignState state,ActorState actor)
        {
            if(exitHint is Rect end && InArea(actor,end) && state.conversations.Contains(TunnelLesson.Exit))return "trExit";
            if(jumpHint is Rect jump && InArea(actor,jump) && state.lesson?.dialogue!=TunnelLesson.Jump &&
                state.conversations.Contains(TunnelLesson.Jump))return "trLevit";
            return null;
        }
        private readonly Rect? postBoundary,plantSupply;

        static Rect ReadPlantSupply(FactoryLevelRoot root)
        {
            string level=root.Prepared.Level;
            string code=WorldFactories.IsResearchExit(level)?"hjklMIi40h2tzNde":"bifwMI5678tzNde";
            var markers=root.Objects.Where(p=>p.Source.Type=="remains:obj:area" && p.Source.Code==code).ToArray();
            if(markers.Length!=1 || markers[0].Source.Extra?.Items is not {Count:1} scripts)
                throw new FormatException($"Ожидалась одна зона снабжения {code} в {level}, найдено {markers.Length}.");
            var steps=XElement.Parse(scripts[0].Text).Elements("s").ToArray();
            if(steps.Length!=3 || (string)steps[0].Attribute("act")!="refill" ||
                (string)steps[1].Attribute("act")!="upland" || (string)steps[2].Attribute("act")!="off" ||
                (string)steps[2].Attribute("targ")!="this")
                throw new FormatException($"Изменился сценарий снабжения {level}, зона {markers[0].Id}.");
            return AreaBounds(markers[0]);
        }
        // The conversation starts within reach of the seam. Speakers and listeners
        // can still be on opposite sides of it when the group dialogue opens.
        private readonly string garageMusic;
        static string ReadGarageMusic(FactoryLevelRoot root)
        {
            var zones=root.Objects.Where(p=>p.Source.Type=="remains:obj:area" && p.Source.Code=="slf3WcY3wVcVFLez").ToArray();
            if(zones.Length!=1 || zones[0].Source.Extra?.Items is not {Count:1} scripts)
                throw new FormatException($"Гаражи, ожидалась одна зона встречи slf3WcY3wVcVFLez, найдено {zones.Length}.");
            var steps=XElement.Parse(scripts[0].Text).Elements("s").ToArray();
            if(steps.Length!=4 ||
                (string)steps[1].Attribute("act")!="dialog" || (string)steps[1].Attribute("val")!="meetDial1" ||
                (string)steps[2].Attribute("act")!="showstage" || (string)steps[2].Attribute("val")!="storyMeet" ||
                (int?)steps[2].Attribute("n")!=3 || (string)steps[3].Attribute("act")!="off" ||
                (string)steps[3].Attribute("targ")!="this")
                throw new FormatException($"Гаражи, изменился сценарий встречи {zones[0].Id}.");
            return ReadIntroTrack(steps,zones[0].Id);
        }

        static string ReadIntroTrack(XElement[] steps,string area)
        {
            if(steps.Length==0 || (string)steps[0].Attribute("act")!="music" ||
                string.IsNullOrWhiteSpace((string)steps[0].Attribute("val")))
                throw new FormatException($"В зоне {area} нет команды музыки перед встречей.");
            return (string)steps[0].Attribute("val");
        }
        private readonly string[] hallGuards;
        private readonly string transmitter;
        private readonly Dictionary<RoomFormat.RoomFile,(string dialogue,string track)> cues=new();
        internal string Music(CampaignState state,string level,RoomFormat.RoomFile room)
        {
            if(garageMusic!=null && CampaignProgress.Pending(state,level)=="meetDial1")return garageMusic;
            if(!cues.TryGetValue(room,out var cue))return null;
            if(CampaignMeeting.Dialogue(level)==cue.dialogue && CampaignMeeting.Find(state,level) is {} scene &&
                (scene.tick>=1 || CampaignMeeting.ImmediateMusic(level)))return cue.track;
            if(cue.dialogue==EnclavePostState.Dialogue && state.post is {musicStarted:true,visitor:not null})return cue.track;
            return CampaignProgress.Pending(state,level)==cue.dialogue?cue.track:null;
        }
        private readonly WorkshopSignals.Zones workshop;
        internal static bool EndingMusicZone(FactoryPlacedObject point)=>
            point.Source.Type=="remains:obj:area" && point.Source.Code is "qwewJCBEx9pkWb3P" or "qQuy5jLQfhZiAwNd";
        internal bool InEndingMusicZone(ActorState actor)
        {
            foreach(var box in musicZones)if(InArea(actor,box))return true;
            return false;
        }
        internal static bool InArea(ActorState actor,Rect box)=>
            actor.x>=box.xMin-HorizontalReach && actor.x<=box.xMax+HorizontalReach &&
            actor.y>=box.yMin-VerticalReach && actor.y<=box.yMax;

        // Read inline room actions only at level preparation. Named scr triggers use the common table.
        private static string FallsArea(FactoryPlacedObject point,out string track)
        {
            track=null;
            var scripts=point.Source.Extra?.Items;
            if(scripts==null)return null;
            foreach(var script in scripts)
            {
                var node=XElement.Parse(script.Text);
                if(node.Name!="scr")continue;
                var steps=node.Elements("s").ToArray();
                var dialogue=(string)steps.SingleOrDefault(s=>(string)s.Attribute("act")=="dialog")?.Attribute("val");
                if(dialogue==null)
                {
                    if(steps.Any(s=>(string)s.Attribute("act")=="off" && (string)s.Attribute("targ")=="surfAR1"))
                    {
                        if(!steps.Any(s=>(string)s.Attribute("act")=="off" && (string)s.Attribute("targ")==FallsAlarm.Trigger))
                            throw new FormatException("Обход заставы не отключает тревогу "+point.Id);
                        return FallsSprings.Bypass;
                    }
                    continue;
                }
                if(dialogue is not (FallsSprings.Warning or FallsSprings.Sewer or FallsSprings.Approach or FallsSprings.Butch or FallsSprings.Stable) ||
                    (dialogue==FallsSprings.Stable)!=steps.Any(s=>(string)s.Attribute("act")=="refill"))
                    throw new FormatException($"Изменился сценарий зоны Фолс Спрингс {point.Id}, диалог {dialogue}.");
                if(dialogue==FallsSprings.Butch)
                {
                    if(steps.Length!=7 || (string)steps[1].Attribute("act")!="control off" ||
                        (string)steps[2].Attribute("act")!="show" || (string)steps[2].Attribute("targ")!="buch" ||
                        (string)steps[3].Attribute("act")!="dialog" || (string)steps[4].Attribute("act")!="control on" ||
                        (string)steps[5].Attribute("act")!="show" || steps[5].Attribute("targ")!=null ||
                        (string)steps[6].Attribute("act")!="off" || (string)steps[6].Attribute("targ")!="this")
                        throw new FormatException($"Изменился сценарий встречи с Бучем в зоне {point.Id}.");
                    track=ReadIntroTrack(steps,point.Id);
                }
                return dialogue;
            }
            return null;
        }

        internal readonly CampaignLevelAdvice Advice;
        public CampaignAreas(FactoryLevelRoot root)
        {
            observer=root.Observer;
            if(root.Prepared.Level==ThunderBoarding.Level)
            {
                airspace=root.Prepared.Physics;
                deck=FactoryArrival.BoardingDeck(root);
            }
            if(root.Prepared.Level==CouncilVisit.Level)council=new CouncilRooms(root);
            if(root.Prepared.Level=="garages")garageMusic=ReadGarageMusic(root);
            Advice=CampaignLevelAdvice.Prepare(root);
            if(WorldFactories.IsPlantExit(root.Prepared.Level))plantSupply=ReadPlantSupply(root);
            stations=root.Checkpoints.Values.ToArray();
            entrance=CheckpointSignals.Prepare(root);
            if(root.Prepared.Level==EnclavePostState.Level)postBoundary=EnclavePost.Boundary(root);
            if(root.Prepared.Level=="mtn")hallGuards=AlicornFields.HallGuards(root);
            if(root.Prepared.Level==WorkshopSignals.Level)workshop=new WorkshopSignals.Zones(root);
            foreach(var point in root.Objects)
            {
                var obj=point.Source;
                if(obj.Type=="remains:obj:npc" && obj.Params.TryGetValue("npc",out var npc) && npc is "mainframe" or "mainframe2" or "steel" or "comm" or "askari2" or "steel2" or "velvet" or "observer" or "calam5" or "calam3" or "sc32" or "steel3" or "askari4" or "calam6")
                {
                    if(npc is "velvet" or "observer" && root.Prepared.Level!="covert" || npc=="steel2" && root.Prepared.Level!="mbase" || npc=="askari2" && root.Prepared.Level!="covert" || npc=="comm" && obj.Id!="minstComm" || npc=="steel" && root.Prepared.Level!="src")continue;
                    float reach=(float)point.Room.Template.Cell*2;
                    var area=new Rect(point.Position.x-reach,point.Position.y,2*reach,reach);
                    if(npc=="calam3" && root.Prepared.Level!="covert" || npc=="calam5" && root.Prepared.Level!="art")continue;
                    if(npc==ObserverDeparture.Npc)areas.Add((area,"dialEncl6"));
                    if(npc=="velvet")areas.Add((area,"dialStorm1"));
                    if(npc=="velvet")
                    {
                        areas.Add((area,"dialEncl6"));
                        areas.Add((area,"dialVelvet5"));
                        areas.Add((area,"dialVelvet6"));
                    }
                    if(npc=="steel")
                    {
                        areas.Add((area,"dialStorm2"));
                        areas.Add((area,"dialStorm5"));
                        areas.Add((area,CampaignRoute.MilitaryDeparture));
                        areas.Add((area,"dialRanger5"));
                        areas.Add((area,"dialRanger6"));
                        areas.Add((area,"dialHelpCovert2"));
                    }
                    if(npc=="askari2")
                    {
                        areas.Add((area,CouncilVisit.Invitation));
                        areas.Add((area,"dialHelpCovert3"));
                    }
                    areas.Add((area,npc switch
                    {
                        "sc32"=>"dialFin2","steel3"=>"dialFB1","askari4"=>"dialFB2","calam6"=>"dialFB3",
                        "calam3"=>"dialStorm1","calam5"=>"dialStorm4",
                        "observer"=>"dialWat2","velvet"=>"dialHelpCovert4","steel2"=>"dialRanger3","askari2"=>"dialRanger9","steel"=>"dialRanger1",
                        _=>CampaignCatalog.TerminalDialogue(npc)
                    }));
                    continue;
                }
                if(obj.Params.TryGetValue("alarm",out var alert) && alert=="rangerStory3")
                    cues.Add(point.Room.Template,("dialRanger4","pre_1"));
                if(obj.Type!="remains:obj:area")continue;
                if(root.Prepared.Level=="begin" && obj.Id is "trLevit" or "trCrossroad")
                {
                    bool jump=obj.Id=="trLevit";
                    if(!obj.Params.TryGetValue("off",out var off) || off!="1" ||
                        !obj.Params.TryGetValue("mess",out var message) || message!=(jump?"trLevit":"trExit") ||
                        (jump?jumpHint:exitHint)!=null)
                        throw new FormatException("Неожиданная учебная зона "+point.Id);
                    if(jump)jumpHint=AreaBounds(point);
                    else exitHint=AreaBounds(point);
                    continue;
                }
                if(root.Prepared.Level=="grave" && EndingMusicZone(point))
                {
                    musicZones.Add(AreaBounds(point));
                    continue;
                }
                obj.Params.TryGetValue("scr",out string script);
                string introTrack=null;
                string dialogue=script switch
                {
                    "beginBeg"=>TunnelOpening.Dialogue,"beginMtn"=>"begDialCP","beginLevit"=>TunnelLesson.Jump,
                    null when point==root.Explosives?.Warning=>TunnelCharge.Dialogue,
                    "raidersCapt"=>CampaignCaptives.Intro,
                    null when root.Prepared.Level==CampaignCaptives.Level=>FallsArea(point,out introTrack),
                    "beginStory"=>"storyDial1","beginUp"=>TunnelLesson.Exit,"surfStory"=>"dialCalam1",
                    "zebraWay" when root.Prepared.Level==ZebraEncounter.Road=>ZebraEncounter.Dialogue,
                    "covertStory"=>"dialVelvet1","coverPatient"=>CampaignPatient.Intro,
                    "stablePi2"=>"dialFin1","stablePi3"=>"dialFin3","stablePi4"=>"dialFin4",
                    "lp_fall"=>"dialFB7","vse"=>"dialEnd0","endgame"=>"dial_endgame",
                    "stablePi0"=>"dialMen1","stablePi1"=>"roomLP","fortRocks1"=>"@artillery",
                    "postStory1"=>"dialEncl1","postStory3"=>CampaignRoute.EnclaveDeparture,
                    "commStory0"=>"dialEncl3",CampaignEnclave.Show=>"@colonel","commStory2"=>"dialEncl4",
                    "workshopIn"=>"dialHelpCamp1","hqlIn"=>"@headquarters",
                    "rangerStory1"=>"dialRanger2","rangerStory2"=>"@base",
                    "garages"=>"@arrival",
                    "canterStory1"=>"dialCanter3","canterRangers"=>"dialCanter5","canterStory2"=>"@ministry","canterStory3"=>"dialMinst1",
                    "maneStory0"=>"maneNextLevel","maneStory1"=>"dialAlicorn1","maneStory2"=>"dialAlicorn2",
                    "plantStory1"=>"plantNextLevel","plantStory2"=>"nioDial1",
                    _=>obj.Id switch
                    {
                        "Y4Jp444Xzoxzps5V" when WorldFactories.BaseRegion(root.Prepared.Level)=="bunker"=>"@bunkerPassed",
                        _ when root.Prepared.Trial?.id=="camp" && obj.Code=="EVpHus1UkObuXgfj"=>CampaignInteraction.CampScript(point,true),
                        "JZhM4ywdpZiyZb23" when root.Prepared.Trial?.id=="sttech"=>"@hydroPon",
                        CampaignSearch.SharpArea when root.Prepared.Level==CampaignSearch.SharpLevel=>CampaignSearch.SharpDialogue,
                        Transmitter.IntroZone when root.Prepared.Level==Transmitter.IntroLevel=>Transmitter.Intro,
                        "trig_plantNio" when WorldFactories.IsResearchExit(root.Prepared.Level)=>"plantNio",
                        "trig_sewerNextLevel"=>"sewerNextLevel",
                        "trig_stableNextLevel"=>"stableNextLevel","trig_stableNextLevel2"=>"stableNextLevel2",
                        "trig_maneMtn"=>"maneMtn","trig_canterNextLevel"=>"canterNextLevel",
                        _ when garageMusic!=null && obj.Code=="slf3WcY3wVcVFLez"=>"meetDial1",
                        "hBnkWU2tQ8zvnT4V"=>"begDialPodkradun","FCd26EIyf6NRn8x1"=>"begDialWater",
                        "K2DPaFG8gnE0sRXE"=>"begDialBloat2","6pZzyRLoy05fyzln"=>"surfDialFirst",
                        "7wkw6p5DPDfMffuB"=>"surfDialNora","STqp9zmhkOkgR9ew"=>"surfDialSome",_=>null
                    }
                };
                if(dialogue==null)continue;
                if(dialogue==Transmitter.Intro)transmitter=TransmitterPlacement.IntroTarget(root,point);
                if(!dialogue.StartsWith("@",StringComparison.Ordinal) && !CampaignCatalog.Load().conversations.ContainsKey(dialogue))
                    throw new FormatException($"Зона {point.Id}, неизвестный диалог {dialogue}.");
                // GameData music actions use the trigger's actual room, including mirrored layouts.
                var track=script switch
                {
                    "beginMtn"=>"music_strange",
                    "covertStory" or "stablePi1"=>"music_enc",
                    "postStory1" or "maneStory1" or "maneStory2" or "canterStory3" or "rangerStory1"=>"pre_1",
                    _=>introTrack
                };
                if(track!=null)cues.Add(point.Room.Template,(dialogue,track));
                areas.Add((AreaBounds(point),dialogue));
            }
            if(root.Prepared.Level=="begin" && (jumpHint==null || exitHint==null))
                throw new FormatException("В тоннелях нет зоны "+(jumpHint==null?"trLevit":"trCrossroad"));
        }

        internal const float HorizontalReach=.5f,VerticalReach=.8f;
        internal static Rect AreaBounds(FactoryPlacedObject point)
        {
            var obj=point.Source;
            int Size(string key)=>obj.Params.TryGetValue(key,out var value)?int.Parse(value,System.Globalization.CultureInfo.InvariantCulture):1;
            float cell=(float)point.Room.Template.Cell;
            int width=Size("w"),height=Size("h");
            if(width<1 || height<1)throw new FormatException("Неверные границы сюжетной зоны "+point.Id);
            float left=point.Position.x-cell*.5f-(point.Room.Cell.Mirror?(width-1)*cell:0);
            return new Rect(left,point.Position.y,width*cell,height*cell);
        }

        public bool Observe(WorldState world,ActorState actor,CampaignSupply supply,double? levelTime=null,
            Func<string,RoomLayout> currentRoom=null)
        {
            // Диалог командного центра запускается до команды контрольной точки.
            // The outgoing host may return to a body that was offline during boarding.
            // Transfer it once on returning to play, before testing the deck checkpoint.
            bool landed=false;
            if(airspace!=null && CampaignRoute.Accompanies(actor,ThunderBoarding.Level) &&
                airspace.IsOpenSkyAt(actor.Position) && CampaignCheckpoints.CanRemember(world.campaign,actor.level))
            {
                var floor=currentRoom?.Invoke(actor.level)??throw new InvalidOperationException(
                    $"Нет геометрии палубы при возвращении {actor.id} в мире {world.worldId}.");
                var error=deck.Reject(floor,actor);
                if(error!=null)throw new InvalidOperationException($"Кампания {world.worldId}, возвращение {actor.id} на палубу {deck.Entry.id}. {error}");
                deck.Land(world,actor,floor,world.actors);
                landed=true;
            }
            bool story=Enter(world,actor,supply,levelTime);
            if(plantSupply is Rect zone && InArea(actor,zone))
            {
                if(supply==null)throw new InvalidOperationException("Не подготовлен учёт опыта в "+actor.level);
                story|=supply.PlantExit(world.campaign,actor.level);
            }
            if(postBoundary is Rect boundary && InArea(actor,boundary))
                story|=EnclavePostState.Provoke(world,2);
            bool changed=entrance?.Observe(world.campaign,actor)==true || landed;
            if(stations.Length>0)
            {
                var body=InventorySource.BodyBounds(actor);
                foreach(var station in stations)
                    if(station.Bounds.Overlaps(body) && CampaignCheckpoints.Select(world,actor,station,false))
                    {
                        changed=true;
                        break;
                    }
            }
            if(changed)WorldChanges.Mark(world,actor);
            return story || changed;
        }

        public bool Enter(WorldState world,ActorState actor,CampaignSupply supply,double? levelTime=null)
        {
            var state=world.campaign;
            if(actor.level==ThunderBoarding.Level && state.boarding!=null)return false;
            if(actor.level=="begin" && state.lesson!=null)return state.lesson.Advance(state,levelTime);
            if(CampaignMeeting.Find(state,actor.level) is {} meeting)
                return meeting.Advance(world,actor.level,levelTime,hallGuards);
            if(actor.level==CouncilVisit.Level && state.council is {} assembly)
                return council.Advance(world,assembly,levelTime);
            if(actor.level==ObserverDeparture.Level && state.departure is {} departure)
                return departure.Advance(state,levelTime,observer.Duration);
            if(workshop?.Enter(world,actor)==true)return true;
            if(actor.level==CampaignProgress.CommandPost && RaiderAlarm.ColdSightReady(state) &&
                !state.pending.ContainsKey(actor.level))
            {
                var cold=world.Find(CampaignProgress.ColdSight);
                if(RaiderAlarm.Recognized(cold) && cold.target==actor.id)
                    return CampaignMeeting.Begin(state,actor,levelTime);
            }
            if(areas.Count==0 || CampaignProgress.Pending(state,actor.level)!=null)return false;
            if(actor.level==CampaignCaptives.Level && !state.conversations.Contains(FallsSprings.Overseer) &&
                RaiderAlarm.Recognized(world.Find(CampaignCaptives.Overseer)))
            {
                state.pending.Add(actor.level,FallsSprings.Overseer);
                return true;
            }
            foreach(var area in areas)
            {
                if(state.conversations.Contains(area.dialogue))continue;
                if(area.dialogue==TunnelCharge.Dialogue && state.tunnelChargeDestroyed)continue;
                if((area.dialogue.StartsWith("dialFin",StringComparison.Ordinal) || area.dialogue.StartsWith("dialFB",StringComparison.Ordinal) ||
                    area.dialogue is "dialEnd0" or "dial_endgame") && !CampaignFinal.CanEnter(state,area.dialogue))continue;
                if(area.dialogue==CampaignSearch.CampArrival && !CampaignSearch.CanDiscover(state,area.dialogue))continue;
                if(area.dialogue=="dialVelvet1" && !state.objectives.ContainsKey(CampaignSearch.Quest))continue;
                if(area.dialogue==TunnelLesson.Exit && !state.objectives.ContainsKey("toExit"))continue;
                if(area.dialogue=="plantNextLevel" && !state.Done("storyMain",1))continue;
                if(area.dialogue=="plantNio" && !state.Done("storyMain",2))continue;
                if(area.dialogue=="nioDial1" && !state.Done("storyMain",3))continue;
                if(area.dialogue=="maneNextLevel" && !state.Done("storyMane",1))continue;
                if(area.dialogue=="dialAlicorn1" && !state.Done("storyMane",2))continue;
                if(area.dialogue=="dialAlicorn2" && !state.Done("storyMane",3))continue;
                if(area.dialogue=="dialCanter3" && !state.Done("storyCanter",1))continue;
                if(area.dialogue=="dialCanter5" && !state.Done("storyCanter",2))continue;
                if(area.dialogue=="dialMinst1" && !state.Done("storyCanter",3))continue;
                if(area.dialogue=="dialMinst3" && !state.completed.Contains("storyCanter"))continue;
                if((area.dialogue is "dialMen1" or "roomLP" || area.dialogue.StartsWith("dialStorm",StringComparison.Ordinal)) &&
                    !CampaignStorm.CanEnter(state,area.dialogue))continue;
                if((area.dialogue.StartsWith("dialEncl",StringComparison.Ordinal) || area.dialogue is "dialWat2" or "dialVelvet5" or "dialVelvet6") &&
                    !CampaignEnclave.CanEnter(state,area.dialogue))continue;
                if(area.dialogue=="dialHelpCamp1" && !state.Done(CampaignAllies.Camp,1))continue;
                if(area.dialogue==CouncilVisit.Invitation && !state.Done(CampaignAllies.Community,1))continue;
                if(area.dialogue=="dialHelpCovert2" && !state.Done(CampaignAllies.Community,2))continue;
                if(area.dialogue=="dialHelpCovert3" && !CampaignAllies.CanReport(state))continue;
                if(area.dialogue=="dialHelpCovert4" && !state.Done(CampaignAllies.Community,7))continue;
                if(area.dialogue==CampaignRoute.MilitaryDeparture && !state.Done("storyRanger",8))continue;
                if(area.dialogue=="dialRanger3" && !state.conversations.Contains("dialRanger2"))continue;
                if(area.dialogue=="dialRanger6" && (!state.Done("storyRanger",3) || !state.conversations.Contains("dialRanger5")))continue;
                if(area.dialogue=="dialRanger5" && !state.Done("storyRanger",3))continue;
                if(area.dialogue is "dialRanger9" or CouncilVisit.Invitation or "dialHelpCovert3" &&
                    !ZebraEncounter.Visible(state,"askari2"))continue;
                if(area.dialogue=="dialRanger9" && !state.Done("storyRanger",4))continue;
                if(area.dialogue=="dialRanger1" && !state.Done("storyHome",1))continue;
                if(area.dialogue=="storyDial3" && !state.Done("storyStable",3))continue;
                if(area.dialogue=="meetDial1" && !state.Done("storyMeet",1))continue;
                if(area.dialogue=="storyDial2" && !state.Done("storyMain",4))continue;
                var box=area.bounds;
                if(!InArea(actor,box))continue;
                // Two players can reach the same one-shot dialogue through different exit rooms.
                if(WorldFactories.IsExitRoom(actor.level) && state.pending.ContainsValue(area.dialogue))continue;
                if(area.dialogue==Transmitter.Intro)
                {
                    var device=world.Find(transmitter);
                    if(device==null || device.level!=actor.level || !Transmitter.IsDevice(device.actorType))
                        throw new InvalidOperationException($"Нет передатчика {transmitter} в {actor.level} для {area.dialogue}.");
                    // Destroying the loudspeaker before the visit disables only this one trigger.
                    if(device.down || device.health<=0)continue;
                    return CampaignMeeting.Begin(state,actor,levelTime,device.Position);
                }
                if(area.dialogue==FallsSprings.Bypass)
                {
                    if(state.fallsGateBypassed)continue;
                    state.fallsGateBypassed=true;
                    return true;
                }
                if(area.dialogue==FallsSprings.Warning && state.fallsGateBypassed)continue;
                if(area.dialogue==FallsSprings.Butch && world.Find(CampaignSearch.Butch) is not {down:false,health:>0})continue;
                if(area.dialogue=="@colonel")
                {
                    if(CampaignEnclave.Reveal(world))return true;
                    continue;
                }
                // A fast or reconnecting player can enter the second area between two host samples.
                if(area.dialogue=="dialEncl4")CampaignEnclave.Reveal(world);
                if(area.dialogue=="@bunkerPassed")
                {
                    int visit=WorldFactories.Stage(actor.level)+1;
                    if(visit!=state.bunkerEntries || visit<=state.bunkerPassed)continue;
                    if(supply==null)throw new InvalidOperationException("Не подготовлен учёт опыта в "+actor.level);
                    state.bunkerPassed=visit;
                    if(supply.Eligible(actor.level))CampaignSupply.Refill(state);
                    return true;
                }
                if(area.dialogue=="@hydroPon")return Hydroponics.Visit(state);
                if(area.dialogue=="@artillery")
                {
                    if(!state.Done(CampaignStorm.Quest,2) || state.Done(CampaignStorm.Quest,3))continue;
                    state.objectives[CampaignStorm.Quest].Add(3);
                    return true;
                }
                if(area.dialogue=="@headquarters")
                {
                    if(!state.Done(CampaignAllies.Community,3) || state.Done(CampaignAllies.Community,4))continue;
                    state.objectives[CampaignAllies.Community].Add(4);
                    return true;
                }
                if(area.dialogue=="@base")
                {
                    if(!state.conversations.Contains("dialRanger2") || state.Done("storyRanger",2))continue;
                    state.objectives["storyRanger"].Add(2);
                    return true;
                }
                if(area.dialogue=="@ministry")
                {
                    if(!state.Done("storyCanter",2) || state.Done("storyCanter",3))continue;
                    state.objectives["storyCanter"].Add(3);
                    return true;
                }
                if(area.dialogue=="@arrival")
                {
                    if(!state.objectives.TryGetValue("storyMeet",out var steps) || steps.Contains(1))continue;
                    steps.Add(1);
                    return true;
                }
                if(area.dialogue==EnclavePostState.Dialogue)return EnclavePostState.Begin(state,actor.id,levelTime);
                if(area.dialogue is TunnelOpening.Dialogue or TunnelLesson.Jump or TunnelLesson.Exit)
                    return TunnelLesson.Begin(state,actor,area.dialogue,levelTime);
                if(area.dialogue==CampaignMeeting.Dialogue(actor.level))return CampaignMeeting.Begin(state,actor,levelTime);
                state.pending.Add(actor.level,area.dialogue);
                return true;
            }
            return false;
        }
    }
}
