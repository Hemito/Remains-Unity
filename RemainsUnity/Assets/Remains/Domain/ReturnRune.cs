namespace Remains.Domain
{
    // A rune is a one-way departure, never a trial objective or a map unlock.
    public static class ReturnRune
    {
        public static bool IsRune(string definition)=>definition is "item:retr" or "retr";

        public static string Rejection(WorldState world,ActorState actor,string itemId)
        {
            if(world==null || actor is not {player:true,connected:true,down:false,health:>0} ||
               !WorldFactories.IsMainLevel(WorldFactories.ParentLevel(actor.level)))return TravelNotice.Unavailable;
            var stack=InventoryStacks.Find(actor,itemId);
            if(stack==null || !IsRune(stack.definition) || InventoryAvailability.Count(actor,stack)<1)return TravelNotice.Changed;
            return world.IsTargeted(actor) || world.campaign?.fallsAlarm?.BlocksDeparture(world,actor)==true ||
                world.campaign?.post?.alarm?.BlocksDeparture(world,actor,EnclavePostState.Level)==true
                ?TravelNotice.Combat:null;
        }

        // Called synchronously after the host has prepared and validated the destination.
        public static bool TryReturn(WorldState world,ActorState actor,string itemId,string request,RoomLayout hub)
        {
            // TravelRules checks the level. The authored layout ID may differ in other worlds.
            if(hub==null || string.IsNullOrEmpty(request) || Rejection(world,actor,itemId)!=null)return false;
            string transaction="return-rune:"+request;
            if(InventoryTransactions.Contains(world,transaction))return false;
            var stack=InventoryStacks.Find(actor,itemId);
            if(!SharedInventory.Consume(actor,stack.definition,stack.id,transaction))return false;
            world.completedTransactions.Add(transaction);
            TravelRules.Apply(actor,"hub",hub);
            WorldChanges.Mark(world,actor);
            return true;
        }
    }
}
