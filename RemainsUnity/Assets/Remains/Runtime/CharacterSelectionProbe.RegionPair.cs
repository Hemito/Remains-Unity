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
        string regionField,regionTerminal,upperRegion;

        static void PrepareRegion(WorldState world,string region)
        {
            // Start immediately after the first exit's story prerequisite. No later layout is prebuilt.
            var story=world.campaign;
            switch(region)
            {
                case "sewer": story.objectives.Add("storyStable",new(){1}); break;
                case "mane":
                    story.objectives.Add("storyMane",new(){1,2});
                    story.conversations.Add("maneNextLevel");
                    break;
                case "canter":
                    story.objectives.Add("storyCanter",new(){1,2});
                    story.conversations.AddRange(new[]{ZebraEncounter.Dialogue,"dialCanter1","dialCanter3","dialCanter5"});
                    break;
                case "encl":
                    story.objectives.Add("storyEncl",new(){1});
                    story.conversations.Add(CampaignRoute.EnclaveDeparture);
                    break;
                default: throw new System.ArgumentException("Неизвестный регион проверки "+region);
            }
            FactoryPreparation.CreateRegion(world,region);
        }

        IEnumerator ConfirmAdvice(string exit,string destination)
        {
            evidence.stage="region-advice-"+destination;
            var session=runtime.Session;
            var room=FactoryContentSources.Require(session.World,exit).GetComponent<FactoryLevelRoot>();
            var advice=FactoryContentSources.LevelAdvice(session.World,session.LocalActor);
            Require(advice?.Destination==destination,"Нет рекомендации "+destination+" в "+exit);
            PlacePairPlayer(Approach(room,advice.Marker,session.LocalActor));
            var panel=runtime.Hud.Dialogue;
            yield return Until(()=>panel.AdviceDestination==destination && panel.Continue.interactable);
            yield return null;
            Capture("advice-"+destination);
            yield return UiPointerProbe.Click(Rect(panel.Continue));
            yield return Until(()=>!panel.IsOpen);
            Debug.Log($"RegionAdvice PASS {exit} -> {destination}");
        }

        IEnumerator CheckManeVents()
        {
            var session=runtime.Session;
            var actor=session.LocalActor;
            var room=FactoryContentSources.Require(session.World,actor.level).GetComponent<FactoryLevelRoot>();
            var hull=Anatomy.Movement(actor);
            var points=session.Travel.Points(actor.level);
            // Three high vents in ко.тех and ко.тех2 on the first layout of seed 104.
            foreach(string id in new[]{"ABcgNENOgBxyJ2TC","swOKemT7mzzgE2ic","2oWa5m4DY246mBog"})
            {
                var vent=room.Objects.Single(o=>o.Source.Id==id);
                var point=points.Single(p=>p.id==vent.Id);
                Require(point.Arrival==vent.Position && point.dropClearance>0 && point.HasLanding(room.Prepared.Physics,hull),
                    "Нет места для спуска из вентиляции "+point.id);
            }
            var entry=points.Single(p=>p.id.EndsWith(":swOKemT7mzzgE2ic",System.StringComparison.Ordinal));
            IEnumerator Use(TravelPoint point)
            {
                evidence.stage="vent-"+point.id;
                PlacePairPlayer(point.Arrival);
                session.Travel.RequestVia(point.id);
                yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
                Require(session.LocalActor.level==point.destination,"Отказ у вентиляции "+point.id);
            }
            var floor=ActorTerrainMotion.Move(room.Prepared.Physics,hull,entry.Arrival,Vector2.down*entry.dropClearance,false,bodyTops:false);
            yield return Use(entry);
            var back=session.Travel.Find(entry.arrivalPoint,entry.destination);
            Require(back!=null && back.arrivalPoint==entry.id,"Нет обратного выхода "+entry.id);
            yield return Use(back);
            // Campaign probes normally suspend movement. Let the guest land through ordinary input ticks.
            var saved=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            try
            {
                float end=Time.unscaledTime+5;
                bool Landed()=>Vector2.Distance(session.LocalActor.Position,floor)<.05f &&
                    ActorTerrainMotion.Supported(runtime.Geometry.Get(entry.level),hull,session.LocalActor.Position);
                yield return Until(()=>Time.unscaledTime>end || Landed());
                Require(Landed(),
                    $"Гость не приземлился под {entry.id}, ожидалось {floor}, сейчас {session.LocalActor.Position}");
                Debug.Log($"RegionVents PASS {entry.id} {entry.Arrival} -> {session.LocalActor.Position}");
            }
            finally{runtime.CommandSource=saved;}
        }

        void ApproachPairMarker(string marker)
        {
            var session=runtime.Session;
            var room=FactoryContentSources.Require(session.World,session.LocalActor.level).GetComponent<FactoryLevelRoot>();
            var trigger=room.Objects.Single(o=>o.Source.Id==marker || o.Source.Params.TryGetValue("npc",out string npc) && npc==marker ||
                o.Source.Params.TryGetValue("scr",out string key) && key==marker);
            PlacePairPlayer(Approach(room,trigger,session.LocalActor));
        }

        IEnumerator PairMeeting(bool host,string line,string marker=null)
        {
            var session=runtime.Session;
            evidence.stage="pair-"+line;
            if(!host && marker!=null)ApproachPairMarker(marker);
            yield return Until(()=>runtime.Hud.Dialogue.Current==line);
            if(host)yield return ReadPairLines(line,MtnPairProbe?"MtnRead":DronePairProbe?"DroneRead":"MinistryRead");
            yield return Until(()=>!runtime.Hud.Dialogue.IsOpen && session.World.campaign.conversations.Contains(line));
        }

        IEnumerator EquipPairRifle(string rifle)
        {
            var session=runtime.Session;
            var gun=session.LocalActor.inventory.Single(i=>i.definition==rifle);
            runtime.Hud.EquipWeaponItem(gun.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==gun.id);
        }

        IEnumerator SplitBossDrops(bool host,string bossId,string key,string relic,string first,string second)
        {
            var session=runtime.Session;
            string keyDrop=CampaignKeys.Drop(bossId,key),relicDrop=CampaignKeys.Drop(bossId,relic);
            int Lock(string id)=>session.World.containers.Single(c=>c.id==id).lockLevel;
            evidence.stage="pair-drops-"+bossId;
            yield return Until(()=>InventorySource.Resolve(session.World,keyDrop)!=null &&
                InventorySource.Resolve(session.World,relicDrop)!=null);
            Require(CampaignBossLife.Dissolved(session.World.Find(bossId)) && Lock(first)>0 && Lock(second)>0,
                "Тайники открыты до подбора ключа или босс ещё жив "+bossId);
            // Both peers must see the loot before the first transaction removes it.
            var other=host?"guest":"host";
            File.WriteAllText(runtime.Options.Report+".boss-loot","ready");
            yield return Until(()=>File.Exists(Path.Combine(Path.GetDirectoryName(runtime.Options.Report),other+".json.boss-loot")));
            if(!host)yield return ClaimPairItem(keyDrop,"item:"+key);
            yield return Until(()=>Lock(first)==0 && Lock(second)==0);
            if(host)yield return ClaimPairItem(relicDrop,"item:"+relic);
        }

        static void PrepareFlyingPair(WorldState world)
        {
            foreach(var player in world.actors.Where(p=>p.player && p.connected))
            {
                GiveChiefLoadout(player,true);
                Require(Stimulants.Use(player.progression,"potion_fly",new System.Random(104)),"Нет полёта у "+player.id);
                player.revision++;
                WorldChanges.Mark(world,player);
            }
        }

        IEnumerator CrossRegions(bool host)
        {
            deadline=Time.unscaledTime+190;
            var session=runtime.Session;
            evidence.stage="region-map";
            upperRegion=File.ReadAllText(runtime.Options.Report+".region-pair").Trim();
            string start=upperRegion.Length==0?"sewer":upperRegion;
            if(host)
            {
                var world=session.ServerWorld;
                int seed=CanterPlatformProbe?CanterPlatformSeed:104;
                Require(world.seed==seed && !world.campaign.objectives.ContainsKey("storyStable"),"Ожидался новый мир с seed "+seed);
                if(CanterPlatformProbe)
                {
                    Require(start=="canter","Платформа находится в Кантерлоте.");
                    foreach(var player in world.actors.Where(p=>p.player && p.connected))
                    {
                        player.progression.skills["repair"]=2;
                        player.revision++;
                        WorldChanges.Mark(world,player);
                    }
                }
                if(MtnPairProbe || MinistryPairProbe)
                {
                    Require(start==(MtnPairProbe?"mane":"canter"),"Неверный участок перед сюжетным боем "+start);
                    PrepareFlyingPair(world);
                }
                PrepareRegion(world,start);
                if(CommandPairProbe)world.campaign.objectives.Add(CampaignEnclave.Home,new(){1,2});
                session.CommitWorld();
            }
            yield return Until(()=>WorldFactories.Find(session.World,start)!=null);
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
            yield return Cross(start);
            if(!host && start=="mane")yield return CheckManeVents();
            yield return Cross(null);
            Require(FactoryContentSources.LevelAdvice(session.World,session.LocalActor)==null,
                "Преждевременная рекомендация "+session.LocalActor.level);
            string second=WorldFactories.StageLevel(start,1);
            yield return Cross(second);
            yield return Cross(null);
            if(upperRegion.Length!=0)
            {
                string fork=session.LocalActor.level;
                if(host)yield return Until(()=>Together(fork));
                string story=WorldFactories.StoryPassage(second);
                string next=WorldFactories.NextRegion(second);
                yield return ConfirmAdvice(fork,story);
                if(CanterPlatformProbe)
                {
                    yield return Cross(next);
                    yield return Cross(null);
                    string drains=WorldFactories.NextRegion(next);
                    yield return Cross(drains);
                    yield return Until(()=>Together(drains));
                    var route=CanterPlatformTogether(host,drains);
                    yield return host?WithFortHealing(route):route;
                    yield break;
                }
                if(MtnPairProbe || MinistryPairProbe || CommandPairProbe)
                {
                    yield return Cross(story);
                    yield return Until(()=>Together(story));
                    if(CommandPairProbe)yield return WithFortHealing(CommandTogether(host));
                    else if(MtnPairProbe)yield return MtnTogether(host);
                    else yield return MinistryTogether(host);
                    yield break;
                }
                if(!host)yield return Until(()=>session.World.actors.Any(a=>a.player && a.connected && a.level==next));
                yield return Cross(host?next:story);
                if(start=="encl")
                {
                    // Entering the command post starts a conversation before the guest can open the handoff menu.
                    evidence.stage="region-comm-intro";
                    if(!host)yield return ReadPairLines("dialEncl3","RegionDialogue");
                    yield return Until(()=>session.World.campaign.Done("storyEncl",2) && !runtime.Hud.Dialogue.IsOpen);
                }
                yield return Until(()=>session.World.actors.Any(a=>a.player && a.connected && a.level==next) &&
                    session.World.actors.Any(a=>a.player && a.connected && a.level==story));
                CheckRegionWorld(session.World);
                Debug.Log($"RegionPair PASS {session.LocalActor.character} {fork} -> {session.LocalActor.level}");
                yield break;
            }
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
            yield return ConfirmAdvice(exit,"core");
            yield return Cross("core");
            yield return Until(()=>Together("core"));
            CheckRegionWorld(session.World);
            Debug.Log($"RegionPair PASS {session.LocalActor.character} {regionField} {regionTerminal}");
        }

        void CheckRegionWorld(WorldState world)
        {
            if(upperRegion.Length!=0)
            {
                string second=WorldFactories.StageLevel(upperRegion,1);
                string next=WorldFactories.NextRegion(second);
                string story=WorldFactories.StoryPassage(second);
                foreach(string level in new[]{upperRegion,second,next,story})
                    Require(world.factories.Count(entry=>entry.level==level)==1,"Нет единственной раскладки "+level);
                Require(world.actors.Single(a=>a.player && a.character=="pony-one").level==next &&
                    world.actors.Single(a=>a.player && a.character=="pony-guest").level==story,
                    "Потеряны разные ветки маршрута "+second);
                return;
            }
            foreach(string region in new[]{"sewer","sewer:stage:1","raiders","stable","stable:stage:1","core"})
                Require(world.factories.Count(entry=>entry.level==region)==1,"Нет единственной раскладки "+region);
            Require(world.campaign.Done("storyStable",2) && world.FindDoor(regionField)?.open==true &&
                FactorySecurity.Disabled(world,regionTerminal),"Потерян пульт, поле или задание "+regionTerminal);
        }

        void VerifyRegionTransfer()
        {
            var session=runtime.Session;
            if(CommandPairProbe)
            {
                VerifyCommand(session.Lobby.Startup.Selected.CreateLiveWorld());
                VerifyCommand(session.ServerWorld);
                CheckDepotAccess(session.ServerWorld,true);
                Debug.Log("CommandRestore PASS "+session.World.worldId);
                return;
            }
            if(MtnPairProbe || MinistryPairProbe)
            {
                System.Action<WorldState> verify=MtnPairProbe?VerifyMtn:VerifyMinistry;
                verify(session.Lobby.Startup.Selected.CreateLiveWorld());
                verify(session.ServerWorld);
                verify(session.World);
                Debug.Log((MtnPairProbe?"Mtn":"Ministry")+"Restore PASS "+session.World.worldId);
                return;
            }
            CheckRegionWorld(session.Lobby.Startup.Selected.CreateLiveWorld());
            CheckRegionWorld(session.ServerWorld);
            if(upperRegion.Length!=0)
            {
                string story=WorldFactories.StoryPassage(WorldFactories.StageLevel(upperRegion,1));
                Require(session.LocalActor.level==story,"Преемник вне "+story);
                Debug.Log($"RegionTransfer PASS {upperRegion} -> {story}");
                return;
            }
            Require(session.LocalActor.level=="core","Преемник вне центра Стойла.");
            Debug.Log($"RegionTransfer PASS {regionField} {regionTerminal}");
        }
    }
}
