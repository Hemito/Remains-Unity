using System;

namespace Remains.Domain
{
    internal static class PhoenixCompanion
    {
        public const double CallDelay=5;
        internal enum Result : byte { Unavailable, Forbidden, Called, Recalled, Recovering }

        // Only the server advances the owner's cooldown, even across a level change.
        internal static void Advance(PhoenixFriendship pet,ActorState player,double delta)
        {
            if(pet?.friend!=player.id || !player.connected || delta<=0)return;
            pet.health?.Advance(player,delta);
            if(pet.cooldown>0)
                pet.cooldown=Math.Max(0,pet.cooldown-delta);
        }

        internal static bool OwnsWhistle(PhoenixFriendship pet,ActorState player,ItemStack item)=>
            player is {player:true,connected:true,down:false,health:>0} && !string.IsNullOrEmpty(player.id) &&
            pet?.friend==player.id && item?.definition==PhoenixFriendship.Whistle &&
            InventoryAvailability.Count(player,item)>0;

        public static Result Toggle(PhoenixFriendship pet,ActorState player,string itemId,int revision,RoomLayout room)
        {
            if(pet==null || pet.whistleRevision!=revision || revision==int.MaxValue || pet.cooldown>0 ||
                string.IsNullOrEmpty(itemId) || !OwnsWhistle(pet,player,InventoryStacks.Find(player,itemId)))
                return Result.Unavailable;
            if(pet.health is {remaining:>0})return Result.Recovering;
            if(!CanFollow(player,room))return Result.Forbidden;
            pet.whistleRevision++;
            pet.recalled=!pet.recalled;
            if(pet.recalled)pet.combat?.Suspend();
            else PhoenixHealth.Call(pet,player);
            pet.cooldown=CallDelay;
            return pet.recalled?Result.Recalled:Result.Called;
        }

        internal static bool CanFollow(ActorState player,RoomLayout room)=>
            !CampaignSuit.Active(player) && !RatForm.Active(player) && !room.CompanionsDisabledAt(player.Position);
    }
}
