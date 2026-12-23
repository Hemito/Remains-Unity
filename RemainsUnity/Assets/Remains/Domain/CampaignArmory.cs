using System;
using Remains.Content;

namespace Remains.Domain
{
    // Equipment belongs to the suit on the world body. Personal copies and loot
    // must not acquire it. Ordinary items of the same model keep their own IDs.
    internal static class CampaignArmory
    {
        private const string Prefix="suit:";
        private static readonly string[] models={"a_fire","a_energ","a_expl","a_magic","a_melee"};
        public static bool Issued(string itemId)=>itemId!=null && itemId.Length==Prefix.Length+32 &&
            itemId.StartsWith(Prefix,StringComparison.Ordinal) && Guid.TryParseExact(itemId.AsSpan(Prefix.Length),"N",out _);

        public static void Reconcile(ActorState actor)
        {
            if(!actor.player || actor.weaponInventoryVersion!=1)return;
            if(!CampaignSuit.Active(actor)) {Remove(actor);return;}
            foreach(string model in models)
            {
                string key=OriginalWeaponIds.Runtime(model,0);
                if(actor.inventory.Exists(i=>i.definition==key && Issued(i.id)))continue;
                var definition=WeaponCatalog.Get(key);
                var item=SharedInventory.Create(key,1);
                item.id=Prefix+item.id;
                item.weaponState=new WeaponItemState {rounds=definition.magazineSize,conditionFraction=1};
                InventoryStacks.Add(actor,item);
                foreach(string slot in ItemShortcuts.Keys)
                {
                    if(actor.weaponShortcuts.Exists(s=>s.slot==slot))continue;
                    if(!ItemShortcuts.Assign(actor,slot,item.id,out string reason))
                        throw new InvalidOperationException($"Броня аликорна, персонаж {actor.id}, оружие {key}, ячейка {slot}. {reason}");
                    break;
                }
                actor.revision++;
            }
        }

        public static void Remove(ActorState actor)
        {
            if(actor.inventory.RemoveAll(i=>Issued(i.id))==0)return;
            actor.weaponShortcuts.RemoveAll(s=>Issued(s.item));
            if(Issued(actor.equippedWeaponItem))
            {
                actor.equippedWeaponItem=null;
                actor.weapon=null;
            }
            if(Issued(actor.heldItemId))HeldItemSelection.Clear(actor);
            actor.weaponSelectionRevision++;
            actor.revision++;
            CarriedItems.Bind(actor,true);
        }
    }
}
