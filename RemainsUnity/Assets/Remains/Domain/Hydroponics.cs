using Remains.Content;

namespace Remains.Domain
{
    // Game.closeQuest records visits before Game.addQuest makes the quest visible.
    internal static class Hydroponics
    {
        public const string Id="hydroPon",Offer="dialCanter6",Download="dialCanter7",Report="dialCanter8";
        public static bool Visible(CampaignState state,string quest)=>quest!=Id || state.conversations.Contains(Offer);
        public static bool CanReport(CampaignState state)=>Visible(state,Id) && state.Done(Id,1) && state.Done(Id,2) && !state.Done(Id,3);

        public static bool Visit(CampaignState state)
        {
            if(state.Done(Id,1))return false;
            state.objectives.TryAdd(Id,new());
            state.objectives[Id].Add(1);
            return true;
        }

        public static void Read(CampaignState state,string level)
        {
            if(state.Done(Id,2))return;
            state.objectives.TryAdd(Id,new());
            state.objectives[Id].Add(2);
            state.pending.Add(level,Download);
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog)
        {
            switch(dialogue)
            {
                case Offer:
                    state.objectives.TryAdd(Id,new());
                    return true;
                case Download:
                    return state.Done(Id,2);
                case Report:
                    if(!CanReport(state))return false;
                    state.objectives[Id].Add(3);
                    state.completed.Add(Id);
                    state.reputation+=catalog.quests[Id].reputation;
                    return true;
                default:return false;
            }
        }

        // Called once by the host in the same commit as the accepted report.
        public static void Grant(ActorState actor,CampaignCatalog catalog)
        {
            foreach(var reward in catalog.quests[Id].rewards)
                InventoryStacks.Add(actor,SharedInventory.Create(reward.key,reward.count));
            actor.revision++;
        }
    }
}
