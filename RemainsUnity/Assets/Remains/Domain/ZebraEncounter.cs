namespace Remains.Domain
{
    // Game.Encounter selects the road when leaving camp, before creating random_canter.
    internal static class ZebraEncounter
    {
        public const string Road="way",Dialogue="dialZebra1",Village="covert",Guide="askari",Welcome="dialZebra2";

        internal static string Destination(WorldState world,TravelPoint point,string region)
        {
            if(region!="canter" || point?.kind!=TravelPointKind.Map || point.level!="hub" ||
                world?.campaign is not {} state || !state.Done("storyCanter",1))return region;
            // A pre-201 world may have passed the road without recording the conversation.
            return state.conversations.Contains(Dialogue) || WorldFactories.Find(world,region)!=null ||
                state.Done("storyCanter",2)?region:Road;
        }

        // NPC.refresh uses story_ranger, storm and observer. Read the corresponding
        // shared stages so a late join and a reload select the same authored actors.
        internal static bool Visible(CampaignState state,string id)=>id switch
        {
            Guide=>!state.objectives.ContainsKey("storyRanger"),
            "askari2"=>state.objectives.ContainsKey("storyRanger") && !state.objectives.ContainsKey(CampaignStorm.Quest),
            "calam3"=>state.objectives.ContainsKey(CampaignStorm.Quest) && !state.Done(CampaignStorm.Quest,1),
            ObserverDeparture.Npc=>ObserverDeparture.Visible(state),
            _=>true
        };
    }
}
