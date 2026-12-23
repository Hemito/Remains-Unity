namespace Remains.Domain
{
    // UnitRaider.findCel starts the alarm once. Damage before recognition cancels the speech.
    internal static class RaiderAlarm
    {
        internal static bool Unhurt(ActorState guard)=>guard is {down:false,health:>0,damageSequence:0} &&
            guard.resolvedAttacks.Count==0;

        internal static bool Recognized(ActorState guard)=>Unhurt(guard) && !string.IsNullOrEmpty(guard.target);

        internal static bool ColdSightReady(CampaignState state)=>state!=null && state.Done("storyRanger",2) &&
            !state.Done("storyRanger",3) && !state.conversations.Contains("dialRanger4");

        // Continue sampling perception until recognition. Keep the speaker still until the line is read.
        internal static bool HoldColdSight(CampaignState state,ActorState guard)=>
            guard.id==CampaignProgress.ColdSight && ColdSightReady(state) &&
            (Unhurt(guard) || CampaignMeeting.Find(state,guard.level)!=null ||
                state.pending.TryGetValue(guard.level,out var dialogue) && dialogue=="dialRanger4");
    }
}
