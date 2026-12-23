using System;
using System.IO;
using Remains.Content;

namespace Remains.Domain
{
    internal static class AutoDocRepair
    {
        public const string Id="repairAutoDoc",Service="repair";
        public const string Offer="vendor_medic_quest1",Report="vendor_medic_quest2";
        public const string Novice="rblAutoDocR1",Inspect="rblAutoDocR2",Missing="rblAutoDocR3",
            Repaired="rblAutoDocR4",Expert="rblAutoDocR5";
        public static bool Dialogue(string id)=>id is Offer or Report or Novice or Inspect or Missing or Repaired or Expert;
        public static bool Repeatable(string id)=>id is Novice or Missing;
        public static bool Broken(CampaignState state)=>state!=null && !state.Done(Id,1);

        public static void Validate(CampaignCatalog.Quest task)
        {
            if(task.begin!=Offer || task.end!=Report || task.steps.Length!=2 || task.parts is not {Length:11} ||
                task.rewards is not {Length:1} || task.rewards[0].key!=AutoDoc.Gel)
                throw new InvalidDataException("Проверьте поручение Дока Сепсиса "+Id);
            var ids=new System.Collections.Generic.HashSet<string>();
            foreach(var part in task.parts)
            {
                if(!ids.Add(part.collect) || part.count<=0 || !part.consume)
                    throw new InvalidDataException("Неверная деталь АвтоДока "+part.collect);
                ExportedContentCatalog.Load().Require(CampaignOrders.Definition(part));
            }
        }

        public static HubTrade.Quote Quote(CampaignState state)
        {
            bool active=state.objectives.ContainsKey(Id),ready=!Broken(state);
            return new HubTrade.Quote{quest=Id,id=AutoDoc.Gel,amount=active?1:0,required=1,
                delivered=ready?1:0,allowed=!active || ready};
        }

        static bool Start(CampaignState state)
        {
            if(state.pending.ContainsKey("hub") || !state.objectives.TryAdd(Id,new()))return false;
            state.pending.Add("hub",Offer);
            return true;
        }

        public static bool Submit(CampaignState state,ActorState actor,string operation,bool accepting)
        {
            if(accepting)return Start(state);
            var task=CampaignCatalog.Load().quests[Id];
            if(Broken(state) || state.completed.Contains(Id) || state.pending.ContainsKey("hub") ||
                !CampaignOrders.Grant(actor,operation,task.rewards))return false;
            state.pending.Add("hub",Report);
            return true;
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog)
        {
            if(!state.objectives.ContainsKey(Id) || state.completed.Contains(Id))return false;
            if(dialogue==Report)
            {
                if(Broken(state))return false;
                CampaignOrders.Complete(state,Id,catalog.quests[Id]);
                return true;
            }
            return dialogue is Repaired or Expert ? !Broken(state) : Broken(state);
        }

        // NPC.repair: first contact, diagnosis, then an atomic hand-in or a rank-five repair.
        public static bool TryRepair(CampaignState state,ActorState actor,string operation)
        {
            if(!Broken(state) || state.pending.ContainsKey("hub"))return false;
            if(!state.objectives.ContainsKey(Id))return Start(state);
            int rank=ProgressionCatalog.Original.SkillRank(actor.progression,"repair");
            string dialogue;
            if(rank<2)dialogue=Novice;
            else if(rank>=5)dialogue=Expert;
            else if(!state.conversations.Contains(Inspect))dialogue=Inspect;
            else
            {
                var parts=CampaignCatalog.Load().quests[Id].parts;
                var use=new InventoryUse{id=operation};
                if(Array.Exists(parts,p=>CampaignOrders.Available(actor,p,use)<p.count))dialogue=Missing;
                else
                {
                    if(!InventoryJournal.ExchangeMany(actor,use,Array.Empty<ItemStack>()))return false;
                    dialogue=Repaired;
                }
            }
            if(dialogue is Repaired or Expert)state.objectives[Id].Add(1);
            state.pending.Add("hub",dialogue);
            return true;
        }
    }
}
