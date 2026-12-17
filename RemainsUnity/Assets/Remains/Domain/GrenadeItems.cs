using Remains.Content;

namespace Remains.Domain
{
    // Hand grenades in an inventory (WeaponCatalog.IsGrenade: the hand-made grenade and the original's): the stack a
    // throw takes — the selected weapon when it is a grenade, else the first grenade stack in inventory order — and
    // how many there are.
    public static class GrenadeItems
    {
        public static ItemStack Next(ActorState actor)=>Resolve(actor,false,out _);
        public static ItemStack Next(ActorState actor,out int available)=>Resolve(actor,true,out available);
        public static int Count(ActorState actor){Next(actor,out int count);return count;}

        private static ItemStack Resolve(ActorState actor,bool total,out int available)
        {
            available=0;
            if(actor==null)return null;
            var selected=HeldItemSelection.HasSelection(actor)?null:WeaponInventory.Selected(actor);
            if(selected!=null && (!WeaponCatalog.IsGrenade(selected.definition) || InventoryAvailability.Count(actor,selected)<=0))
                selected=null;
            if(!total && selected!=null)return selected;
            foreach(var item in actor.inventory)
            {
                if(!WeaponCatalog.IsGrenade(item.definition))continue;
                int count=InventoryAvailability.Count(actor,item);
                if(count<=0)continue;
                if(!total)return item;
                selected??=item;
                available+=count;
            }
            return selected;
        }
    }
}
