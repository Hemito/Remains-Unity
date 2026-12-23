namespace Remains.Domain
{
    public static class DoorRequestRules
    {
        public static double HoldSeconds(WorldState world,DoorState door)=>
            door!=null && world.trials?.ContainsKey(door.level)==true
                ?Remains.Content.FactoryContentSources.Security(world,door.level)?.DoorHold(door.id)
                    ??throw new System.InvalidOperationException($"Не подготовлены правила двери {door.id} испытания {door.level}.")
                :0;

        public static bool DurationAllowed(WorldState world,ActorState actor,DoorState door,double seconds)=>
            double.IsFinite(seconds) && seconds>=0 && (!actor.player || seconds>=HoldSeconds(world,door));

        public static ActorState ResolveActor(WorldState world,ActorState connectedPlayer,string actorId,out string reason)
        {
            reason=null;
            if(world==null || connectedPlayer==null || !connectedPlayer.player || !connectedPlayer.connected ||
                string.IsNullOrEmpty(connectedPlayer.owner) || string.IsNullOrEmpty(actorId))
            {reason="Нет подключённого владельца запроса двери.";return null;}
            var actor=world.Find(actorId);
            if(actor==null || actor.owner!=connectedPlayer.owner || actor.player && actor.id!=connectedPlayer.id)
            {reason="Управление этим персонажем принадлежит другому участнику.";return null;}
            return actor;
        }
        // Actor must be resolved by the transport from the authenticated connection.
        public static DoorChange Apply(WorldState world,ActorState actor,string worldId,string doorId,
            int generation,int lifecycle,long revision,bool open,bool paused,IDoorAccessRule access,out string reason,double heldSeconds=0,double now=0)
        {
            reason=null;
            if(world==null || world.worldId!=worldId) reason="Мир изменился. Взаимодействие с дверью отменено.";
            else if(actor==null || actor.generation!=generation || actor.lifecycleSequence!=lifecycle)
                reason="Состояние персонажа изменилось. Взаимодействие с дверью отменено.";
            else if(paused) reason="Локация на паузе: взаимодействие с дверью недоступно.";
            if(reason!=null) return DoorChange.Rejected;
            var door=world.FindDoor(doorId);
            if(!DurationAllowed(world,actor,door,heldSeconds))
            {reason="Состояние двери уже изменилось. Повторите взаимодействие.";return DoorChange.Rejected;}
            bool occupied=door!=null && door.open && !open && DoorOccupancy.IsOccupied(world,door);
            var change=DoorOperations.SetOpen(door,actor,revision,open,access,occupied,out reason);
            if(change==DoorChange.Changed)
            {
                TrialSwitch.ScheduleClose(door,now);
                WorldChanges.Mark(world,door);
                Remains.Content.FactoryContentSources.ActivateDoorTrap(world,door);
            }
            return change;
        }
    }
}
