using Remains.Content;

namespace Remains.Domain
{
    internal static class CampaignSearch
    {
        public const string Butch="raiders:8,1:buch",Sharp="core:4,0:sharp";
        public const string SharpLevel="core",SharpArea="dic6RYcfwM4tPZol",SharpDialogue="stableDialSlavers";
        public const string Quest="storyFind";
        public const string CampArrival="velvetDial4",CampInspection="velvetDial5";

        // The diary remains obtainable without examining the bedding. Multiple sewer stages
        // share one journal, so two groups cannot queue the same discovery twice.
        public static bool CanDiscover(CampaignState state,string dialogue)=>
            state.objectives.ContainsKey(Quest) && !state.completed.Contains(Quest) && !state.Done(Quest,2) &&
            !state.conversations.Contains(dialogue) && !state.pending.ContainsValue(dialogue) &&
            (dialogue==CampArrival || dialogue==CampInspection && state.conversations.Contains(CampArrival));

        static string Dialogue(string container,string item)=>item switch
        {
            ProgressionCatalog.Diary=>"velvetDial6",
            "item:sl_note1" when container==InventorySource.BodyId(Butch)=>"slNote1",
            "item:sl_note2" when container==InventorySource.BodyId(Sharp)=>"slNote2",
            _=>null
        };

        public static bool IsClue(string container,string item)=>Dialogue(container,item)!=null;

        public static void Collect(WorldState world,PendingGrant grant)
        {
            if(world.campaign==null || !IsClue(grant.containerId,grant.item.definition))return;
            string level=grant.clueLevel;
            if(level==null)
            {
                // Older saves only recorded the source ID. The recipient may have travelled by now.
                level=InventorySource.Resolve(world,grant.containerId)?.level;
                UnityEngine.Debug.LogWarning($"В резерве сюжетного предмета {grant.item.definition} нет места подбора. " +
                    $"Операция {grant.transaction}, источник {grant.containerId}, локация источника {level??"не найдена"}.");
            }
            if(!string.IsNullOrEmpty(level))Collect(world.campaign,level,grant.containerId,grant.item.definition);
        }

        // Independent of the current area dialogue. An accepted pickup may arrive while reading it.
        public static void Collect(CampaignState state,string level,string container,string item)
        {
            if(state==null || !state.objectives.ContainsKey(Quest) || level==null)return;
            if(item==ProgressionCatalog.Diary && WorldFactories.BaseRegion(WorldFactories.ParentLevel(level))!=WorldFactories.Sewer)return;
            string dialogue=Dialogue(container,item);
            if(dialogue==null || state.conversations.Contains(dialogue))return;
            state.evidence??=new();
            state.evidence.TryAdd(dialogue,level);
        }

        public static string Pending(CampaignState state,string level)
        {
            if(state.evidence==null)return null;
            foreach(var pair in state.evidence)
                if(pair.Value==level || level=="hub")return pair.Key;
            return null;
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog,out int xp)
        {
            xp=0;
            if(!state.objectives.TryGetValue(Quest,out var steps))return false;
            // Only the diary below awards experience and completes the investigation.
            if(dialogue is CampArrival or CampInspection)return true;
            if(dialogue=="dialVelvet1")
            {
                if(state.completed.Contains(Quest))return false;
                steps.Add(4);
                state.completed.Add(Quest);
                xp=catalog.quests[Quest].xp;
                return true;
            }
            if(state.evidence?.Remove(dialogue)!=true)return false;
            if(dialogue=="velvetDial6")steps.Add(2);
            if(dialogue=="slNote2")steps.Add(3);
            xp=5000;
            return true;
        }
    }
}
