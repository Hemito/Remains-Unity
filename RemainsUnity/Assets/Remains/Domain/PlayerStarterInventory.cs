using Remains.Content;
namespace Remains.Domain
{
    public static class PlayerStarterInventory
    {
        public static void InitializeEmpty(ActorState actor)
        {
            if(actor.inventory.Count!=0 || actor.weaponShortcuts.Count!=0 || actor.weaponInventoryVersion!=0 || HeldItemSelection.HasSelection(actor))
                throw new System.InvalidOperationException("Ожидался новый персонаж без вещей: "+actor.character);
            actor.weapon=null;
            actor.equippedWeaponItem=null;
            actor.loadoutVersion=actor.weaponInventoryVersion=1;
            actor.weaponSelectionRevision=1;
        }

        // Комплект только для изолированных проверок оружия и предметов.
        public static void Give(ActorState actor)
        {
            if(actor.inventory.Count!=0 || actor.weaponInventoryVersion!=0)
                throw new System.InvalidOperationException("Стартовое оснащение можно выдать только новому персонажу: "+actor.character);
            InventoryStacks.Add(actor,SharedInventory.Create("heal",5));
            InventoryStacks.Add(actor,SharedInventory.Create("grenade",5));
            InventoryStacks.Add(actor,SharedInventory.Create("item:screwdriver",1));
            var flashlight=InventoryStacks.Add(actor,SharedInventory.Create(LightTestItems.Flashlight,1));
            actor.weaponShortcuts.Add(new WeaponShortcut {slot="5",item=flashlight.id});
            string[] weapons={"spear","crowbar","pistol","energy"};
            for(int i=0;i<weapons.Length;i++)
            {
                var definition=WeaponCatalog.Get(weapons[i]);
                var item=SharedInventory.Create(definition.id,1);
                item.weaponState=new WeaponItemState {rounds=definition.magazineSize,conditionFraction=1};
                actor.inventory.Add(item);actor.weaponShortcuts.Add(new WeaponShortcut {slot=(i+1).ToString(),item=item.id});
                if(actor.weapon==definition.id) actor.equippedWeaponItem=item.id;
                if(!string.IsNullOrEmpty(definition.ammo)) InventoryStacks.Add(actor,SharedInventory.Create(definition.ammo,definition.magazineSize*3));
            }
            // No visual equipment in the kit (PT-20261103-26): the hidden item menu gives what a test needs.
            actor.loadoutVersion=actor.weaponInventoryVersion=1;actor.weaponSelectionRevision=1;
        }
    }
}
