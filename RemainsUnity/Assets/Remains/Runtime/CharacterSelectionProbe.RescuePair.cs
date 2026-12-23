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
        bool RescueProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".rescue-pair");
        int rescueReputation;
        string[] rescueIds;

        IEnumerator RescueTogether(bool host)
        {
            deadline=Time.unscaledTime+165;
            evidence.stage="rescue-map";
            var session=runtime.Session;
            var rifle=OriginalWeaponIds.Runtime("autor",0);
            yield return PrepareRiflePair(host,FallsLevel,rifle);
            var root=FactoryContentSources.Require(session.World,FallsLevel).GetComponent<FactoryLevelRoot>();
            IEnumerator Read(string line,string marker)
            {
                evidence.stage="rescue-"+line;
                if(!host)
                {
                    var point=root.Objects.Single(p=>p.Source.Id==marker ||
                        p.Source.Params.TryGetValue("scr",out string key) && key==marker);
                    PlacePairPlayer(Approach(root,point,session.LocalActor));
                }
                yield return Until(()=>runtime.Hud.Dialogue.Current==line);
                if(line==FallsSprings.Butch)
                {
                    var focus=CampaignMeeting.Focus(session.World.campaign,session.LocalActor,line);
                    Require(host?!focus.HasValue:focus==session.World.Find(CampaignSearch.Butch).Position,
                        $"Камера встречи с Бучем, хост {host}, точка {focus}");
                }
                if(host)yield return ReadPairLines(line,"RescueRead");
                yield return Until(()=>!runtime.Hud.Dialogue.IsOpen && session.World.campaign.conversations.Contains(line));
            }
            yield return Read(CampaignCaptives.Intro,"raidersCapt");
            // Only the overseer's defeat is staged. Take the key from the body through the normal grant.
            evidence.stage="rescue-key";
            var overseer=session.World.Find(CampaignCaptives.Overseer);
            if(overseer.owner==session.LocalOwner && !overseer.down)
            {
                overseer.health=0;overseer.down=true;overseer.revision++;
                session.PublishActor(overseer);
            }
            yield return Until(()=>session.World.Find(CampaignCaptives.Overseer).down);
            if(!host)yield return ClaimPairItem(InventorySource.BodyId(CampaignCaptives.Overseer),"item:key_raiders");
            yield return Until(()=>session.World.campaign.raiderKey);
            yield return Read(FallsSprings.Approach,"CQCEktKvkxeibeea");
            yield return OpenCages(root,host);
            yield return Read(FallsSprings.Butch,"Y4p4ABcKPMFxeftl");
            yield return FightRiflePair(root,rifle,host,CampaignSearch.Butch);
            evidence.stage="rescue-note";
            if(!host)
            {
                yield return ClaimPairItem(InventorySource.BodyId(CampaignSearch.Butch),"item:sl_note1");
                yield return ReadPairLines("slNote1","RescueRead");
            }
            yield return Until(()=>session.World.campaign.conversations.Contains("slNote1"));
            VerifyRescue(session.World);
        }

        IEnumerator OpenCages(FactoryLevelRoot root,bool host)
        {
            var session=runtime.Session;
            var layout=FactoryContentSources.Security(session.World,FallsLevel);
            var cages=root.Objects.Where(p=>p.Source.Type=="remains:obj:captive")
                .OrderBy(p=>p.Id,System.StringComparer.Ordinal).ToArray();
            rescueIds=cages.Select(c=>c.Id).ToArray();
            Require(cages.Length==CampaignCaptives.Required,"Неверное число клеток "+cages.Length);
            rescueReputation=session.World.campaign.reputation;
            var start=session.LocalActor.progression;
            int xp=start.experience,points=start.skillPoints,rank=start.Level;
            for(int i=0;i<cages.Length;i++)
            {
                var cage=cages[i];
                evidence.stage="rescue-"+cage.Id;
                if(host==(i%2==1))
                {
                    PlacePairPlayer(Approach(root,cage,session.LocalActor));
                    yield return new WaitForSecondsRealtime(.25f);
                    var panel=layout.Panel(cage.Id).ForWorld(session.World);
                    Require(!panel.RequiresHold && panel.Available(session.World,session.LocalActor,root.Prepared.Physics),
                        "Клетка недоступна с общим ключом "+cage.Id);
                    session.RequestPanel(cage.Id,0);
                    session.RequestPanel(cage.Id,0);
                }
                int count=i+1;
                yield return Until(()=>session.World.campaign.freedCaptives?.Contains(cage.Id)==true);
                bool last=count==cages.Length;
                int expected=xp+count*500+(last?10000:0);
                yield return Until(()=>session.LocalActor.progression.experience>=expected);
                var actual=session.LocalActor.progression;
                Require(actual.experience==expected && actual.skillPoints==points+5*(actual.Level-rank)+(last?1:0) &&
                    session.World.campaign.reputation==rescueReputation+(last?5:0) &&
                    session.World.campaign.completed.Contains(CampaignCaptives.Id)==last,
                    $"{cage.Id}, опыт {actual.experience}/{expected}, ОН {actual.skillPoints}, репутация {session.World.campaign.reputation}");
            }
            Debug.Log($"RescueRewards PASS {session.LocalActor.character}, опыт {xp} → {session.LocalActor.progression.experience}, ОН {points} → {session.LocalActor.progression.skillPoints}, репутация +5.");
        }

        void VerifyRescue(WorldState world)
        {
            var state=world.campaign;
            Require(state.raiderKey && state.freedCaptives.SequenceEqual(rescueIds) && state.Done(CampaignCaptives.Id,1) &&
                state.completed.Count(q=>q==CampaignCaptives.Id)==1 && state.reputation==rescueReputation+5 &&
                state.conversations.Count(s=>s==FallsSprings.Butch)==1 && state.conversations.Count(s=>s=="slNote1")==1 &&
                !state.Done(CampaignSearch.Quest,3) && world.Find(CampaignSearch.Butch) is {down:true,health:0} &&
                world.Find(CampaignSearch.Butch+":reinforcement:0")?.actorType=="vortex",
                "Изменились освобождение пленников или результат боя с Бучем.");
        }

        void VerifyRestoredRescue()
        {
            var session=runtime.Session;
            VerifyRescue(session.Lobby.Startup.Selected.CreateLiveWorld());
            VerifyRescue(session.ServerWorld);
            VerifyRescue(session.World);
            Require(InventoryJournal.Count(session.LocalActor,"item:sl_note1")==1 &&
                InventoryJournal.Count(session.LocalActor,"item:key_raiders")==1,"Потерян ключ или записка");
            Debug.Log("RescueRestore PASS "+session.World.worldId);
        }
    }
}
