using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZambeziChecks
    {
        const string Camp=CraftingStation.ZambeziLevel,Ingredients="collectCanter",Relic="collectTalisman";
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Замбези. "+detail);
        }

        // Получатель из TrialRewardChecks уже забрал предмет из настоящего призового сейфа.
        public static void Talisman(WorldState world,ActorState actor)
        {
            Check(InventoryJournal.Count(actor,"item:wtal")==1,"Приз испытания");
            actor.progression=new CharacterProgression();
            int rep=world.campaign.reputation;
            for(int i=0;i<2;i++)
            {
                HubTrade.Quote quote=null;
                CampaignOrders.List(world.campaign,actor,q=>{if(q.quest==Relic)quote=q;},CraftingStation.Zambezi);
                Check(quote is {allowed:true} && CampaignOrders.Submit(world.campaign,actor,quote,"talisman"+i),"Сдача талисмана "+i);
            }
            Check(InventoryJournal.Count(actor,"item:wtal")==0 && world.campaign.completed.Contains(Relic) &&
                world.campaign.reputation==rep+2 && InventoryJournal.Count(actor,"item:s_potion_chance")==1 &&
                actor.inventory.Any(i=>i.definition=="armor.amul_dark" && i.armorDurability>0),"Амулет и рецепт");
            Debug.Log("ZambeziChecks Talisman PASS");
        }

        public static void Run(WorldState source)
        {
            var world=StateJson.Copy(source);
            var room=RoomLayout.Load(Camp,world);
            var point=room.stations.Single(p=>p.kind==CraftingStation.Zambezi);
            var actor=new ActorState{id="zebra-client",owner="zebra-client",player=true,connected=true,level=Camp,
                actorType="pony",anatomy="pony",progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
            world.actors.Add(actor);
            int rep=world.campaign.reputation;
            HubTrade.Quote[] Rows()=>HubTrade.Offers(actor,TradePage.Orders,world,point).ToArray();
            Check(CampaignCast.Portrait(point.kind)?.sprite!=null && point.Accessible(actor,room) &&
                Rows().Select(q=>q.quest).ToHashSet().SetEquals(new[]{Ingredients,Relic}) &&
                !HubTrade.Offers(actor,TradePage.Orders,world).Any(o=>o.quest is Ingredients or Relic),
                "Расположение и список заданий");
            Check(HubTrade.Offers(actor,TradePage.Buy,world,point).Any(q=>q.id=="item:herbs" && q.stock==200),
                "Ассортимент");
            var panels=FactoryContentSources.Security(source,Camp).Panels;
            var panel=panels.Single(p=>p.Dialogue==CraftingStation.Zambezi);
            var targets=panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
            InteractionTarget Aim()=>InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),point.Bounds.center,
                mechanismPoints:targets,room:room);
            void Read(string id)
            {
                Check(Aim().panel==panel && panel.BeginConversation(world,actor,room) &&
                    CampaignProgress.Finish(world.campaign,Camp,id,CampaignCatalog.Load(),out int xp) && xp==0 &&
                    !panel.Available(world,actor,room) && Aim().station==point,"Беседа и возврат к торговле "+id);
            }
            Read(CampDialogue.ZebraIntro);
            void Trade(string op)
            {
                var quote=Rows().Single(q=>q.quest==Ingredients);
                Check(quote.allowed && HubTrade.TryCommit(world,actor,point,room,quote.key,op) &&
                    !HubTrade.TryCommit(world,actor,point,room,quote.key,op+"-repeat"),op);
            }
            void Give(string item,int count)=>InventoryStacks.Add(actor,SharedInventory.Create("item:"+item,count));
            Trade("accept");
            Give("pinkslime",6);Give("dsoul",2);Trade("first");
            world=StateJson.Copy(world);
            world.campaign.Validate();
            actor=world.Find(actor.id);
            Check(HubTrade.Caps(actor)==140 && !Rows().Single(q=>q.quest==Ingredients).allowed,"Первая выплата");
            Give("pinkslime",8);Give("dsoul",2);Give("whorn",2);Trade("second");
            Check(HubTrade.Caps(actor)==500 && world.campaign.reputation==rep+1 &&
                InventoryJournal.Count(actor,"item:s_potion_dexter")==1 && world.campaign.completed.Contains(Ingredients) &&
                Rows().Single().quest==Relic,"Выплата и рецепт");
            world.campaign.conversations.Add("dialFB9");
            Read(CampDialogue.ZebraEnding);
            Debug.Log("ZambeziChecks PASS 140 + 360, два разговора и возврат к торговле.");
        }
    }
}
