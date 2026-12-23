namespace Remains.Domain
{
    public readonly struct LootAccessContext
    {
        public readonly string actorId,actorLevel,containerId,containerLevel;
        public readonly bool connected,down,body,bodyDown,bodyPresent;
        public readonly string bodyActorId;
        public readonly float distance;
        public readonly int lockLevel, mineLevel;
        public readonly bool skillLocked,alarmArmed;
        public LootAccessContext(ActorState actor,InventorySource container)
        {
            body=container.Body!=null;bodyDown=ActorSessionRules.IsPassive(container.Body);bodyPresent=ActorPresence.IsPresent(container.Body);bodyActorId=container.Body?.id;
            actorId=actor.id;actorLevel=actor.level;containerId=container.id;containerLevel=container.level;
            connected=actor.connected;down=actor.down;distance=UnityEngine.Vector2.Distance(actor.Position,container.Position);
            lockLevel=container.LockLevel;mineLevel=container.MineLevel;skillLocked=container.HasSkillLock;
            alarmArmed=container.Part is ContainerState {AlarmArmed:true};
        }
    }
    public readonly struct LootClaimContext
    {
        public readonly LootAccessContext access;
        public readonly string itemId,definition;
        public readonly int count,availableCount;
        public LootClaimContext(LootAccessContext access,ItemStack item,int quantity=0)
        {this.access=access;itemId=item.id;definition=item.definition;availableCount=item.count;count=quantity==0?item.count:quantity;}
    }
    // Pure decisions. Reservation, ordering, durable confirmation and delivery stay in SharedInventory.
    public interface ILootRule
    {
        string AccessRejection(LootAccessContext context);
        string ClaimRejection(LootClaimContext context);
    }
    public sealed class NearbyLootRule : ILootRule
    {
        public string AccessRejection(LootAccessContext context)
        {
            if(context.body && (!context.bodyDown || !context.bodyPresent || context.bodyActorId==context.actorId)) return DepositNotice.Body;
            if(!context.connected || context.down) return DepositNotice.Incapacitated;
            if(context.actorLevel!=context.containerLevel) return DepositNotice.Level;
            if(context.distance>2) return DepositNotice.Closer;
            if(context.alarmArmed) return FactoryPanel.SignalText();
            if(context.skillLocked) return LockActionText();
            return SecurityRejection(context.lockLevel,context.mineLevel);
        }
        public static string LockActionText()=>Remains.Content.GameLocalization.Text("gui:unlock[0]/n[0]","Взломать",nameof(NearbyLootRule));
        public static string LockJammedText(int? remaining)=>remaining==0
            ?Remains.Content.GameLocalization.Original("info:unLockBlock[0]/n[0]")
            :Remains.Content.GameLocalization.Original("info:unLockZhopa[0]/n[0]");
        // Legacy levels without a supported lock type or explicit signal keep the 2026-10-14 rule.
        // Typed locks and active alarms are handled above for both withdrawals and deposits.
        public static readonly bool SecurityEnforced=false;
        public static string SecurityRejection(int lockLevel,int mineLevel)
        {
            if(!SecurityEnforced) return null;
            if(mineLevel>0) return "Контейнер заминирован. Обезвреживание пока не реализовано.";
            if(lockLevel>0) return $"Контейнер заперт (сложность {lockLevel}). Взлом пока не реализован.";
            return null;
        }
        public string ClaimRejection(LootClaimContext context)=>null;
    }
}
