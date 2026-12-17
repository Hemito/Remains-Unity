namespace Remains.Domain
{
    // The held reference is a selection, never a second copy of an inventory stack.
    public static class HeldItemSelection
    {
        public static bool HasSelection(ActorState actor)=>!string.IsNullOrEmpty(actor?.heldItemId);
        public static ItemStack Selected(ActorState actor)=>HasSelection(actor)?InventoryStacks.Find(actor,actor.heldItemId):null;
        public static bool Select(ActorState actor,string itemId,out string reason)
        {
            reason=null;
            if(actor==null || actor.weaponInventoryVersion!=1) {reason="Инвентарь предметов ещё не подготовлен.";return false;}
            var item=InventoryStacks.Find(actor,itemId);
            if(item==null || WeaponInventory.IsEquippable(item)) {reason="Этот предмет не является обычной удерживаемой вещью.";return false;}
            if(InventoryAvailability.Count(actor,item)<=0) {reason="Предмет зарезервирован для передачи или закончился.";return false;}
            actor.heldItemId=item.id;actor.flashlightOff=false;actor.heldItemPoseValid=false;actor.weaponLift=0;
            actor.weaponSelectionRevision++;actor.revision++;return true;
        }
        private static bool CanToggleFlashlight(ActorState actor)
        {
            var item=Selected(actor);
            return LightTestItems.IsHandheldTool(item) && actor.connected && !actor.down && actor.health>0 &&
                InventoryAvailability.Count(actor,item)>0;
        }

        // The owner changed the active slot while the host advanced the actor revision.
        // Resolve IDs and reservations against the current inventory. Never import an old pose or stack.
        public static bool TryApplyOwnerSelection(ActorState current,ActorState incoming)
        {
            if(!ActorMotionReplication.SameLifetime(current,incoming) || current.character!=incoming.character ||
                !current.player || !incoming.player || !current.connected || !incoming.connected ||
                current.down || incoming.down || current.health<=0 || incoming.health<=0 ||
                current.weaponInventoryVersion!=1 || incoming.weaponInventoryVersion!=1 ||
                incoming.weaponSelectionRevision<=current.weaponSelectionRevision) return false;
            bool selected=TryApplyActiveItem(current,incoming);
            if(!ItemShortcuts.MergeBindings(current,incoming))return selected;
            if(!selected)
            {
                current.revision=checked(current.revision+1);
                current.weaponSelectionRevision=incoming.weaponSelectionRevision;
            }
            return true;
        }
        private static bool TryApplyActiveItem(ActorState current,ActorState incoming)
        {
            if(HasSelection(incoming) && current.heldItemId==incoming.heldItemId)
                return TryApplyOwnerFlashlight(current,incoming);
            if(!HasSelection(incoming) && !HasSelection(current) &&
                current.equippedWeaponItem==incoming.equippedWeaponItem) return false;

            bool held=HasSelection(incoming);
            string id=held?incoming.heldItemId:incoming.equippedWeaponItem;
            if(!string.IsNullOrEmpty(id))
            {
                var item=InventoryStacks.Find(current,id);
                var proposed=InventoryStacks.Find(incoming,id);
                if(item==null || proposed==null || item.definition!=proposed.definition ||
                    InventoryAvailability.Count(incoming,proposed)<=0) return false;
            }
            if(held)
            {
                if(!Select(current,id,out _)) return false;
                current.flashlightOff=incoming.flashlightOff && LightTestItems.IsHandheldTool(Selected(current));
            }
            else if(!WeaponInventory.Select(current,id,out _)) return false;
            current.weaponSelectionRevision=incoming.weaponSelectionRevision;
            return true;
        }

        // A host inventory update may advance the actor revision concurrently with a switch.
        // Accept only the newer selection state for the same held stack, never a stale inventory or pose.
        public static bool TryApplyOwnerFlashlight(ActorState current,ActorState incoming)
        {
            if(!ActorMotionReplication.SameLifetime(current,incoming) || !current.player || !incoming.player ||
                current.character!=incoming.character || current.heldItemId!=incoming.heldItemId ||
                incoming.weaponSelectionRevision<=current.weaponSelectionRevision ||
                !CanToggleFlashlight(current) || !CanToggleFlashlight(incoming))return false;
            current.revision=checked(current.revision+1);
            current.weaponSelectionRevision=incoming.weaponSelectionRevision;
            current.flashlightOff=incoming.flashlightOff;
            return true;
        }

        public static bool ToggleFlashlight(ActorState actor)
        {
            if(!CanToggleFlashlight(actor))return false;
            actor.flashlightOff=!actor.flashlightOff;
            actor.weaponSelectionRevision++;
            actor.revision++;
            return true;
        }
        public static void Clear(ActorState actor)
        {actor.heldItemId=null;actor.flashlightOff=false;actor.heldItemPoseValid=false;actor.weaponLift=0;}
        public static void CopyPose(ActorState source,ActorState destination)
        {
            if(source.weaponSelectionRevision!=destination.weaponSelectionRevision) return;
            destination.heldItemPoseX=source.heldItemPoseX;destination.heldItemPoseY=source.heldItemPoseY;
            destination.heldItemPoseValid=source.heldItemPoseValid;
        }
    }
}
