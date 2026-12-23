using System;
using Remains.Content;

namespace Remains.Domain
{
    // Клиент показывает прогноз, хост строит его заново по своему инвентарю.
    public sealed class WorkbenchRepair
    {
        public const string Prefix="repair:",Upgrade="upgrade:";
        public static ArmorProtectionProfile Next(ActorState actor,ItemStack item)
        {
            if(item==null || item.armorGrade<0 || item.armorGrade>=2 || item.count!=1 ||
                item.armorDurability<=0 || InventoryAvailability.Count(actor,item)!=1 ||
                actor.progression==null || !actor.progression.perks.TryGetValue("uparmor",out int rank) ||
                rank<=item.armorGrade || !item.definition.StartsWith("armor.",StringComparison.Ordinal)) return null;
            return ArmorProtectionCatalog.Current.TryGet(ArmorProtectionCatalog.Key(item.definition,item.armorGrade+1),out var next)
                && next.UpgradeCost>0 && next.RepairPart!=null?next:null;
        }

        public static bool Improve(WorldState world,ActorState actor,CraftingStation station,RoomLayout room,string key,string operation)
        {
            if(actor is not {player:true,connected:true,down:false} || actor.health<=0 || station?.kind!="work" ||
                !station.Accessible(actor,room) || string.IsNullOrEmpty(operation) || InventoryTransactions.Contains(world,operation)) return false;
            var target=actor.inventory.Find(i=>Upgrade+i.armorGrade+":"+i.id==key);
            var next=Next(actor,target);
            if(next==null || target.armorRepairRevision==int.MaxValue) return false;
            int left=next.UpgradeCost;
            var use=new InventoryUse {id=operation};
            foreach(var material in actor.inventory)
            {
                if(material.definition!=next.RepairPart) continue;
                int count=Math.Min(left,InventoryAvailability.Count(actor,material));
                if(count<=0) continue;
                use.debits.Add(new ItemDebit {item=material.id,count=count});
                left-=count;
                if(left==0) break;
            }
            if(left!=0 || !InventoryJournal.Exchange(actor,use,null)) return false;
            var upgraded=InventoryStacks.Find(actor,target.id);
            upgraded.armorGrade++;
            upgraded.armorRepairRevision++;
            actor.revision++;
            world.completedTransactions.Add(operation);
            WorldChanges.Mark(world,actor);
            return true;
        }
        public readonly string item,definition,part;
        public readonly double before,after;
        private readonly int? durability;
        private static OriginalWeaponWearCatalog wear;

        private WorkbenchRepair(ItemStack target,string material,double current,double next,int? armor=null)
        {
            item=target.id;definition=target.definition;part=material;
            before=current;after=next;durability=armor;
        }

        public static WorkbenchRepair Preview(ActorState actor,ItemStack target)
        {
            if(target==null || CampaignArmory.Issued(target.id) || target.count<=0 || InventoryAvailability.Count(actor,target)!=target.count) return null;
            if(target.armorDurability is int hp)
            {
                if(!ArmorProtectionCatalog.Current.TryGet(ArmorProtectionCatalog.Key(target.definition,target.armorGrade),out var armor) ||
                    armor.Indestructible || armor.RepairParts<=0 || hp< -1 || hp>=armor.MaximumDurability ||
                    target.armorRepairRevision==int.MaxValue) return null;
                int maximum=armor.MaximumDurability,current=Math.Max(0,hp);
                int next=(int)Math.Min(maximum,current+Math.Floor(maximum*
                    ProgressionCatalog.Original.WeaponRepairMultiplier(actor.progression)/armor.RepairParts));
                return next>current?new WorkbenchRepair(target,armor.RepairPart,(double)current/maximum,(double)next/maximum,next):null;
            }
            if(target.weaponState==null || target.count!=1 || actor.weaponInventoryVersion!=1 ||
                !WeaponCatalog.Contains(target.definition)) return null;
            var def=WeaponCatalog.Get(target.definition);
            wear??=new OriginalWeaponWearCatalog(ExportedContentCatalog.Load());
            if(wear.Find(def.id,def.ammo) is not {CanRepair:true} profile) return null;
            string model=ModelParts.BaseModel(target.definition);
            if(model==null) return null;
            double value=ModelParts.Condition(target);
            if(value>=1) return null;
            double restored=Math.Min(value+1d/ModelParts.Price,profile.AfterRepair(value,.25*ProgressionCatalog.Original.WeaponRepairMultiplier(actor.progression)));
            return restored>value?new WorkbenchRepair(target,ModelParts.Part(model),value,restored):null;
        }

        public static bool TryCommit(WorldState world,ActorState actor,CraftingStation station,RoomLayout room,string id,string operation)
        {
            if(actor is not {player:true,connected:true,down:false} || actor.health<=0 ||
                station?.CanRepair!=true || !station.Accessible(actor,room) || string.IsNullOrEmpty(operation) ||
                InventoryTransactions.Contains(world,operation)) return false;
            var target=actor.inventory.Find(i=>i.id==id);
            var plan=Preview(actor,target);
            if(plan==null) return false;
            var material=actor.inventory.Find(i=>i.definition==plan.part && InventoryAvailability.Count(actor,i)>0);
            if(material==null || material==target) return false;
            var use=new InventoryUse {id=operation};
            use.debits.Add(new ItemDebit {item=material.id,count=1});
            if(!InventoryJournal.Exchange(actor,use,null)) return false;
            target=actor.inventory.Find(i=>i.id==id);
            if(plan.durability.HasValue)
            {
                target.armorDurability=plan.durability;
                target.armorRepairRevision++;
            }
            else target.weaponState.conditionFraction=plan.after;
            actor.revision++;
            world.completedTransactions.Add(operation);
            WorldChanges.Mark(world,actor);
            return true;
        }
    }
}
