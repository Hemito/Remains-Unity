using System.Collections.Generic;
using Mirror;
using Remains.Content;
using Remains.Domain;

namespace Remains.Networking
{
    public struct SatsReservationMessage : NetworkMessage
    {
        public string actor,world,level,item;
        public int generation,lifecycle;
        public bool active;
    }

    public sealed partial class CoopSession
    {
        private readonly Dictionary<string,SatsReservationMessage> reservations=new();
        public readonly Remains.Gameplay.SatsQueue Sats=new();

        public void ReservePlan(ActorState actor,bool active)
        {
            SendToServer(new SatsReservationMessage {actor=actor.id,world=World.worldId,level=actor.level,
                item=actor.equippedWeaponItem,generation=actor.generation,lifecycle=actor.lifecycleSequence,active=active});
        }

        private void UpdateReservation(NetworkConnectionToClient connection,SatsReservationMessage message)
        {
            if(ServerWorld==null || ServerWorld.worldId!=message.world ||
                !owners.TryGetValue(connection.connectionId,out string owner) ||
                !playerIds.TryGetValue(owner,out string id) || id!=message.actor) return;
            if(!message.active) {reservations.Remove(id);return;}
            if(ServerWorld.Find(id) is {connected:true,down:false} actor && Matches(actor,message))
                reservations[id]=message;
        }

        private static bool Matches(ActorState actor,SatsReservationMessage message)
            =>!Stimulants.AttackBlocked(actor) && actor.generation==message.generation && actor.lifecycleSequence==message.lifecycle &&
                actor.level==message.level && actor.equippedWeaponItem==message.item;

        internal bool HasReservation(ActorState actor)
        {
            if(!reservations.TryGetValue(actor.id,out var message)) return false;
            if(actor.connected && !actor.down && Matches(actor,message)) return true;
            reservations.Remove(actor.id);
            return false;
        }

        private bool TrySatsCharge(ActorState actor,WeaponDefinition definition,AttackEvent attack,out float charge)
        {
            charge=0;
            if(attack.sats==null) return true;
            if(!actor.player || actor.down || !actor.connected || !HasReservation(actor) ||
                Pause.IsServerPaused(actor.level) || !HostSpendsShot(actor,definition) ||
                WeaponInventory.Selected(actor)?.definition!=definition.id ||
                !ProgressionCatalog.Original.PlanPrice(actor.progression,definition.id,out float price,out int count) ||
                !attack.sats.Resolve(ServerWorld,actor,CurrentServerInteractionRoom(actor.level),definition.range,out _))
                return false;
            charge=price/count;
            return SatsPoints.Available(actor)+.0001f>=charge;
        }
    }
}
