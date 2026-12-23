using System;
using UnityEngine;

namespace Remains.Domain
{
    public interface IDoorAccessRule
    {
        string Rejection(ActorState actor,DoorState door);
    }
    public sealed class NearbyDoorAccess : IDoorAccessRule
    {
        private readonly float distance;
        public NearbyDoorAccess(float distance=2)
        {
            if(!float.IsFinite(distance) || distance<=0) throw new ArgumentOutOfRangeException(nameof(distance));
            this.distance=distance;
        }
        public string Rejection(ActorState actor,DoorState door)
        {
            if(door==null || !door.CanUse(actor)) return "Этот проём недоступен для взаимодействия.";
            if(actor==null || actor.player && !actor.connected) return "Для взаимодействия нужен действующий персонаж.";
            if(!actor.player && (!Remains.Content.ActorTypes.Get(actor.actorType).canUseDoors || string.IsNullOrEmpty(actor.owner)))
                return "Этот персонаж не может пользоваться дверями.";
            if(actor.down) return "Без сознания нельзя открыть дверь.";
            if(!actor.player && (ActorHoldRules.Active(actor) || actor.attackBusy)) return "Персонаж занят и не может открыть дверь.";
            if(actor.level!=door.level) return "Дверь находится в другой локации.";
            if(!float.IsFinite(actor.x) || !float.IsFinite(actor.y) || door.DistanceTo(actor.Position)>distance)
                return "Подойдите ближе к двери.";
            return null;
        }
    }
    public enum DoorChange { Rejected, Unchanged, Changed }
    public static class DoorOperations
    {
        // Interact.act and command("hack") perform the field action on success (once=1).
        // Grouped command("unlock") only releases the lock. The caller owns the revision.
        internal static void ReleaseLock(DoorState door,bool activate)
        {
            if(door.skillLock!=null)door.skillLock.unlocked=true;
            if(activate && door.definition=="door4" && door.CanInteract)door.open=true;
        }

        // The caller coordinates requests, pause and occupancy. This pure domain
        // operation never assumes that the host simulates player movement.
        public static DoorChange SetOpen(DoorState door,ActorState actor,long expectedRevision,bool desiredOpen,
            IDoorAccessRule access,bool closingVolumeOccupied,out string reason)
        {
            if(door==null) {reason="Дверь больше недоступна.";return DoorChange.Rejected;}
            door.Validate();
            if(!door.CanUse(actor)) {reason="Этот проём недоступен для взаимодействия.";return DoorChange.Rejected;}
            if(access==null) throw new ArgumentNullException(nameof(access));
            reason=access.Rejection(actor,door);
            if(reason!=null) return DoorChange.Rejected;
            if(expectedRevision!=door.revision)
            {reason="Состояние двери уже изменилось. Повторите взаимодействие.";return DoorChange.Rejected;}
            if(door.open==desiredOpen) return DoorChange.Unchanged;
            if(desiredOpen && door.alarmLevel>0) {reason=FactoryPanel.SignalText();return DoorChange.Rejected;}
            if(desiredOpen && door.Locked) {reason=NearbyLootRule.LockActionText();return DoorChange.Rejected;}
            if(!desiredOpen && closingVolumeOccupied)
            {reason="Проём занят: дверь нельзя закрыть.";return DoorChange.Rejected;}
            if(door.revision==long.MaxValue) throw new InvalidOperationException($"Исчерпан счётчик изменений двери {door.id}.");
            if(desiredOpen && door.campaignKey==CampaignKeys.Cellar)door.switchLocked=false;
            door.open=desiredOpen;door.revision++;return DoorChange.Changed;
        }
    }
}
