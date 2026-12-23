using System;
using System.IO;
using Remains.Content;

namespace Remains.Domain
{
    // Quest.check remembers completed "us" objectives even after the supplies are consumed.
    [Serializable]
    public sealed class CryoTrial
    {
        public const string Id="testCryo",Offer="vendor_expl_quest2",Report="vendor_expl_quest3";
        public const string Grenade="item:cryogr",Mine="cryomine",CarriedMine="weapon:cryomine:grade:0",Cells="item:pcryo";
        public int grenadeKills,mineKills;
        public bool inStock;

        internal static bool Supply(string item)=>item is Cells or Grenade or CarriedMine or "item:cryomine";

        public static void Observe(CampaignState state,ActorState player,string item)
        {
            if(state?.cryo!=null && Supply(item))Observe(state,player);
        }

        internal static void Validate(CampaignCatalog.Quest task)
        {
            if(task.begin!=Offer || task.end!=Report || task.report!="vendor_expl" ||
                task.land!="random_stable" || task.skill!="explosives" || task.skillPoints!=9 ||
                task.steps.Length!=6 || task.steps[0] is not {count:100,optional:true,collect:"pcryo"} ||
                task.steps[1] is not {count:1,collect:"cryogr"} || task.steps[2] is not {count:1,collect:"cryomine"} ||
                task.steps[3] is not {count:5,collect:"kill_cryogr"} || task.steps[4] is not {count:5,collect:"kill_cryomine"} ||
                task.deposits?.Length!=2 || task.rewards?.Length!=2 || task.reputation!=3 ||
                task.deposits[0].key!="item:s_cryogr" || task.deposits[1].key!="item:s_cryomine" ||
                task.rewards[0].count!=2000 || task.rewards[1].key!="item:x37" || task.rewards[1].count!=4)
                throw new InvalidDataException("Проверьте этапы задания "+Id);
        }

        public void Validate(CampaignState state)
        {
            if(!state.objectives.ContainsKey(Id) || grenadeKills is <0 or >5 || mineKills is <0 or >5 ||
                state.Done(Id,4)!=(grenadeKills==5) || state.Done(Id,5)!=(mineKills==5) ||
                state.completed.Contains(Id)!=state.Done(Id,6) || inStock && !state.completed.Contains(Id))
                throw new InvalidDataException("Повреждён прогресс задания "+Id);
        }

        static void Observe(CampaignState state,ActorState player)
        {
            if(state?.cryo==null || state.completed.Contains(Id))return;
            var task=CampaignCatalog.Load().quests[Id];
            var stages=state.objectives[Id];
            for(int i=0;i<3;i++)
            {
                var stage=task.steps[i];
                if(stages.Contains(stage.number))continue;
                if(i==2?InventoryJournal.Count(player,CarriedMine,"item:cryomine")>=stage.count:CampaignOrders.Available(player,stage)==stage.count)
                    stages.Add(stage.number);
            }
        }

        public static bool RecordKill(CampaignState state,ActorState victim)
        {
            if(state?.cryo==null || victim.fatalCryoWeapon==null || !TrialProgress.IsDefeatedEnemy(victim) ||
                ProgressionCatalog.Original.DefeatExperience(victim)<=0)return false;
            string weapon=victim.fatalCryoWeapon;
            victim.fatalCryoWeapon=null;
            if(weapon is not (Grenade or Mine) || state.completed.Contains(Id))return false;
            var counter=state.cryo;
            var step=CampaignCatalog.Load().quests[Id].steps[weapon==Grenade?3:4];
            if(state.Done(Id,step.number))return false;
            int current=weapon==Grenade?++counter.grenadeKills:++counter.mineKills;
            if(current==step.count)state.objectives[Id].Add(step.number);
            return true;
        }

        static bool Ready(CampaignState state)=>state.cryo!=null && state.Done(Id,2) && state.Done(Id,3) &&
            state.Done(Id,4) && state.Done(Id,5) && !state.Done(Id,6);

        internal static HubTrade.Quote Quote(CampaignState state,CampaignCatalog.Quest task,bool active)
        {
            int progress=(state.Done(Id,2)?1:0)+(state.Done(Id,3)?1:0)+(state.cryo?.grenadeKills??0)+(state.cryo?.mineKills??0);
            return new HubTrade.Quote{quest=Id,id=task.rewards[^1].Definition,amount=active?1:0,
                required=task.steps[3].count+task.steps[4].count+2,delivered=progress,allowed=!active || Ready(state)};
        }

        internal static bool Submit(CampaignState state,ActorState actor,CampaignCatalog.Quest task,string operation,bool accepting)
        {
            if(state.pending.ContainsKey("hub") || state.completed.Contains(Id))return false;
            if(accepting)
            {
                if(!CampaignOrders.Accept(state,actor,Id,task,operation))return false;
                state.cryo=new CryoTrial();
                Observe(state,actor);
                state.pending.Add("hub",Offer);
                return true;
            }
            if(!Ready(state) || state.pending.ContainsValue(Report) ||
                !CampaignOrders.Grant(actor,operation,task.rewards))return false;
            state.pending.Add("hub",Report);
            return true;
        }

        internal static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog)
        {
            if(dialogue==Offer)return state.cryo!=null && !state.completed.Contains(Id);
            if(dialogue!=Report || !Ready(state))return false;
            CampaignOrders.Complete(state,Id,catalog.quests[Id]);
            return true;
        }
    }
}
