using Remains.Content;

namespace Remains.Domain
{
    internal static class CampRooms
    {
        public const string Bar="campBar",Storeroom="campStore";
        public const string Upper="hub:bar:upper",Lower="hub:bar:lower",Store="hub:artist";
        public static bool IsAnnex(string level)=>level is Bar or Storeroom;
        public static string Template(string level)=>level switch
        {
            Bar=>"remains:rbl:room_0_0_1",Storeroom=>"remains:rbl:room_-1_0",
            _=>throw new System.ArgumentException("Неизвестная комната лагеря "+level)
        };
        public static bool Link(string source,string destination)=>
            source=="hub" && IsAnnex(destination) || destination=="hub" && IsAnnex(source);
        public const string Bartender="vendor_bar";
        public const string Calamity="calam2",Cook="vendor_cook",Maps="vendor_maps";
        public static bool Contact(string script)=>script is Bartender or Calamity or Cook or Maps;
        public static string SpeakerFor(string dialogue)=>dialogue switch
        {
            "vendor_bar_hi" or "vendor_bar_task" or "vendor_bar_stable" or "vendor_bar_mane" or
                "dialRanger7" or "dialEnd_vendor_bar"=>Bartender,
            "dialCanter1" or "velvetDial2" or "dialCalam3" or "dialCalam4" or "dialCalam5"=>Calamity,
            "vendor_cook_hi"=>Cook,"vendor_maps_key"=>Maps,_=>null
        };

        // GameData.npc. Important story conversations precede optional questions.
        public static string NextDialogue(CampaignState state,string contact,CharacterProgression actor=null)
        {
            if(state==null || !state.Done("storyContact",1) || state.TrainingDestination()!=null)return null;
            bool Unread(string id)=>!state.conversations.Contains(id);
            if(contact==Bartender)
            {
                if(!state.Done("storyContact",2))return "vendor_bar_hi";
                if(!state.Done("storyMain",1))return "vendor_bar_task";
                if(state.completed.Contains("storyMeet") && !state.Done("storyMane",1))return "vendor_bar_mane";
                if(state.completed.Contains("storyMain") && !state.Done("storyStable",1))return "vendor_bar_stable";
                if(state.Done("storyRanger",7) && !state.Done("storyRanger",5))return "dialRanger7";
                if(!Unread("dial_endgame") && Unread("dialEnd_vendor_bar"))return "dialEnd_vendor_bar";
            }
            if(contact==Calamity)
            {
                if(!Unread("velvetDial1") && Unread("velvetDial2"))return "velvetDial2";
                if(state.completed.Contains("storyMane") && !state.Done("storyCanter",1))return "dialCanter1";
                if(state.Done("storyStable",1) && Unread("dialCalam4"))return "dialCalam4";
                if(state.Done("storyMane",1) && Unread("dialCalam5"))return "dialCalam5";
                if(Unread("dialCalam3"))return "dialCalam3";
            }
            if(contact==Cook && Unread("vendor_cook_hi"))return "vendor_cook_hi";
            if(contact==Maps && Unread("vendor_maps_key") && actor!=null &&
                ProgressionCatalog.Original.SkillRank(actor,"barter")>=4)return "vendor_maps_key";
            return null;
        }
        public static bool Ask(CampaignState state,string contact,CharacterProgression actor=null)=>
            NextDialogue(state,contact,actor) is {} dialogue && !state.conversations.Contains(dialogue) &&
            state.pending.TryAdd(Bar,dialogue);

        public static bool Available(CampaignState state,TravelPoint point)
        {
            if(state==null)return false;
            if(IsAnnex(point.level))return true;
            return point.id switch
            {
                Upper=>true,
                Lower=>state.Done("storyContact",2),
                Store=>state.conversations.Contains(CampaignOrders.PaintPickup),
                _=>false
            };
        }
    }
}
