using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    internal static class PowerArmorOrder
    {
        public const string Id="collectPowerArmor",Offer="vendor_armor_quest3",Report="vendor_armor_quest4";
        public const string Armor="armor.power";

        public static bool Collecting(CampaignState state)=>state!=null && state.conversations.Contains(Offer)
            && !state.Done(Id,1) && !state.completed.Contains(Id);

        public static IEnumerable<string> Journal(CampaignState state)
        {
            foreach(string id in state.objectives.Keys)yield return id;
            // Older worlds recorded the armourer conversation but not its optional quest.
            if(!state.objectives.ContainsKey(Id) && Collecting(state))yield return Id;
        }

        public static int Required(CampaignState state)
        {
            if(!Collecting(state) || state.pending.ContainsKey("hub"))return 0;
            return CampaignCatalog.Load().quests[Id].steps[0].count;
        }

        public static void Delivered(CampaignState state)
        {
            state.objectives.TryAdd(Id,new());
            state.objectives[Id].Add(1);
            state.pending.Add("hub",Report);
        }

        public static bool Finish(CampaignState state,CampaignCatalog catalog)
        {
            if(!state.conversations.Contains(Offer) || !state.Done(Id,1) || state.Done(Id,2) || state.completed.Contains(Id))return false;
            state.objectives[Id].Add(2);
            state.completed.Add(Id);
            state.reputation+=catalog.quests[Id].reputation;
            return true;
        }
    }
}
