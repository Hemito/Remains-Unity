using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class GraveOpeningChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Сцена на кладбище. "+detail);
        }

        internal static bool InUniform(ActorState actor)=>actor.inventory.Any(i=>i.definition=="armor.pip" &&
            CosmeticEquipment.IsEquipped(actor,i.id));

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();PonyRenderSelection.Prepare();
            var catalog=CampaignCatalog.Load();
            foreach(int rep in new[]{69,70})
            {
                var state=new CampaignState {reputation=rep};
                state.conversations.Add("dialFB9");
                state.objectives.Add("storyFbattle",new(){1,2,3,4});
                var world=new WorldState {campaign=state};
                ActorState Add(string id,string level)
                {
                    var actor=new ActorState{id=id,level=level,player=true,connected=true,health=100,facing=1};
                    world.actors.Add(actor);
                    return actor;
                }
                var actor=Add("hero","grave");
                Add("guest","grave");Add("away","hub");
                Add("gone","grave").connected=false;
                if(rep==70)InventoryStacks.Add(actor,SharedInventory.Create("armor.pip",1));
                Check(CampaignMeeting.Begin(state,actor,2),"вход");
                CampaignMeeting Scene()=>CampaignMeeting.Find(world.campaign,"grave");
                bool Step(int tick)=>Scene().Advance(world,"grave",2+tick/30d,null);
                void Save()
                {
                    world=StateJson.Copy(world);
                    world.campaign.Validate();
                    actor=world.Find("hero");
                    actor.owner="successor";
                }
                Check(!Step(73) && !InUniform(actor) && Scene().tick==0,"ранняя смена формы");
                Check(GraveOpening.Tick(Scene(),2+5/30d)==5 &&
                    StoryCaptionView.Caption(4,5)==0 && StoryCaptionView.Caption(14,5)==1,"надпись");
                Check(Step(74) && !Step(74) && InUniform(actor) && actor.facing==1,"переодевание");
                Save();
                Check(Step(75) && !Step(75) && actor.facing==-1 && Mathf.Approximately(actor.vx,-1.8f) &&
                    InventoryJournal.Count(actor,"armor.pip")==1 && InUniform(actor) &&
                    PonyRenderSelection.PrepareEquipment(actor).VisualIds.Contains("pony.armor.pip"),"поворот и форма");
                int epoch=actor.throwEpoch;
                Check(!Step(120) && GraveOpening.Tick(Scene(),6)==120 && GraveOpening.Darkness(75)==1 &&
                    Mathf.Approximately(GraveOpening.Darkness(76),.989f) &&
                    Mathf.Approximately(GraveOpening.Darkness(165),.01f) && GraveOpening.Darkness(166)==0,"выход из затемнения");
                Save();
                Check(!Step(166) && CampaignProgress.Pending(world.campaign,"grave")==null &&
                    !CampaignProgress.Finish(world.campaign,"grave","dialEnd0",catalog,out _),"ранняя реплика");
                Check(Step(167) && !Step(500) && actor.throwEpoch==epoch &&
                    CampaignProgress.Pending(world.campaign,"grave")=="dialEnd0","вход в диалог");
                Save();
                bool Confirm()
                {
                    if(!CampaignProgress.Finish(world.campaign,"grave","dialEnd0",catalog,out int xp))return false;
                    Check(xp==catalog.quests["storyFbattle"].xp,"опыт");
                    GraveOpening.Award(world,world.actors);
                    return true;
                }
                Check(Confirm(),"выдача");
                Save();
                Check(!Confirm() && Scene()==null && world.campaign.completed.Contains("storyFbattle") &&
                    CampaignFinal.GoodEnding(world.campaign.reputation)==(rep==70),"возврат после награды");
                foreach(var member in world.actors)
                    Check(InventoryJournal.Count(member,"armor.ali")==((member.id is "hero" or "guest")?1:0),
                        "количество наград "+member.id);
                var prize=actor.inventory.Single(i=>i.definition=="armor.ali");
                Check(CosmeticEquipment.TryEquip(actor,prize.id,false,out _) && !CampaignSuit.Active(actor) &&
                    PonyRenderSelection.PrepareEquipment(actor).VisualIds.Contains("pony.armor.ali"),"ношение полученной брони");
                Debug.Log($"GraveOpening PASS, репутация {rep}, форма, поворот, загрузка, опыт и награда участникам.");
            }
        }
    }
}
