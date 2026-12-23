using System;
using Remains.Content;

namespace Remains.Domain
{
    // Одна валюта на модель. Грейд не входит в стоимость обратной сборки.
    public static class ModelParts
    {
        public const int Price=10;
        public const string Salvage="salvage:",Restore="restore:";
        private const string Prefix="parts/";
        public static bool IsPart(string id)=>id!=null && id.StartsWith(Prefix,StringComparison.Ordinal) && id.Length>Prefix.Length;
        public static string Model(string part)=>part.Substring(Prefix.Length);
        public static string Part(string model)=>Prefix+model;
        public static string Artwork(string id)=>IsPart(id)?"item:frag":id;

        public static string BaseModel(string id)
        {
            if(!WeaponCatalog.Contains(id) || WeaponCatalog.IsExplosive(id) || WeaponCatalog.IsStrike(id) ||
                id==LightTestItems.Flashlight) return null;
            var model=id.StartsWith(ExportedWeaponItems.Prefix,StringComparison.Ordinal)
                ?OriginalWeaponIds.Runtime(OriginalWeaponIds.SourceId(id),0):id;
            return WeaponCatalog.Contains(model) && !WeaponCatalog.IsExplosive(model)?model:null;
        }

        public static double Condition(ItemStack item)
        {
            var state=item.weaponState;
            if(!state.conditionFraction.HasValue) {state=state.Copy();state.InitializeCondition(item);}
            return state.conditionFraction.Value;
        }

        public static int Yield(ActorState actor,ItemStack item)
        {
            if(actor.progression==null || item?.weaponState==null || item.count!=1 ||
                CampaignArmory.Issued(item.id) || item.id==actor.equippedWeaponItem || actor.heldItemId==item.id ||
                InventoryAvailability.Count(actor,item)!=1 || BaseModel(item.definition)==null) return 0;
            return Math.Clamp((int)Math.Floor(Condition(item)*Price+1e-8),0,Price);
        }

        public static bool TryCommit(WorldState world,ActorState actor,CraftingStation station,RoomLayout room,string key,string operation)
        {
            if(actor is not {player:true,connected:true,down:false,progression:not null,weaponInventoryVersion:1} ||
                actor.health<=0 || station?.kind!="work" || !station.Accessible(actor,room) || string.IsNullOrEmpty(key) ||
                string.IsNullOrEmpty(operation) || InventoryTransactions.Contains(world,operation)) return false;
            var use=new InventoryUse {id=operation};
            if(key.StartsWith(Salvage,StringComparison.Ordinal))
            {
                string id=key.Substring(Salvage.Length);
                var target=actor.inventory.Find(i=>i.id==id);
                int count=Yield(actor,target);
                if(count==0) return false;
                var model=BaseModel(target.definition);
                var def=WeaponCatalog.Get(target.definition);
                var refund=target.weaponState.rounds>0 && !def.unlimitedReserve && def.rechargeSeconds<=0 &&
                    !string.IsNullOrEmpty(def.ammo)?SharedInventory.Create(target.weaponState.SelectedVariant??def.ammo,target.weaponState.rounds):null;
                use.debits.Add(new ItemDebit {item=id,count=1});
                if(!InventoryJournal.Exchange(actor,use,SharedInventory.Create(Part(model),count),refund)) return false;
                actor.progression.learnedModels.Add(model);
                actor.weaponShortcuts.RemoveAll(slot=>slot.item==id);
            }
            else if(key.StartsWith(Restore,StringComparison.Ordinal))
            {
                string model=key.Substring(Restore.Length);
                if(!actor.progression.learnedModels.Contains(model) || BaseModel(model)!=model) return false;
                string material=Part(model);
                int left=Price;
                foreach(var stack in actor.inventory)
                {
                    if(stack.definition!=material) continue;
                    int count=Math.Min(left,InventoryAvailability.Count(actor,stack));
                    if(count<=0) continue;
                    use.debits.Add(new ItemDebit {item=stack.id,count=count});
                    left-=count;
                    if(left==0) break;
                }
                if(left!=0) return false;
                var result=SharedInventory.Create(model,1);
                result.weaponState=FactoryContainerLoot.InitialWeaponState(model);
                result.weaponState.conditionFraction=1;
                if(!InventoryJournal.Exchange(actor,use,result)) return false;
            }
            else return false;
            actor.revision++;
            world.completedTransactions.Add(operation);
            WorldChanges.Mark(world,actor);
            return true;
        }
    }
}
