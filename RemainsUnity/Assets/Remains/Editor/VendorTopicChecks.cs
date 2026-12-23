using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    public static class VendorTopicChecks
    {
        public static void Run()
        {
            WeaponCatalog.Load();Anatomy.Load();CosmeticCatalog.Load();
            var actor=new ActorState{id="reader",player=true,connected=true,anatomy="pony",health=100,
                level="hub",progression=new CharacterProgression()};
            var state=new CampaignState();
            state.conversations.Add("storyDial1");
            state.objectives.Add("storyContact",new(){1});
            var catalog=CampaignCatalog.Load();
            void Talk(string vendor,string expected)
            {
                string next=CampDialogue.Next(state,vendor,actor);
                if(next!=expected || CampDialogue.Ask(state,vendor,actor)!=(expected!=null) ||
                    expected!=null && (!CampaignProgress.Finish(state,"hub",expected,catalog,out int xp) || xp!=0 ||
                        CampaignProgress.Finish(state,"hub",expected,catalog,out _)))
                    throw new InvalidOperationException($"Беседа {vendor}. Ожидалась «{expected}», выбрана «{next}».");
            }

            const string mage="vendor_mage",mech="vendor_mech",armor=CampDialogue.Armourer,expl="vendor_expl";
            Talk(mage,"vendor_mage_hi");Talk(mage,null);
            Talk(mech,"vendor_mech_hi");Talk(mech,null);
            Talk(armor,"vendor_armor_hi");Talk(armor,null);
            Talk(expl,"vendor_expl_hi");Talk(expl,null);
            actor.progression.AwardExperience((int)CharacterProgression.ExperienceForNextLevel(19));
            Talk(armor,"vendor_armor_new1");
            Talk(armor,"vendor_armor_new2");Talk(armor,null);
            actor.progression.skills["barter"]=10;
            Talk(armor,"vendor_armor_chitin");
            Talk(expl,"vendor_expl_new1");Talk(expl,"vendor_expl_new2");
            state.completed.Add(AutoDocRepair.Id);
            Talk(mech,"vendor_mech_autodoc_rep");Talk(mech,null);
            state.completed.Add(CampaignOrders.SapperQuest);
            state.completed.Add(PowerArmorOrder.Id);
            Talk(armor,null);
            CampaignSupply.Refill(state);
            Talk(armor,"vendor_armor_expl");Talk(armor,"vendor_armor_power");
            var suit=InventoryStacks.Add(actor,SharedInventory.Create(GraveOpening.Reward,1));
            var sapper=InventoryStacks.Add(actor,SharedInventory.Create(CampaignOrders.SapperArmor,1));
            Talk(armor,null);Talk(expl,null);
            if(!CosmeticEquipment.TryEquip(actor,sapper.id,false,out string reason))throw new InvalidOperationException(reason);
            Talk(armor,null);Talk(expl,"vendor_expl_sapper");Talk(expl,null);
            if(!CosmeticEquipment.TryEquip(actor,suit.id,false,out reason))throw new InvalidOperationException(reason);
            Talk(armor,"dialEnd_vendor_armor");Talk(armor,null);
            state.conversations.Add("dialFB9");
            Talk(mage,"dialEnd_vendor_mage");Talk(mage,null);
            Debug.Log("VendorTopicChecks PASS, четыре торговца, пополнение, навык, две надетые брони и финал.");
        }
    }
}
