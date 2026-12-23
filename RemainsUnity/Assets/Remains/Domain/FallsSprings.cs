namespace Remains.Domain
{
    internal static class FallsSprings
    {
        public const string Warning="surfDialStop",Sewer="surfDialSewer",Approach="surfDialStop2";
        public const string Overseer="surfDialHello2",Butch="surfDialHello3",Stable="surfDialStable";
        public const string Bypass="@fallsBypass";

        // Only the two speakers wait. Other combat and other players continue normally.
        internal static bool Wait(CampaignState state,ActorState actor)
        {
            if(state==null)return false;
            if(actor.id==CampaignSearch.Butch)
                return CampaignMeeting.Find(state,CampaignCaptives.Level)!=null ||
                    state.pending.TryGetValue(CampaignCaptives.Level,out var scene) && scene==Butch;
            return actor.id==CampaignCaptives.Overseer && !state.conversations.Contains(Overseer) &&
                (RaiderAlarm.Recognized(actor) || state.pending.TryGetValue(CampaignCaptives.Level,out var line) && line==Overseer);
        }
    }
}
