using System;
using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    public sealed class CraftRecipe
    {
        public string scheme,output,station,skill,portableStation;
        public int rank,amount;
        public bool alchemy,unique,implant;
        public IReadOnlyDictionary<string,int> needs;

        public int Yield(ActorState actor)=>alchemy && actor.progression!=null &&
            actor.progression.perks.TryGetValue("potmaster",out int level) && level>0?checked(amount*2):amount;
        public bool Known(ActorState actor,string kind)=>(kind==station || portableStation!=null && kind==portableStation) && InventoryJournal.Count(actor,scheme)>0 &&
            (!implant || actor.progression!=null && !actor.progression.installedModules.Contains(output)) &&
            (!unique || !actor.inventory.Exists(i=>i.definition==output && i.count>0));
        public bool Ready(ActorState actor)
        {
            if(rank>0 && ProgressionCatalog.Original.SkillRank(actor.progression,skill)<rank) return false;
            foreach(var pair in needs)
                if(InventoryJournal.Count(actor,pair.Key)<pair.Value) return false;
            return true;
        }

        public bool TryCommit(WorldState world,ActorState actor,CraftingStation point,RoomLayout room,string operation)
        {
            if(point==null || !point.Accessible(actor,room) || !actor.player || !actor.connected ||
                string.IsNullOrEmpty(operation) || InventoryTransactions.Contains(world,operation) ||
                !Known(actor,point.kind) || !Ready(actor)) return false;
            var use=new InventoryUse {id=operation};
            foreach(var pair in needs)
            {
                int left=pair.Value;
                foreach(var item in actor.inventory)
                {
                    if(item.definition!=pair.Key) continue;
                    int count=Math.Min(left,InventoryAvailability.Count(actor,item));
                    if(count==0) continue;
                    use.debits.Add(new ItemDebit {item=item.id,count=count});
                    left-=count;
                    if(left==0) break;
                }
                if(left!=0) return false;
            }
            ItemStack result=null;
            if(!implant)
            {
                result=SharedInventory.Create(output,Yield(actor));
                if(ExportedWeaponItems.Working(output))
                    result.weaponState=FactoryContainerLoot.InitialWeaponState(output);
                else if(output.StartsWith("armor.",StringComparison.Ordinal))
                    result.armorDurability=ArmorProtectionCatalog.Current.Get(output).MaximumDurability;
            }
            if(!InventoryJournal.Exchange(actor,use,result)) return false;
            CryoTrial.Observe(world.campaign,actor,output);
            if(implant)
            {
                actor.progression.installedModules.Add(output);
                CampaignOrders.ObserveData(world.campaign,output);
            }
            actor.revision++;
            world.completedTransactions.Add(operation);
            WorldChanges.Mark(world,actor);
            return true;
        }
    }
}
