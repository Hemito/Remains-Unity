using System;
using System.Collections.Generic;

namespace Remains.Domain
{
    public static class ItemShortcuts
    {
        private static readonly string[] slotNames={"1","2","3","4","5","6","7","8","9","0","-","="};
        private static readonly IReadOnlyList<string> keys=Array.AsReadOnly(slotNames);
        public static IReadOnlyList<string> Keys=>keys;
        public static ItemStack Get(ActorState actor,string slot)
        {
            var reference=actor==null?null:Binding(actor.weaponShortcuts,slot);
            return reference==null?null:InventoryStacks.Find(actor,reference.item);
        }
        private static WeaponShortcut Binding(List<WeaponShortcut> bindings,string slot)
        {
            foreach(var value in bindings)if(value.slot==slot)return value;
            return null;
        }
        public static bool Assign(ActorState actor,string slot,string itemId,out string reason)
        {
            reason=null;
            if(actor==null || actor.weaponInventoryVersion!=1 || !Contains(slot))
            {reason="Не задана доступная быстрая клавиша предмета.";return false;}
            var item=string.IsNullOrEmpty(itemId)?null:InventoryStacks.Find(actor,itemId);
            if(!string.IsNullOrEmpty(itemId) && (item==null || item.count<=0))
            {reason="Нельзя назначить отсутствующий предмет.";return false;}
            Set(actor,slot,item);
            actor.weaponSelectionRevision++;actor.revision++;return true;
        }
        private static void Set(ActorState actor,string slot,ItemStack item)
        {
            var reference=Binding(actor.weaponShortcuts,slot);
            actor.weaponShortcuts.RemoveAll(value=>value.slot==slot);
            if(item!=null)
            {
                reference??=new WeaponShortcut {slot=slot};
                reference.item=item.id;actor.weaponShortcuts.Add(reference);
            }
        }
        // Only the binding is owner input. Resolve merged stacks on the host and keep its slot extensions.
        internal static bool MergeBindings(ActorState current,ActorState incoming)
        {
            var proposed=incoming.weaponShortcuts;
            if(proposed==null || proposed.Count>keys.Count) return false;
            int mask=0;
            foreach(var entry in proposed)
            {
                if(entry==null || string.IsNullOrEmpty(entry.item))return false;
                int index=Array.IndexOf(slotNames,entry.slot);
                if(index<0 || (mask & (1<<index))!=0) return false;
                mask|=1<<index;
            }
            bool changed=false;
            foreach(string slot in keys)
            {
                var before=Binding(current.weaponShortcuts,slot);
                var after=Binding(proposed,slot);
                if(before?.item==after?.item)continue;
                ItemStack target=null;
                if(after!=null)
                {
                    target=InventoryStacks.Find(current,after.item);
                    var source=InventoryStacks.Find(incoming,after.item);
                    if(target==null || source==null || source.count<=0 || target.count<=0 ||
                        target.definition!=source.definition || target.id==before?.item)continue;
                }
                Set(current,slot,target);
                changed=true;
            }
            return changed;
        }
        public static bool Contains(string slot)
        =>Array.IndexOf(slotNames,slot)>=0;
    }
    public interface IItemActionRule {string Action(ItemStack item);}
    public sealed class StandardItemActions : IItemActionRule
    {
        public const string Equip="equip",Heal="heal",Hold="hold",Toss="toss",Wear="wear",Consume="consume",ReadSkillBook="read-skill-book";
        public const string RepairWeapon="repair-weapon";
        public const string InstallModule="install-module";
        public const string OpenKit="open-kit";
        public const string Unlock="unlock",ReadNote="read-note",Return="return-hub";
        public const string CallPet="call-pet",FeedPet="feed-pet";
        public const string SelectAmmo="select-ammo";
        public const string Paint="paint";
        // Consume: an item taken for its effect on the player — a radiation cure (ItemRadiationCures).
        public string Action(ItemStack item)=>item==null?null:WeaponInventory.IsEquippable(item)?Equip:
            AmmoVariants.Selectable(item.definition)?SelectAmmo:
            item.definition=="heal"?Heal:item.definition is "rep" or "item:rep"?RepairWeapon:Remains.Content.ProgressionCatalog.IsProgressionPotion(item.definition) ||
                Remains.Content.ItemRadiationCures.Amount(item.definition)>0?Consume:
            Remains.Content.CraftingCatalog.ModuleKey(item.definition)!=null?InstallModule:
            CraftingStation.PortableKind(item.definition)!=null?OpenKit:
            LockTools.Kind(item.definition)!=0?Unlock:
            item.definition==PhoenixFriendship.Whistle?CallPet:item.definition==PhoenixFriendship.Cookie?FeedPet:
            ReturnRune.IsRune(item.definition)?Return:
            Remains.Content.PaintPalette.Find(item.definition)!=null?Paint:
            Remains.Content.ProgressionCatalog.Original.IsProgressionBook(item.definition)?ReadSkillBook:
            Remains.Content.InventoryNotes.Key(item.definition)!=null?ReadNote:CosmeticEquipment.IsWearable(item)?Wear:Hold;
    }
}
