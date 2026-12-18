using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;

namespace Remains.Gameplay
{
    // One snapshot per opening. The final choice is always resolved against live inventory.
    public sealed class QuickWheel
    {
        private readonly List<ItemStack> entries=new();
        private int index;
        private string actorId,level,weaponId;
        private int generation,lifecycle;
        private long revision;
        public bool Ammo {get;private set;}
        public bool Active=>entries.Count!=0;
        public int Count=>entries.Count;
        public ItemStack At(int offset)=>entries[(index+offset%Count+Count)%Count];
        public void Clear()=>entries.Clear();
        public bool Current(ActorState actor)=>Active && actor.id==actorId && actor.level==level &&
            actor.generation==generation && actor.lifecycleSequence==lifecycle &&
            actor.weaponSelectionRevision==revision && actor.equippedWeaponItem==weaponId;

        public bool Scroll(ActorState actor,bool ammo,int step)
        {
            if(Current(actor) && ammo==Ammo)
            {
                index=(index+step%Count+Count)%Count;
                return true;
            }
            Clear();
            if(actor.weaponInventoryVersion!=1 || actor.down || actor.health<=0)return false;
            Ammo=ammo;actorId=actor.id;level=actor.level;generation=actor.generation;
            lifecycle=actor.lifecycleSequence;revision=actor.weaponSelectionRevision;weaponId=actor.equippedWeaponItem;
            index=0;
            string selected=null;
            if(ammo)
            {
                if(HeldItemSelection.HasSelection(actor) || WeaponInventory.Selected(actor) is not {weaponState:not null} weapon)return false;
                selected=weapon.weaponState.SelectedVariant??WeaponCatalog.Get(weapon.definition).ammo;
                if(string.IsNullOrEmpty(selected))return false;
            }
            bool alternative=false;
            foreach(var item in actor.inventory)
            {
                if(InventoryAvailability.Count(actor,item)<=0)continue;
                if(ammo)
                {
                    if(item.definition==selected || item.definition==WeaponAmmunition.CompatibleAmmo(selected))index=entries.Count;
                    else if(AmmoVariants.CanSelect(actor,item))alternative=true;
                    else continue;
                }
                else
                {
                    if(!WeaponInventory.IsEquippable(item) || WeaponCatalog.IsGrenade(item.definition))continue;
                    if(item.id==weaponId)index=entries.Count;
                }
                entries.Add(item);
            }
            if(ammo && !alternative)Clear();
            return Active;
        }

        public ItemStack Confirm(ActorState actor)
        {
            var choice=Current(actor)?At(0):null;
            Clear();
            if(choice==null || actor.down || actor.health<=0)return null;
            var live=InventoryStacks.Find(actor,choice.id);
            if(live==null || live.definition!=choice.definition || InventoryAvailability.Count(actor,live)<=0)return null;
            return Ammo?AmmoVariants.CanSelect(actor,live)?live:null:
                WeaponInventory.IsEquippable(live) && (live.id!=weaponId || HeldItemSelection.HasSelection(actor))?live:null;
        }
    }
}
