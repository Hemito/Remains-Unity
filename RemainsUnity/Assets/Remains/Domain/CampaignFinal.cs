using Remains.Content;

namespace Remains.Domain
{
    internal static class CampaignFinal
    {
        public const string Shelter="pi_atk:back:5,0",Reactor="thunder:back:1";
        public const string ShipId="thunder:0,0:megaboss",CoreId=Reactor+":2,2:MWV550gotjU3v5Jl";
        public const string Control="thunder:2,2:GbTOOUenUfoRAXZT";
        internal const string LastLine="dialFB9",Ending="dial_endgame",Descent="lp_fall:descent";

        // The last line normally follows FB8 without a pending entry. Preserve that
        // distinction from the shared movie cue when loading mid-conversation.
        internal static bool FallActive(CampaignState state,string level)=>level==Reactor && state!=null &&
            (state.pending.TryGetValue(level,out var line)?line is "dialFB7" or "dialFB8" or LastLine:Pending(state,level)!=null);

        internal static bool AtDescent(CampaignState state)=>state.Done(Quest,4) &&
            state.conversations.Contains("dialFB8") && !state.conversations.Contains(LastLine) &&
            CampaignProgress.Pending(state,Reactor)==LastLine;

        internal static bool BeginDescent(CampaignState state,string level)
        {
            if(level!=Reactor || state.descending || !AtDescent(state))return false;
            state.descending=true;
            return true;
        }

        private const string Quest=CampaignStorm.Battle;
        // World.endgame, Pers.repGood.
        public static bool GoodEnding(int reputation)=>reputation>=70;

        public static bool IsPassage(TravelPoint point)=>point.kind==TravelPointKind.Exit &&
            point.id==point.level+":onward" && (point.level,point.destination) is
                ("pi_atk",Shelter) or (Shelter,"pis") or ("pis","thunder") or ("thunder",Reactor) or (Reactor,"grave");

        public static bool Available(CampaignState state,TravelPoint point)=>state!=null && point.destination switch
        {
            Shelter=>state.Done(Quest,1),
            "pis"=>state.conversations.Contains("alicornArmor"),
            "thunder"=>state.conversations.Contains(CampaignRoute.Flight),
            Reactor=>state.boarding==null && state.conversations.Contains(ThunderBoarding.Dialogue) && state.conversations.Contains("dialEncl4"),
            "grave"=>state.conversations.Contains("dialFB9"),
            _=>false
        };

        public static string Pending(CampaignState state,string level)
        {
            if(level==Shelter && state.Done(Quest,2))
            {
                if(!state.conversations.Contains("dialFin5"))return "dialFin5";
                if(!state.conversations.Contains("alicornArmor"))return "alicornArmor";
            }
            if(level==Reactor && state.conversations.Contains("dialFB7"))
            {
                if(!state.conversations.Contains("dialFB8"))return "dialFB8";
                if(!state.conversations.Contains(LastLine))return LastLine;
            }
            return null;
        }

        // GameData.npc and NPC.activate. A second interaction with Calamity starts
        // the departure dialogue. SteelHooves and Askari instead have a repeatable ndial.
        internal static string SurfaceContact(string level,string npc)=>level=="pis"?npc switch
        {
            "steel3"=>"dialFB1","askari4"=>"dialFB2","calam6"=>"dialFB3",_=>null
        }:null;

        internal static string SurfaceTopic(CampaignState state,string first)
        {
            if(first is not ("dialFB1" or "dialFB2" or "dialFB3") || !CanEnter(state,first))return null;
            if(!state.conversations.Contains(first))return first;
            return first switch
            {
                "dialFB1"=>"dialFC1","dialFB2"=>"dialFC2",
                "dialFB3" when state.Done(Quest,3) && !state.conversations.Contains(CampaignRoute.Flight)=>CampaignRoute.Flight,
                _=>null
            };
        }

        public static bool CanEnter(CampaignState state,string dialogue)=>dialogue switch
        {
            "dialFin1"=>state.objectives.ContainsKey(Quest),
            "dialFin2" or "dialFin3"=>state.conversations.Contains("dialFin1"),
            "dialFin4"=>state.Done(Quest,1),
            "dialFB1" or "dialFB2" or "dialFB3"=>state.conversations.Contains("alicornArmor"),
            "dialFC1"=>state.conversations.Contains("dialFB1"),
            "dialFC2"=>state.conversations.Contains("dialFB2"),
            "dialFB7"=>state.Done(Quest,4),
            "dialEnd0"=>state.conversations.Contains("dialFB9"),
            Ending=>state.completed.Contains(Quest),
            _=>false
        };

        public static bool RecordDefeat(WorldState world,ActorState target,double? levelTime)
        {
            var state=world.campaign;
            if(state==null || !state.Done(Quest,3) || !TrialProgress.IsDefeatedEnemy(target))return false;
            var dialogue=(target.level,target.id) switch
            {
                (ThunderBoarding.Level,ShipId)=>ThunderBoarding.Dialogue,
                (Reactor,CoreId) when state.conversations.Contains("dialFB5")=>"dialFB6",
                _=>null
            };
            if(dialogue==null || state.conversations.Contains(dialogue) || state.pending.ContainsKey(target.level))return false;
            if(dialogue==ThunderBoarding.Dialogue)
                state.boarding=ThunderBoarding.Start(ThunderBoarding.Phase.Waiting,levelTime);
            state.pending.Add(target.level,dialogue);
            if(dialogue=="dialFB6")OpenFields(world,Reactor,"th1","th2");
            return true;
        }

        public static void OpenFields(WorldState world,string level,params string[] keys)
        {
            foreach(var key in keys)
            {
                var field=world.doors.Find(d=>d.level==level && d.campaignKey==key);
                if(field==null)UnityEngine.Debug.LogWarning($"Кампания {world.worldId}, {level}, нет поля {key}.");
                else TrialSwitch.SetOpen(world,field,true,0);
            }
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog,out int xp)
        {
            xp=0;
            if(!state.objectives.TryGetValue(Quest,out var steps))return false;
            switch(dialogue)
            {
                case "dialFin5":case "alicornArmor":case CampaignRoute.Flight:case "dialFB5":case "dialFB8":return true;
                case LastLine:state.descending=false;return true;
                case "dialFB6":steps.Add(4);return true;
                default:if(!CanEnter(state,dialogue))return false;break;
            }
            switch(dialogue)
            {
                case "dialFin3":steps.Add(1);break;
                case "dialFin4":steps.Add(2);break;
                case "dialFB3":steps.Add(3);break;
                case "dialEnd0":
                    steps.Add(5);
                    state.completed.Add(Quest);
                    xp=catalog.quests[Quest].xp;
                    break;
            }
            return true;
        }
    }
}
