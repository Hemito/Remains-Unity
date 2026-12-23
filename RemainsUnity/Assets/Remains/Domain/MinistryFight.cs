using System;

namespace Remains.Domain
{
    // One binding per authored Mchavi encounter. World state is always read from the current snapshot.
    internal sealed class MinistryFight
    {
        internal const string Arena="arena:bossnecr1";
        internal const string ArenaBoss=Arena+":0,0:bossnecr1F1";
        internal static readonly MinistryFight Story=new(CampaignProgress.MinistryHall,CampaignProgress.Mchavi);
        internal static readonly MinistryFight Practice=new(Arena,ArenaBoss);
        internal readonly string Level,Boss,ChildPrefix;

        MinistryFight(string level,string boss)
        {
            Level=level;Boss=boss;ChildPrefix=boss+":reinforcement:";
        }

        internal static MinistryFight At(string level)=>level switch
        {
            CampaignProgress.MinistryHall=>Story,Arena=>Practice,_=>null
        };

        internal ref MinistrySummons Summons(WorldState world)
        {
            if(this==Story)return ref world.campaign.summons;
            return ref world.trials[Arena].summons;
        }

        internal ref MinistryGlyphs Glyphs(WorldState world)
        {
            if(this==Story)return ref world.campaign.curses;
            return ref world.trials[Arena].curses;
        }

        internal bool Owns(string id)=>id!=null && id.StartsWith(ChildPrefix,StringComparison.Ordinal);
    }
}
