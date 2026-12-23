namespace Remains.Domain
{
    internal static class BunkerVisits
    {
        // A prepared layout is not a visit. Count it only after successful travel.
        // Bodies stay in the shared world during a disconnect and can rejoin.
        public static string Destination(WorldState world)
        {
            if(world?.campaign==null)return null;
            int next=world.campaign.bunkerEntries;
            if(next>0)
            {
                string current=WorldFactories.StageLevel("bunker",next-1);
                if(world.actors.Exists(a=>a.player && WorldFactories.ParentLevel(a.level)==current))return current;
            }
            return next<=WorldFactories.MaxIndex?WorldFactories.StageLevel("bunker",next):null;
        }

        public static void Arrive(WorldState world,string level)
        {
            if(WorldFactories.BaseRegion(level)=="bunker" && world.campaign.bunkerEntries==WorldFactories.Stage(level))
                world.campaign.bunkerEntries++;
        }
    }
}
