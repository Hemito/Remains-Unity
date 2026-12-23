namespace Remains.Domain
{
    // rooms_surf, vnXcxQlJKwKgPbTm. UnitRaider.damage cancels the alarm script
    // before acquiring a target. The death script is independent of the alarm.
    internal static class SurfaceIntroduction
    {
        public const string Raider="surf:3,0:86cJWzkrvFr7cBeQ";
        public const string Hello="surfDialHello",Kill="surfDialKill";

        public static bool Observe(CampaignState story,ActorState actor)
        {
            if(story?.training!=true || actor.id!=Raider || actor.level!="surf" || story.firstRaiderKilled ||
                story.conversations.Contains("dialCalam1"))return false;
            if(TrialProgress.IsDefeatedEnemy(actor))
            {
                story.firstRaiderKilled=true;
                return true;
            }
            if(story.firstRaiderSpotted || !Recognized(actor))return false;
            story.firstRaiderSpotted=true;
            return true;
        }

        static bool Recognized(ActorState actor)=>!actor.down && actor.health>0 && actor.damageSequence==0 &&
            actor.resolvedAttacks.Count==0 && !string.IsNullOrEmpty(actor.target);

        public static bool Wait(CampaignState story,ActorState actor)=>actor.id==Raider && story?.training==true &&
            (story.firstRaiderSpotted || Recognized(actor)) && !story.conversations.Contains(Hello) &&
            !story.conversations.Contains("dialCalam1");

        public static string Pending(CampaignState story)
        {
            if(story.firstRaiderSpotted && !story.conversations.Contains(Hello))return Hello;
            if(story.firstRaiderKilled && !story.conversations.Contains(Kill))return Kill;
            return null;
        }
    }
}
