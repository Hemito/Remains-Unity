using Remains.Content;

namespace Remains.Domain
{
    internal static class CampaignAllies
    {
        public const string Camp="storyHelpCamp",Community="storyHelpCovert";
        public static string Pending(CampaignState state,string level)
        {
            if(level=="workshop" && state.conversations.Contains("dialHelpCamp1") && !state.conversations.Contains("dialHelpCamp2"))return "dialHelpCamp2";
            // An older world can be waiting here without a timed visit.
            if(level==CouncilVisit.Level && state.conversations.Contains(CouncilVisit.Invitation) && !state.Done(Community,2))return CouncilVisit.Dialogue;
            return null;
        }

        public static string Armourer(CampaignState state)
        {
            if(state.Done("storyRanger",1) && !state.Done("storyRanger",8))return PowerArmorOrder.Offer;
            if(state.Done("storyRanger",5) && !state.Done("storyRanger",6))return "dialRanger8";
            if(!state.objectives.ContainsKey(Camp))return null;
            if(!state.Done(Camp,1))return "vendor_armor_help1";
            return state.Done(Camp,2) && !state.Done(Camp,3)?"vendor_armor_help2":null;
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog,out int xp)
        {
            xp=0;
            switch(dialogue)
            {
                case "vendor_armor_help1":
                    state.objectives[Camp].Add(1);
                    break;
                case "dialHelpCamp1":case "dialHelpCamp2":break;
                case "dialHelpCamp3":
                    if(!state.conversations.Contains("dialHelpCamp2"))return false;
                    state.objectives[Camp].Add(2);
                    break;
                case "vendor_armor_help2":
                    state.objectives[Camp].Add(3);
                    state.completed.Add(Camp);
                    xp=catalog.quests[Camp].xp;
                    state.objectives[Community].Add(1);
                    break;
                case "dialHelpCovert2":
                    if(!state.Done(Community,2))return false;
                    state.objectives[Community].Add(3);
                    break;
                case "dialHelpCovert3":
                    if(!CanReport(state))return false;
                    state.objectives[Community].Add(7);
                    break;
                case "dialHelpCovert4":
                    if(!state.Done(Community,7))return false;
                    state.objectives[Community].Add(8);
                    state.completed.Add(Community);
                    xp=catalog.quests[Community].xp;
                    state.objectives["storyHome"].Add(2);
                    state.objectives.TryAdd("storyEncl",new());
                    break;
                default:return false;
            }
            return true;
        }

        public static bool CanReport(CampaignState state)=>state.Done(Community,4) && state.Done(Community,5) && state.Done(Community,6);

        public static bool SubmitDocuments(WorldState world,string container,string definition)
        {
            var state=world.campaign;
            if(state==null || container!=CampaignProgress.DocumentsSafe || definition!="item:secret_doc" ||
                !state.Done(Community,3) || state.Done(Community,6))return false;
            state.objectives[Community].Add(6);
            return true;
        }
    }
}
