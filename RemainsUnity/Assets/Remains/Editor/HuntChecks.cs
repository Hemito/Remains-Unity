using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class HuntChecks
    {
        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();ArmorProtectionCatalog.Load();
            var rules=RoomTrialCatalog.Load();
            var missing=CampaignCatalog.Load().huntsByTrial.Keys.ToHashSet();
            for(int seed=104;seed<116 && missing.Count>0;seed++)
            {
                var world=NewGameWorld.Create(seed,WorldMode.StorySkipIntro);
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                var plant=WorldFactories.Find(world,WorldFactories.Level(0));
                var sewer=FactoryPreparation.CreateRegion(world,"sewer");
                try
                {
                    foreach(var stored in new[]{plant,sewer})
                    {
                        var layout=FactoryLayoutReader.Read(stored.layout,stored.level);
                        rules.Prepare(layout);
                        foreach(var gate in layout.Cells.Where(c=>c.TrialId!=null && missing.Remove(c.TrialId)))
                        {
                            var level=RoomTrialCatalog.Level(stored.level,gate);
                            FactoryContentSources.Prepare(world,level);
                            var room=FactoryContentSources.Require(world,level);
                            RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                            CheckRoom(StateJson.Copy(world),level,room.GetComponent<FactoryLevelRoot>());
                        }
                    }
                }
                finally{FactoryContentSources.Clear();}
            }
            if(missing.Count>0)throw new InvalidOperationException("Не найдены цели "+string.Join(",",missing));
        }

        static void CheckRoom(WorldState world,string level,FactoryLevelRoot root)
        {
            var catalog=CampaignCatalog.Load();
            NamedOpponentChecks.CheckRoom(world,root);
            string trial=world.trials[level].id,id=catalog.huntsByTrial[trial];
            var task=catalog.quests[id];
            void Check(bool success,string error)
            {
                if(!success)throw new InvalidOperationException($"Охота {id}, {level}. {error}");
            }
            var hub=RoomLayout.Load("hub",world);
            var point=hub.stations.First(s=>s.kind==(CampaignOrders.Vendor(task)??"work"));
            var position=new Vector2(point.x,point.y);
            ActorState Visitor(string name)
            {
                var actor=new ActorState{id=name,owner=name,player=true,connected=true,health=100,anatomy="pony",
                    level="hub",weaponInventoryVersion=1,progression=new CharacterProgression(),Position=position};
                world.actors.Add(actor);
                return actor;
            }
            var player=Visitor("hunter");
            var partner=Visitor("guest");
            HubTrade.Quote Row(string key)=>HubTrade.Offers(player,TradePage.Orders,world,point).SingleOrDefault(r=>r.quest==key);
            bool Give(string key,string op)=>HubTrade.TryCommit(world,player,point,hub,key,op);
            int Count(ActorState actor,string key)=>actor.inventory.Where(i=>i.definition==key).Sum(i=>i.count);
            if(trial=="pit")
            {
                Check(Row(id)==null,"Заказ доступен до лагеря");
                world.campaign.objectives.Add("storyStable",new(){1});
            }
            if(trial=="bloat_breeding")
            {
                var employer=hub.stations.Single(p=>p.kind==CampDialogue.Demolitions);
                player.Position=new Vector2(employer.x,employer.y);
                var ants=HubTrade.Offers(player,TradePage.Orders,world,employer).Single(q=>q.quest==CampaignHunts.Ants);
                Check(HubTrade.TryCommit(world,player,employer,hub,ants.key,"manual") &&
                    CampaignProgress.Finish(world.campaign,"hub",CampaignHunts.AntOffer,catalog,out _) &&
                    Count(player,"item:dinamit")==10,"Разговор и аванс");
            }
            if(trial=="pit")Check(Give(Row(id).key,"start"),"Приём заказа");
            if(task.victim==null)
            {
                var placement=root.Objects.Single(p=>p.Source.Type=="remains:obj:area");
                var rect=FactoryMechanismAdapter.AreaCells(placement.Room,placement.Source);
                Vector2 center=root.Offset(placement.Room)+rect.center*(float)root.Prepared.Grid.Level.Cell;
                player.level=partner.level=level;
                partner.Position=center;
                player.Position=center+Vector2.right*15;
                var controls=FactoryContentSources.CreateTrialControls(world);
                controls.Step(new[]{player,partner},_=>0);
                player.Position=center;
                controls.Step(new[]{player,partner},_=>1);
                Check(Count(partner,"item:dinamit")== (trial=="ant_breeding"?10:0) &&
                    Count(player,"item:dinamit")+Count(partner,"item:dinamit")==10 &&
                    !world.campaign.pending.ContainsKey("hub") && world.campaign.objectives.ContainsKey(CampaignHunts.Ants),"Аванс группы");
                if(id==CampaignHunts.Bloats)Check(world.campaign.Done(id,1),"Рассадник не обнаружен");
                player.Position=position;
                player.level="hub";
            }
            int expected=0;
            foreach(string target in world.trials[level].remaining.Keys.OrderBy(k=>k.EndsWith(":pitU4")).ToArray())
            {
                var mob=world.Find(target);
                Check(mob!=null && !TrialProgress.RecordDefeat(world,mob,0),"Живая цель "+target);
                mob.health=0;mob.down=true;
                bool credit=task.victim==null || target==level+":0,0:"+task.victim;
                Check(TrialProgress.RecordDefeat(world,mob,1,out bool changed) && changed==credit &&
                    !TrialProgress.RecordDefeat(world,mob,2),"Повторная смерть "+target);
                if(credit)expected++;
                world=StateJson.Copy(world);
                world.campaign.Validate();
                player=world.Find("hunter");
                Check(CampaignHunts.Count(world.campaign,id,task)==expected,"Счётчик после загрузки");
                if(expected<task.targetCount)Check(!Row(id).allowed && !Give(Row(id).key,"early"),"Досрочная награда");
            }
            if(trial=="lair")Check(world.campaign.Done(id,1),"Запись об убийстве без предварительного разговора");
            var report=Row(id);
            Check(report.allowed && Give(report.key,"report") && !Give(report.key,"duplicate") && Row(id)==null,"Сдача");
            var saved=StateJson.Copy(world);
            saved.campaign.Validate();
            Check(saved.campaign.completed.Contains(id) && saved.campaign.reputation==task.reputation,"Репутация");
            foreach(var reward in task.rewards)
                Check(Count(saved.Find("hunter"),reward.Definition)==reward.count,"Награда "+reward.Definition);
            if(trial=="pit")
            {
                var weapon=player.inventory.Single(i=>i.definition=="weapon:pp127mm:grade:1");
                Check(weapon.weaponState.conditionFraction is >=.60 and <=.85 && weapon.weaponState.rounds==0,"Износ оружия");
            }
            Debug.Log($"HuntChecks PASS {id} {expected}");
        }
    }
}
