using Mirror;
using Remains.Domain;

namespace Remains.Networking
{
    public struct AmmoSelection : NetworkMessage
    {
        public string world,weaponItem,stack;
        public int generation,lifecycle;
        public long revision;
    }
    public sealed partial class CoopSession
    {
        public void SelectAmmo(ItemStack stack)
        {
            var actor=LocalActor;
            if(!NetworkClient.isConnected || Travel.Pending || !AmmoVariants.CanSelect(actor,stack) || Pause.IsPaused(actor.level))return;
            var weapon=WeaponInventory.Selected(actor);
            PublishActor(actor);
            SendToServer(new AmmoSelection {world=World.worldId,weaponItem=weapon.id,stack=stack.id,
                generation=actor.generation,lifecycle=actor.lifecycleSequence,revision=weapon.weaponState.revision});
        }
        private void ReceiveAmmo(NetworkConnectionToClient connection,AmmoSelection command)
        {
            var actor=ConnectedActor(connection);
            if(actor==null || ServerWorld.worldId!=command.world || actor.generation!=command.generation ||
                actor.lifecycleSequence!=command.lifecycle || Pause.IsServerPaused(actor.level) ||
                WeaponInventory.Selected(actor) is not {weaponState:not null} item || item.id!=command.weaponItem ||
                item.weaponState.revision!=command.revision || string.IsNullOrEmpty(command.stack))return;
            if(!AmmoVariants.Select(actor,InventoryStacks.Find(actor,command.stack)))return;
            PublishHostWeaponState(actor);
            QueueProgressionRecovery();
        }
    }
}
