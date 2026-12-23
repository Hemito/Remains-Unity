using Remains.Content;

namespace Remains.Domain
{
    internal static class CampaignEnclave
    {
        public const string Quest="storyEncl",Home="storyHome";
        public const string Colonel="comm:2,0:Zf4nditla5XdgYKK";

        public const string Show="commStory1";
        public static bool Reveal(WorldState world)
        {
            var actor=world.Find(Colonel);
            if(actor==null)throw new System.InvalidOperationException("В командном центре отсутствует "+Colonel);
            if(actor.creature?.dormantUntil!=Show)return false;
            actor.creature.dormantUntil=null;
            WorldChanges.Mark(world,actor);
            return true;
        }

        static bool AfterReturn(CampaignState state)=>state.conversations.Contains("dialEncl6") &&
            !state.conversations.Contains("dialVelvet5") && !state.conversations.Contains("dialVelvet6");
        public static bool Waiting(CampaignState state,string id)=>state!=null && id switch
        {
            Colonel=>true, // noagro, AI quiet
            _=>false
        };

        public static bool CanEnter(CampaignState state,string dialogue)=>dialogue switch
        {
            "dialEncl1"=>state.objectives.ContainsKey(Quest),
            CampaignRoute.EnclaveDeparture=>state.objectives.ContainsKey(Quest) && !state.Done(Quest,1) &&
                state.conversations.Contains(EnclavePostState.Dialogue),
            "dialEncl3"=>state.Done(Quest,1),
            "dialEncl4"=>state.Done(Quest,2),
            "dialEncl5" or "dialEncl6"=>state.Done(Home,3),
            "dialVelvet5"=>AfterReturn(state) && !state.conversations.Contains("dialEncl5") &&
                (!state.pending.TryGetValue("comm",out var pending) || pending!="dialEncl5"),
            "dialVelvet6"=>AfterReturn(state) && state.conversations.Contains("dialEncl5"),
            ObserverDeparture.First=>ObserverDeparture.Offered(state),
            ObserverDeparture.Last=>state.Done(Home,4) && !state.Done(Home,5) && state.departure==null,
            ObserverDeparture.Epilogue=>state.Done(Home,5) && state.departure==null,
            _=>false
        };

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog,out int xp,string level,double? time,string visitor)
        {
            xp=0;
            if(!CanEnter(state,dialogue))return false;
            switch(dialogue)
            {
                case CampaignRoute.EnclaveDeparture:state.objectives[Quest].Add(1);break;
                case "dialEncl3":state.objectives[Quest].Add(2);break;
                case "dialEncl4":
                    state.objectives[Quest].Add(3);
                    state.completed.Add(Quest);
                    // A second player may return from the command centre during the optional flight.
                    state.departure=null;
                    if(state.pending.TryGetValue(ObserverDeparture.Level,out var prior) && prior==ObserverDeparture.First)
                        state.pending.Remove(ObserverDeparture.Level);
                    state.objectives[Home].Add(3);
                    xp=catalog.quests[Quest].xp;
                    break;
                case "dialEncl6":state.objectives[Home].Add(4);break;
                case ObserverDeparture.First:
                case ObserverDeparture.Last:
                    if(!ObserverDeparture.Begin(state,level,dialogue,time,visitor))return false;
                    if(dialogue==ObserverDeparture.Last)state.objectives[Home].Add(5);
                    break;
            }
            return true;
        }

        public static bool ColonelDefeated(WorldState world,ActorState target)
        {
            var state=world.campaign;
            if(state==null || target.id!=Colonel || target.level!="comm" || !TrialProgress.IsDefeatedEnemy(target) ||
                !CanEnter(state,"dialEncl5") || state.conversations.Contains("dialEncl5"))return false;
            return state.pending.TryAdd("comm","dialEncl5");
        }
    }
}
