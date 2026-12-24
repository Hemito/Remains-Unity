using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignOrderChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Поручение торговца "+context);
        }

        public static void Run()
        {
            CosmeticCatalog.Load();Anatomy.Load();WeaponCatalog.Load();
            var catalog=CampaignCatalog.Load();
            var hub=RoomLayout.Load("hub");
            var point=hub.stations.First(HubTrade.Available);
            var world=new WorldState();
            var player=new ActorState{id="buyer",owner="collector",player=true,connected=true,health=100,
                level="hub",weaponInventoryVersion=1,progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
            world.actors.Add(player);
            HubTrade.Quote[] Rows()=>hub.stations.Where(HubTrade.Available).GroupBy(s=>s.kind).Select(group=>group.First())
                .SelectMany(station=>HubTrade.Offers(player,TradePage.Orders,world,station)).Where(r=>r.quest!=null && catalog.quests[r.quest].collection && !catalog.quests[r.quest].delivery && !r.quest.StartsWith("collectPaints",StringComparison.Ordinal)).ToArray();
            HubTrade.Quote Row(string id)=>Rows().Single(q=>q.quest==id);
            bool Give(string key,string id)=>HubTrade.TryCommit(world,player,point,hub,key,id);
            int Count(string key)=>InventoryJournal.Count(player,key);
            void Reload()
            {
                world=StateJson.Copy(world);
                player=world.Find("buyer");
            }
            Check(Rows().Length==0,"Свободная игра");
            world.campaign=new CampaignState();
            hub=RoomLayout.Load("hub",world);
            void Visit(string vendor)
            {
                point=hub.stations.First(s=>s.kind==(vendor??"work"));
                player.Position=new Vector2(point.x,point.y);
            }
            Visit(null);
            Check(Rows().Length==4,"До открытия лагеря");
            player.progression.skills["explosives"]=14;
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(14)-1;
            Check(Rows().Length==7,"Уровень 14 без доступа к Мэйнхэттену");
            player.progression.experience++;
            Check(Rows().Length==10,"Уровень 15 без доступа к Мэйнхэттену");
            player.progression=new CharacterProgression();
            world.campaign.objectives.Add("storyStable",new(){1});
            Check(Rows().Length==5 && Row("collectFishfat")!=null,"Лагерь рейдеров");
            world.campaign.objectives["storyStable"].Add(2);
            Check(Rows().Length==7,"Стойло");
            world.campaign.objectives.Add("storyMane",new(){1});
            Check(Rows().Length==9,"Мэйнхэттен");
            player.progression.skills["explosives"]=13;
            Check(Rows().Length==9,"Недостаточный навык взрывчатки");
            player.progression.skills["explosives"]=14;
            string gated=Row("collectSpgren").key;
            player.progression.skills["explosives"]=13;
            Check(!Give(gated,"below-skill"),"Смена навыка после предложения");
            player.progression.skills["explosives"]=14;
            var trialItems=CampaignTrialOrders.Collect();
            foreach(string id in Rows().Select(q=>q.quest))
            {
                var task=catalog.quests[id];
                Visit(CampaignOrders.Vendor(task));
                string accept=Row(id).key;
                Check(Give(accept,id+"-accept") && !Give(accept,id+"-retry") && (task.begin==null?!Row(id).allowed:Rows().Length==0),id+" принятие");
                Reload();
                if(task.begin!=null)
                {
                    Check(CampaignProgress.Finish(world.campaign,"hub",task.begin,catalog,out _) &&
                        !CampaignProgress.Finish(world.campaign,"hub",task.begin,catalog,out _),id+" начало");
                    Reload();
                }
                foreach(var step in task.steps.Where(s=>s.collect!=null))
                {
                    Check(!Give(Row(id).key,id+"-incomplete"),id+" неполный набор");
                    string definition=CampaignOrders.Definition(step);
                    bool sourced=id is "collectScrew" or "collectRecipes" or "collectSpgren" or "collectBlaster" or "collectNitro";
                    if(sourced)
                    {
                        Check(InventoryJournal.Count(trialItems,definition)==step.count,id+" количество "+definition);
                        foreach(var stack in trialItems.inventory.Where(i=>i.definition==definition))
                            InventoryStacks.Add(player,StateJson.Copy(stack));
                    }
                    else
                    {
                        var item=SharedInventory.Create(definition,step.count);
                        if(step.weapon)item.weaponState=new WeaponItemState{conditionFraction=.8f,rounds=1};
                        InventoryStacks.Add(player,item);
                    }
                }
                int rep=world.campaign.reputation;
                var before=task.rewards.ToDictionary(r=>r.key,r=>Count(r.Definition));
                string key=Row(id).key;
                Check(Give(key,id+"-report") && !Give(key,id+"-duplicate"),id+" сдача");
                Reload();
                foreach(var step in task.steps.Where(s=>s.collect!=null))
                    Check(Count(CampaignOrders.Definition(step))==(step.consume?0:step.count),id+" списание "+step.collect);
                foreach(var reward in task.rewards)
                    Check(Count(reward.Definition)==before[reward.key]+reward.count,id+" награда "+reward.key);
                if(task.end!=null)
                    Check(CampaignProgress.Finish(world.campaign,"hub",task.end,catalog,out _) &&
                        !CampaignProgress.Finish(world.campaign,"hub",task.end,catalog,out _),id+" разговор");
                Check(world.campaign.completed.Contains(id) && world.campaign.reputation==rep+task.reputation &&
                    task.steps.All(s=>world.campaign.Done(id,s.number)),id+" завершение");
            }
            Check(Rows().Length==0 && HubTrade.Caps(player)==9500 && Count("grenade")==6 && WeaponCatalog.IsGrenade("grenade") && Count("item:bcell")==70,
                "Общий итог выдачи");
            var recipes=CraftingCatalog.Load();
            Check(recipes.Find("item:s_spgren")!=null && recipes.Find("item:s_balemine")!=null,"Обе схемы подрывника на верстаке");
            Visit(CampDialogue.Armourer);
            HubTrade.Quote Sapper()=>HubTrade.Offers(player,TradePage.Buy,world,point).SingleOrDefault(q=>q.id==CampaignOrders.SapperArmor);
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(4);
            Check(Sapper()==null,"Броня до пополнения запасов");
            CampaignSupply.Refill(world.campaign);
            Reload();
            world.campaign.Validate();
            player.progression.experience--;
            Check(Sapper()==null,"Броня до уровня 5");
            player.progression.experience++;
            Check(Sapper() is {caps:3500,stock:1,allowed:true} && Give(Sapper().key,"sapper") &&
                Sapper()==null && player.inventory.Single(i=>i.definition==CampaignOrders.SapperArmor).armorDurability==5000,
                "Покупка брони сапёра");
            Debug.Log("CampaignOrderChecks PASS 10, обе схемы подрывника, броня сапёра после пополнения.");
            DeliveryChecks.Run(trialItems);
        }
    }
}
