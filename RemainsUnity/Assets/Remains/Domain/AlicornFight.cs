namespace Remains.Domain
{
    internal sealed class AlicornFight
    {
        internal const string Arena="arena:bossalicorn1";
        internal const string ArenaBoss=Arena+":0,0:bossalicorn1F1";
        internal static readonly AlicornFight Story=new(CampaignProgress.AlicornHall,CampaignProgress.AlicornBoss);
        internal static readonly AlicornFight Practice=new(Arena,ArenaBoss);
        internal readonly string Level,Boss;

        AlicornFight(string level,string boss){Level=level;Boss=boss;}

        internal static AlicornFight At(string level)=>level switch
        {
            CampaignProgress.AlicornHall=>Story,Arena=>Practice,_=>null
        };

        internal AlicornGrip CurrentGrip(WorldState world)
        {
            if(this==Story)return world.campaign?.grip;
            return world.trials!=null && world.trials.TryGetValue(Level,out var trial)?trial.grip:null;
        }

        internal void StartGrip(WorldState world,AlicornGrip grip)
        {
            if(this==Story)world.campaign.grip=grip;
            else world.trials[Level].grip=grip;
        }

        internal ref AlicornBlades Blades(WorldState world)
        {
            if(this==Story)return ref world.campaign.blades;
            return ref world.trials[Level].blades;
        }
    }
}
