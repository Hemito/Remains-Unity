using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool LegionPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".legion-pair");

        static void SetLegionStart(CampaignState state)
        {
            // The council and the trip to Steelhooves precede the playable part of this test.
            state.objectives.Add("storyRanger",new(){4,7});
            state.objectives.Add("storyHome",new(){1});
            state.objectives.Add(CampaignAllies.Community,new(){1,2,3});
            state.conversations.AddRange(new[]{ZebraEncounter.Dialogue,"dialVelvet1","dialRanger9",
                "vendor_armor_help2",CouncilVisit.Invitation,CouncilVisit.Dialogue,"dialHelpCovert2"});
        }

        static bool LegionVault(WorldState world,bool unlocked)
        {
            var gates=world.doors.Where(d=>d.level=="hql" && d.campaignKey=="key_zebra").ToArray();
            var vault=world.containers.Single(c=>c.id==CampaignProgress.DocumentsSafe);
            return gates.Length==2 && gates.All(d=>d.switchLocked!=unlocked && d.Blocks) &&
                (!unlocked || vault.lockLevel==0) && vault.items.Count(i=>i.definition=="item:secret_doc")==1;
        }

        IEnumerator LegionTogether(bool host)
        {
            const string level="hql",boss=CampaignProgress.Centurion,quest=CampaignAllies.Community;
            deadline=Time.unscaledTime+180;
            evidence.stage="legion-map";
            var session=runtime.Session;
            var rifle=OriginalWeaponIds.Runtime("autor",0);
            yield return PrepareRiflePair(host,level,rifle);
            var room=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
            var commander=session.World.Find(boss);
            var gun=OriginalWeaponIds.Runtime("zebr",1);
            Require(commander is {actorType:"zebra5-zebr",down:false} && commander.weapon==gun &&
                commander.inventory.Count(i=>i.definition==gun)==1 && commander.inventory.Count(i=>i.definition=="item:key_zebra")==1 &&
                !commander.inventory.Any(i=>i.definition==OriginalWeaponIds.Runtime("zebr",0)) && LegionVault(session.World,false),
                $"Снаряжение Центуриона или хранилище, {commander?.actorType}, {commander?.weapon}");
            if(!host)
            {
                var zone=room.Objects.Single(o=>o.Source.Params.TryGetValue("scr",out string key) && key=="hqlIn");
                PlacePairPlayer(Approach(room,zone,session.LocalActor));
            }
            yield return Until(()=>session.World.campaign.Done(quest,4));
            if(!host)
            {
                yield return CrossLegion("hql:6,0:3phfc7RUuYjqbf6S","hql:back:1");
                yield return CrossLegion("hql:back:1:6,1:CuuwSlgWb6IZRrBk","hql");
            }
            else yield return Until(()=>session.World.actors.Any(p=>p.player && p.character=="pony-guest" && p.level=="hql" && p.x>230 && p.y<20));
            room=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
            yield return FightRiflePair(room,rifle,host,boss);
            evidence.stage="legion-key";
            yield return Until(()=>session.World.campaign.Done(quest,5));
            if(!host)
            {
                Require(LegionVault(session.World,false),"Замки сняты до получения ключа.");
                yield return ClaimPairItem(InventorySource.BodyId(boss),"item:key_zebra");
            }
            yield return Until(()=>LegionVault(session.World,true));
            Require(!CampaignAllies.CanReport(session.World.campaign),"Задание зачтено без документов.");
            Debug.Log("LegionVault PASS "+session.LocalActor.id);
        }

        IEnumerator CrossLegion(string id,string destination)
        {
            evidence.stage="legion-"+id;
            var session=runtime.Session;
            var point=session.Travel.Find(id,session.LocalActor.level);
            Require(point!=null && point.destination==destination,"Нет выхода "+id);
            PlacePairPlayer(point.requiresOverlap?new Vector2(point.Bounds.center.x,point.Bounds.yMin):point.Arrival);
            yield return Until(()=>point.Rejection(session.LocalActor)==null);
            if(point.checkpointCode!=null)
            {
                yield return Until(()=>CampaignCheckpoints.Status(session.World.campaign,session.LocalActor.id,point)!=CampaignCheckpoints.Phase.Closed);
                if(!point.CanSelect(session.World,session.LocalActor))
                {
                    var station=session.Travel.Points(point.level).Single(p=>p.kind==TravelPointKind.Checkpoint && p.checkpointCode==point.checkpointCode);
                    session.Travel.RequestVia(station.id);
                    yield return Until(()=>!session.Travel.Pending && point.CanSelect(session.World,session.LocalActor));
                }
            }
            if(point.holdSeconds>0)yield return new WaitForSecondsRealtime((float)point.holdSeconds);
            session.Travel.RequestVia(id,point.holdSeconds);
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending && session.LocalActor.level==destination);
            Debug.Log($"LegionTravel PASS {id} -> {destination} {session.LocalActor.Position}");
        }

        IEnumerator FinishLegion()
        {
            deadline=Time.unscaledTime+130;
            evidence.stage="legion-documents";
            var session=runtime.Session;
            const string vault=CampaignProgress.DocumentsSafe;
            foreach(var world in new[]{session.Lobby.Startup.Selected.CreateLiveWorld(),session.ServerWorld,session.World})
            {
                var boss=world.Find(CampaignProgress.Centurion);
                Require(boss.down && !boss.inventory.Any(i=>i.definition=="item:key_zebra") &&
                    world.campaign.Done(CampaignAllies.Community,5) && !CampaignAllies.CanReport(world.campaign) &&
                    LegionVault(world,true),"Изменилось состояние штаба после передачи мира.");
            }
            Require(InventoryJournal.Count(session.LocalActor,"item:key_zebra")==1,"Ключ утрачен при передаче.");
            var safe=session.ServerWorld.containers.Single(c=>c.id==vault);
            if(safe.AlarmArmed)
            {
                // Same assistance as the solo route. Neither the key nor the contents are granted here.
                FactoryPanel.AttachedTo(session.ServerWorld,"hql",vault).ClearProtection(session.ServerWorld);
                session.CommitWorld();
                yield return Until(()=>!session.World.containers.Single(c=>c.id==vault).AlarmArmed);
                Debug.Log("LegionAlarm пропущено снятие сигнализации сейфа.");
            }
            yield return ClaimPairItem(vault,"item:secret_doc");
            Require(CampaignAllies.CanReport(session.World.campaign) &&
                !session.World.containers.Single(c=>c.id==vault).items.Any(i=>i.definition=="item:secret_doc"),
                "Нет документов для Аскари.");
            var exit=session.Travel.Points("hql").Where(p=>p.requiresOverlap && p.destination=="hub")
                .OrderBy(p=>p.Distance(session.LocalActor)).First();
            yield return CrossLegion(exit.id,"hub");
            evidence.stage="legion-report";
            var map=session.Travel.Find("original:hub:worldMap","hub");
            PlacePairPlayer(map.Arrival);
            session.Travel.RequestRegion(map.id,CouncilVisit.Level);
            yield return Until(()=>session.LocalActor.level==CouncilVisit.Level && !session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            var village=FactoryContentSources.Require(session.World,CouncilVisit.Level).GetComponent<FactoryLevelRoot>();
            foreach(var npc in new[]{"askari2","velvet"})
            {
                string line=npc=="askari2"?"dialHelpCovert3":"dialHelpCovert4";
                var point=village.Objects.Single(p=>p.Source.Params.TryGetValue("npc",out var id) && id==npc);
                PlacePairPlayer(Approach(village,point,session.LocalActor));
                yield return Until(()=>runtime.Hud.Dialogue.Current==line);
                Capture("legion-"+npc);
                yield return ReadPairLines(line,"LegionReport");
                yield return Until(()=>!runtime.Hud.Dialogue.IsOpen);
            }
            var state=session.ServerWorld.campaign;
            Require(state.completed.Contains(CampaignAllies.Community) && state.Done("storyHome",2) &&
                state.objectives.ContainsKey("storyEncl"),"Нет перехода к Анклаву.");
            Debug.Log("LegionRestore PASS "+session.ServerWorld.worldId);
        }
    }
}
