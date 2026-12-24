using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;

namespace Remains.Runtime
{
    // One ledger across vendors. Supplies, travel and confirmed combat events are fixtures.
    // Individual encounter and trade checks exercise the upstream sources.
    internal static class ReputationProbe
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Репутация кампании. "+context);
        }

        // Only the isolated pair smoke uses a live campaign. The stand-in's inventory
        // and progression never enter the world. The editor continues from a copy after each award.
        internal static CampaignState Earn(CampaignState state,bool reload)
        {
            var catalog=CampaignCatalog.Load();
            Check(state.reputation==0 && !state.objectives.ContainsKey("storyMane"),"Нужна новая тестовая кампания");
            var actor=new ActorState{id="reputation",owner="test",player=true,connected=true,health=100,
                level="hub",weaponInventoryVersion=1,progression=new CharacterProgression()};
            actor.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(24);
            actor.progression.skills["explosives"]=14;
            actor.progression.skills["science"]=9;
            state.objectives.Add("storyMane",new(){1});
            void Save()
            {
                state.Validate();
                if(reload)state=StateJson.Copy(state);
                state.Validate();
                Check(state.reputation==state.completed.Sum(id=>catalog.quests[id].reputation),"Сумма после загрузки");
            }
            void Talk(string level)
            {
                if(state.pending.TryGetValue(level,out var dialogue))
                    Check(CampaignProgress.Finish(state,level,dialogue,catalog,out _),dialogue);
            }

            var contracts=catalog.quests.Where(p=>p.Value.collection || p.Value.hunt!=null || p.Key==CryoTrial.Id)
                .OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray();
            foreach(var (id,task) in contracts)
            {
                string level=actor.level=CraftingStation.VendorLevel(task.report)??"hub";
                HubTrade.Quote Offer()
                {
                    var rows=new List<HubTrade.Quote>();
                    CampaignOrders.List(state,actor,rows.Add,CampaignOrders.Vendor(task));
                    return rows.SingleOrDefault(r=>r.quest==id);
                }
                void HandIn(string op)
                {
                    var row=Offer();
                    Check(row?.allowed==true && CampaignOrders.Submit(state,actor,row,id+op),id+op);
                    Talk(level);
                }
                HandIn("-accept");
                if(task.hunt!=null)
                {
                    if(id==CampaignHunts.Bloats)CampaignHunts.Enter(state,actor,true);
                    for(int i=0;i<task.targetCount;i++)
                        Check(CampaignHunts.Defeated(state,task.hunt,"trial","trial:0,0:"+(task.victim??i.ToString())),id);
                }
                else if(id==CryoTrial.Id)
                {
                    foreach(var weapon in new[]{CryoTrial.Grenade,"item:cryomine"})
                    {
                        InventoryStacks.Add(actor,SharedInventory.Create(weapon,1));
                        CryoTrial.Observe(state,actor,weapon);
                    }
                    foreach(var weapon in new[]{CryoTrial.Grenade,CryoTrial.Mine})
                        for(int i=0;i<5;i++)
                            Check(CryoTrial.RecordKill(state,new ActorState{actorType="bloat1",anatomy="bloat1",
                                down=true,health=0,fatalCryoWeapon=weapon}),weapon);
                }
                else
                {
                    if(task.visit!=null)state.objectives[id].Add(1);
                    foreach(var step in task.steps.Where(s=>s.collect!=null && !s.optional))
                    {
                        var item=SharedInventory.Create(CampaignOrders.Definition(step),step.count);
                        if(step.weapon)item.weaponState=new WeaponItemState{conditionFraction=.8f,rounds=1};
                        InventoryStacks.Add(actor,item);
                    }
                }
                HandIn("-report");
                Save();
                Check(state.completed.Contains(id) && Offer()==null,id+" после отчёта");
            }
            Check(state.reputation==62,"Заказы "+state.reputation);
            actor.level="hub";
            Check(LostPistol.Order(state,actor)?.allowed==true && LostPistol.Submit(state,actor,"lost-start",true),"Заказ оружейника");
            Talk(actor.level);
            var gun=SharedInventory.Create(LostPistol.Pistol,1);
            gun.weaponState=new WeaponItemState{conditionFraction=.8f,rounds=0};
            InventoryStacks.Add(actor,gun);
            Check(LostPistol.Order(state,actor)?.allowed==true && LostPistol.Submit(state,actor,"lost-end",false),"Возврат пистолета");
            Talk(actor.level);
            Save();
            Check(state.reputation==65,"Пистолет");
            state.pending.Add(CampaignCaptives.Level,CampaignCaptives.Intro);
            Talk(CampaignCaptives.Level);
            for(int i=0;i<CampaignCaptives.Required;i++)
            {
                Check(!CampaignFinal.GoodEnding(state.reputation),"Ранний финал");
                string captive=CampaignCaptives.Level+":rescue:"+i;
                Check(CampaignCaptives.Rescue(state,captive).experience>0 &&
                    CampaignCaptives.Rescue(state,captive).experience==0,captive);
                Save();
            }
            Check(state.reputation==70 && CampaignFinal.GoodEnding(state.reputation),"Порог хорошей концовки");
            return state;
        }
    }
}
