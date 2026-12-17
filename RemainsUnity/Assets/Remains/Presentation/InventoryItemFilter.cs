using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    // Local presentation state only; never serialized into a character or network message.
    public enum InventoryCategory { All, Weapons, Ammunition, Items, Armor, Other }
    public sealed class InventoryItemFilter
    {
        private readonly HashSet<string> ammunition;
        private readonly IItemActionRule actions;
        public InventoryItemFilter(IEnumerable<WeaponDefinition> weapons):this(weapons,new StandardItemActions()) {}
        public InventoryItemFilter(IEnumerable<WeaponDefinition> weapons,IItemActionRule actions)
        {
            this.actions=actions??throw new ArgumentNullException(nameof(actions));
            ammunition=WeaponAmmunition.CatalogIds(weapons);
        }
        public bool Includes(ItemStack item,InventoryCategory category)=>category switch
        {
            InventoryCategory.All=>true,
            InventoryCategory.Weapons=>WeaponInventory.IsEquippable(item) || LightTestItems.IsHandheldTool(item),
            InventoryCategory.Ammunition=>!WeaponInventory.IsEquippable(item) && ammunition.Contains(item.definition),
            InventoryCategory.Items or InventoryCategory.Other=>!WeaponInventory.IsEquippable(item) &&
                !LightTestItems.IsHandheldTool(item) && !ammunition.Contains(item.definition) && !CosmeticEquipment.IsWearable(item) &&
                (actions.Action(item)==StandardItemActions.Hold)==(category==InventoryCategory.Other),
            InventoryCategory.Armor=>CosmeticEquipment.IsWearable(item),
            _=>throw new ArgumentOutOfRangeException(nameof(category),category,"Неизвестная категория инвентаря.")
        };
    }
}
