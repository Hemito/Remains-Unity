using System;
using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    // Land.refill, Location.takeXP. Rebuild the budget on installation and host recovery only.
    // The main layer supplies the initial XP budget. Summoned helpers carry no XP.
    internal sealed class CampaignSupply
    {
        private sealed class Budget
        {
            public long earned,total;
            public readonly Dictionary<string,int> remaining=new(StringComparer.Ordinal);
        }
        private readonly Dictionary<string,Budget> levels=new(StringComparer.Ordinal);

        public CampaignSupply(WorldState world)
        {
            foreach(var actor in world.actors)
            {
                if(actor.player || actor.level==null)continue;
                string region=WorldFactories.BaseRegion(actor.level);
                if(region is not ("factory:0" or "mbase" or "bunker") && !WorldFactories.HasStages(region))continue;
                int amount=ProgressionCatalog.Original.DefeatExperience(actor);
                if(amount==0)continue;
                if(!levels.TryGetValue(actor.level,out var data))levels.Add(actor.level,data=new Budget());
                data.total+=amount;
                if(!TrialProgress.AwaitingDefeat(actor))data.earned+=amount;
                else data.remaining.Add(actor.id,amount);
            }
        }

        public void Defeated(ActorState actor)
        {
            if(!TrialProgress.AwaitingDefeat(actor) && actor.level!=null && levels.TryGetValue(actor.level,out var data) &&
                data.remaining.Remove(actor.id,out int earned))data.earned+=earned;
        }

        // Game.refillVendors changes waiting quest triggers only on the next successful refill.
        public static void Refill(CampaignState state)
        {
            state.vendorRefills=checked(state.vendorRefills+1);
            if(state.completed.Contains(CampaignOrders.Paints))state.paintKeyReady=true;
            if(state.completed.Contains(RangerOrders.Suit))state.enclaveArmorReady=true;
            if(state.Done(CampaignPatient.Id,3))state.patientRecovered=true;
            if(state.completed.Contains(PowerArmorOrder.Id))state.powerArmorSale=true;
            if(state.completed.Contains(CryoTrial.Id))state.cryo.inStock=true;
            if(state.completed.Contains(CampaignOrders.SapperQuest))state.sapperArmorSale=true;
        }

        // Script.refill, upland, off(this). Each portal gets one attempt, but both
        // rooms at both exits belong to one Land and share its success flag.
        internal bool PlantExit(CampaignState state,string exit)
        {
            if(!WorldFactories.IsPlantExit(exit))throw new ArgumentException("Ожидался выход завода "+exit);
            if(state.resupplied?.Contains("factory:0")==true)return false;
            state.plantSupplyAttempts??=new();
            if(state.plantSupplyAttempts.Contains(exit))return false;
            state.plantSupplyAttempts.Add(exit);
            if(Eligible("factory:0"))Apply(state,"factory:0");
            return true;
        }

        // GameData.canterRangers tries before the party leaves the passage.
        // Game.gotoNextLevel can still succeed if the first attempt lacked XP.
        public void CanterMeeting(CampaignState state,string exit)
        {
            if(!WorldFactories.IsExitRoom(exit) || WorldFactories.ParentLevel(exit)!="canter")
                throw new ArgumentException("Ожидался выход из Кантерлота "+exit);
            if(Eligible("canter"))Apply(state,"canter");
        }

        public void Advance(CampaignState state,TravelPoint point)
        {
            if(state==null || point?.kind!=TravelPointKind.Exit || !WorldFactories.IsExitRoom(point.level))return;
            string parent=WorldFactories.ParentLevel(point.level);
            if(!WorldFactories.HasStages(WorldFactories.BaseRegion(parent)) ||
                point.destination!=WorldFactories.NextRegion(parent) || !Eligible(parent))return;
            Apply(state,parent);
        }

        private static void Apply(CampaignState state,string parent)
        {
            state.resupplied??=new();
            if(state.resupplied.Contains(parent))return;
            state.resupplied.Add(parent);
            Refill(state);
        }

        public bool Eligible(string level)=>levels.TryGetValue(level,out var data) && 10*data.earned>data.total;
    }
}
