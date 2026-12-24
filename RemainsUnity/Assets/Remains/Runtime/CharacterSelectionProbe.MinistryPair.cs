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
        bool MinistryPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".ministry-pair");
        const string MinistryBoss=CampaignProgress.Mchavi;
        static bool MinistryHasDrops(WorldState world)=>InventorySource.Resolve(world,CampaignKeys.Drop(MinistryBoss,"key_necr"))!=null ||
            InventorySource.Resolve(world,CampaignKeys.Drop(MinistryBoss,"blackbook"))!=null;

        IEnumerator MinistryCloud(bool host)
        {
            evidence.stage="ministry-cloud";
            var session=runtime.Session;
            ActorState Visitor()=>session.World.Find("player:pony-guest");
            string Contact()=>Visitor().resolvedAttacks.FirstOrDefault(id=>id.StartsWith("pink:",System.StringComparison.Ordinal));
            if(!host)
            {
                var room=FactoryContentSources.Require(session.World,"minst").GetComponent<FactoryLevelRoot>();
                var field=room.Prepared.Physics.pinkClouds;
                var entry=Visitor().Position;
                var cloud=room.Objects.First(p=>p.Source.Type==PinkCloudField.Type && p.Room!=field.RoomAt(entry));
                float health=Visitor().health;
                Require(Contact()==null,"До проверки гость уже получил урон Облака.");
                PlacePairPlayer(cloud.Position);
                float elapsed=0;
                while(Contact()==null && elapsed<10)
                {
                    yield return null;
                    elapsed+=Time.deltaTime;
                }
                Require(Contact()!=null && Visitor().health<health && !Visitor().down,
                    $"Нет урона Облака у {cloud.Id}, здоровье {health} → {Visitor().health}, время {elapsed:F2}.");
                PlacePairPlayer(entry);
            }
            yield return Until(()=>Contact()!=null);
            Debug.Log($"MinistryCloud PASS {Contact()} health={Visitor().health}");
            // Restore the test shooter on the authority too. The guest cannot heal old organ injuries by publishing damage.
            if(host)
            {
                var injured=session.ServerWorld.Find(Visitor().id);
                RestoreTestShooter(injured);
                injured.revision++;
                WorldChanges.Mark(session.ServerWorld,injured);
                session.CommitWorld();
            }
            else RestoreTestShooter(Visitor());
        }

        IEnumerator MinistryTogether(bool host)
        {
            deadline=Time.unscaledTime+150;
            var session=runtime.Session;
            var rifle=OriginalWeaponIds.Runtime("autor",0);
            yield return EquipPairRifle(rifle);
            yield return MinistryCloud(host);
            evidence.stage="ministry-entry";
            if(host)ApproachPairMarker("canterStory2");
            yield return Until(()=>session.World.campaign.Done("storyCanter",3));
            var gate=session.Travel.Points("minst").Single(p=>p.destination==CampaignProgress.MinistryHall &&
                p.id.EndsWith("slpcRdKwQHo7isLk",System.StringComparison.Ordinal));
            yield return CrossPairGate(gate);
            yield return PairMeeting(host,"dialMinst1","canterStory3");
            var hall=FactoryContentSources.Require(session.World,CampaignProgress.MinistryHall).GetComponent<FactoryLevelRoot>();
            var store=session.World.doors.Single(d=>d.level=="minst" && d.campaignKey=="key_necr");
            Require(store.switchLocked && store.Blocks && !store.CanInteract &&
                session.World.Find(MinistryBoss) is {down:false,actorType:"bossnecr"} boss &&
                boss.creature?.secondPhase!=true && !MinistryHasDrops(session.World),"Неверное начало боя в Министерстве.");
            int sounds=runtime.MchaviSounds,blasts=0,rises=0,casts=0;
            string suffix=":"+session.World.worldId+":"+MinistryBoss+":";
            void Observe(Remains.Presentation.ExplosionVisual effect)
            {
                if(effect.name.Contains("necrblast2"+suffix))rises++;
                if(effect.name.Contains("necrblast3"+suffix))casts++;
                if(effect.name.Contains("necrblast"+suffix))blasts++;
            }
            runtime.Explosions.Created+=Observe;
            try
            {
                yield return FightRiflePair(hall,rifle,host,MinistryBoss);
                deadline=Time.unscaledTime+100;
                evidence.stage="ministry-dismiss";
                yield return Until(()=>session.World.campaign.summons?.children.Count==0);
                Require(session.World.FindDoor(store.id) is {switchLocked:true,CanInteract:false},"Склад доступен до ключа.");
                yield return SplitBossDrops(host,MinistryBoss,"key_necr","blackbook",CampaignKeys.MinistrySafe,CampaignKeys.MinistryCase);
                Require(session.World.FindDoor(store.id) is {CanInteract:true,Blocks:true,Locked:false},"Ключ не снял замок склада.");
                yield return PairMeeting(host,"dialMinst2");
                yield return PairMeeting(host,"dialMinst3","minstComm");
                Require(rises==1 && casts>0 && blasts==1 && runtime.MchaviSounds==sounds+1,
                    $"Эффекты Мчави, подъём {rises}, серии {casts}, финал {blasts}, звуки {runtime.MchaviSounds-sounds}.");
                Debug.Log($"MinistryLoot PASS effects={blasts} sounds={runtime.MchaviSounds-sounds} rises={rises} casts={casts}");
            }
            finally{runtime.Explosions.Created-=Observe;}
            yield return CrossPairGate(session.Travel.Find(gate.arrivalPoint,CampaignProgress.MinistryHall));
            yield return CrossPairGate(session.Travel.Find("minst:entrance:hub-exit","minst"));
            VerifyMinistry(session.World);
            Debug.Log("MinistryExit PASS "+session.LocalActor.id);
        }

        static void VerifyMinistry(WorldState world)
        {
            var story=world.campaign;
            var boss=world.Find(MinistryBoss);
            Require(CampaignBossLife.Dissolved(boss) && boss.creature.necromancer.curseCount>0 &&
                story.summons is {processed:>0,children:{Count:0}} && !MinistryHasDrops(world) &&
                story.completed.Contains("storyCanter") && story.Done("storyHome",1) && story.objectives.ContainsKey("storyRanger"),
                "Потерян исход боя в Министерстве или задание рейнджеров.");
            foreach(var line in new[]{"dialMinst1","dialMinst2","dialMinst3"})
                Require(story.conversations.Count(s=>s==line)==1,"Потеря или повтор диалога "+line);
            Require(world.containers.Single(c=>c.id==CampaignKeys.MinistrySafe).lockLevel==0 &&
                world.containers.Single(c=>c.id==CampaignKeys.MinistryCase).lockLevel==0,"Тайники Министерства снова закрыты.");
        }
    }
}
