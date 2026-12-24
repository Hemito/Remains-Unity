using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    // GameData.npc for the six permanent shopkeepers of room_0_0.
    internal static class CampDialogue
    {
        internal const string Armourer="vendor_armor";
        internal const string Mechanic="vendor_mech";
        internal const string Gunsmith="vendor_weapon",Mage="vendor_mage";
        internal const string Demolitions="vendor_expl";
        internal const string Doctor="vendor_medic";
        internal const string Clue="velvetDial3";
        internal const string ZebraIntro="dialCanter2",ZebraEnding="dialEnd_vendor_zebr";
        internal static string Zambezi(CampaignState state)
        {
            if(!state.conversations.Contains(ZebraIntro))return ZebraIntro;
            return PiConversations.AfterBattle(state) && !state.conversations.Contains(ZebraEnding)?ZebraEnding:null;
        }

        static readonly Dictionary<string,(int level,string id)[]> Topics=new()
        {
            [Doctor]=new[]{(0,"vendor_medic_hi"),(9,"vendor_medic_new1")},
            [Mechanic]=new[]{(0,"vendor_mech_hi"),(0,"vendor_mech_autodoc_rep")},
            [Mage]=new[]{(0,"vendor_mage_hi"),(0,"dialEnd_vendor_mage")},
            [Armourer]=new[]{(0,"vendor_armor_hi"),(5,"vendor_armor_new1"),(5,"vendor_armor_chitin"),
                (12,"vendor_armor_new2"),(10,"vendor_armor_expl"),(20,"vendor_armor_power"),(0,"dialEnd_vendor_armor")},
            [Gunsmith]=new[]{(0,"vendor_weap_hi"),(10,"vendor_weap_new1")},
            [Demolitions]=new[]{(0,"vendor_expl_hi"),(5,"vendor_expl_new1"),(8,"vendor_expl_new2"),(0,"vendor_expl_sapper")}
        };
        static readonly HashSet<string> OptionalTopics=CollectTopics();
        static HashSet<string> CollectTopics()
        {
            var ids=new HashSet<string>();
            foreach(var list in Topics.Values)
                foreach(var topic in list)ids.Add(topic.id);
            return ids;
        }
        internal static bool Contact(string script)=>script!=null && Topics.ContainsKey(script);
        internal static bool Optional(string id)=>OptionalTopics.Contains(id);
        internal static string SpeakerFor(string id)=>id switch
        {
            PowerArmorOrder.Offer or "dialRanger8" or "vendor_armor_help1" or "vendor_armor_help2"=>Armourer,
            Clue or CampaignPatient.Doctor=>Doctor,
            _=>null
        };
        static bool Wearing(ActorState actor,string definition)
        {
            if(actor?.cosmeticEquipment is not {version:CosmeticEquipment.Version} equipment)return false;
            foreach(var slot in equipment.entries)
                if(slot.definition==definition && slot.item!=null && CosmeticEquipment.IsEquipped(actor,slot.item) &&
                    InventoryStacks.Find(actor,slot.item).armorDurability is not <0)return true;
            return false;
        }

        static bool Eligible(CampaignState state,ActorState actor,string id)=>id switch
        {
            "vendor_armor_chitin"=>ProgressionCatalog.Original.SkillRank(actor.progression,"barter")>=1,
            "vendor_armor_expl"=>state.sapperArmorSale,
            "vendor_armor_power"=>state.powerArmorSale,
            "vendor_mech_autodoc_rep"=>state.completed.Contains(AutoDocRepair.Id),
            "vendor_expl_sapper"=>Wearing(actor,CampaignOrders.SapperArmor),
            "dialEnd_vendor_armor"=>Wearing(actor,GraveOpening.Reward),
            "dialEnd_vendor_mage"=>PiConversations.AfterBattle(state),
            _=>true
        };
        internal static string Next(CampaignState state,string speaker,ActorState actor)
        {
            if(state==null || !Topics.TryGetValue(speaker,out var list) || CampaignProgress.Pending(state,"hub")!=null)return null;
            if(speaker==Armourer && CampaignAllies.Armourer(state) is {} task)return task;
            if(speaker==Doctor)
            {
                if(state.conversations.Contains("velvetDial2") && !state.Done("storyFind",1) &&
                    !state.conversations.Contains(Clue))return Clue;
                if(state.Done(CampaignPatient.Id,1) && !state.Done(CampaignPatient.Id,3) &&
                    !state.conversations.Contains(CampaignPatient.Doctor))return CampaignPatient.Doctor;
            }
            foreach(var (level,id) in list)
                if(!state.conversations.Contains(id) && level<=(actor?.progression?.Level??0) && Eligible(state,actor,id))return id;
            return null;
        }
        internal static bool Ask(CampaignState state,string speaker,ActorState actor)=>
            Next(state,speaker,actor) is {} dialogue && state.pending.TryAdd("hub",dialogue);
    }
}
