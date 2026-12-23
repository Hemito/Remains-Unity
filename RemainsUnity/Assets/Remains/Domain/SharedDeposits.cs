using System;

namespace Remains.Domain
{
    [Serializable]
    public sealed class PendingDeposit : Remains.Serialization.ExtensibleState
    {
        public string transaction,source,containerId;
        public ItemStack item;
        public long preparedRevision;
    }
    public readonly struct DepositContext
    {
        public readonly LootAccessContext access;
        public readonly string itemId,definition;
        public readonly int count,availableCount;
        public readonly string purpose;
        public readonly bool looseTarget;
        public DepositContext(ActorState source,InventorySource destination,ItemStack item,int amount)
            :this(source,destination,item,amount,InventoryTransactions.DepositPurpose) {}
        public DepositContext(ActorState source,InventorySource destination,ItemStack item,int amount,string purpose)
        {access=new LootAccessContext(source,destination);itemId=item.id;definition=item.definition;count=amount;availableCount=item.count;this.purpose=purpose;looseTarget=destination.IsLooseItem;}
    }
    public interface IDepositRule {string AccessRejection(LootAccessContext context);string Rejection(DepositContext context);}
    public sealed class NearbyDepositRule : IDepositRule
    {
        private readonly NearbyLootRule access=new();
        public string AccessRejection(LootAccessContext context)=>access.AccessRejection(context);
        public string Rejection(DepositContext context)=>CampaignArmory.Issued(context.itemId)?DepositNotice.Reserved:
            context.looseTarget && context.purpose!=InventoryTransactions.TossPurpose?
            DepositNotice.Loose:null;
    }

    // Domain transaction only. The coordinator must persist/replicate Prepare before allowing Commit.
    public sealed class SharedDeposits
    {
        private readonly WorldState world;
        private readonly IDepositRule rule;
        public SharedDeposits(WorldState world,IDepositRule rule=null)
        {this.world=world;this.rule=rule??new NearbyDepositRule();}
        public bool Prepare(string transaction,ActorState source,string containerId,string itemId,int quantity,out string reason,bool levelPaused=false)
            =>Prepare(transaction,source,containerId,itemId,quantity,out reason,levelPaused,InventoryTransactions.DepositPurpose);
        public bool Prepare(string transaction,ActorState source,string containerId,string itemId,int quantity,out string reason,bool levelPaused,string purpose)
        {
            reason=DepositNotice.Duplicate;
            if(InventoryTransactions.Contains(world,transaction)) return false;
            if(levelPaused) {reason=InventoryTransactions.PausedReason;return false;}
            reason=DepositNotice.Missing;
            var destination=InventorySource.Resolve(world,containerId);
            if(source==null || world.Find(source.id)!=source || destination==null || destination.Part is ContainerState {trialSealed:true}) return false;
            var item=InventoryStacks.Find(source,itemId);
            reason=DepositNotice.Quantity;
            if(item==null || item.count<=0 || quantity<0 || quantity>item.count) return false;
            if(CampaignArmory.Issued(item.id)) {reason=DepositNotice.Reserved;return false;}
            int amount=quantity==0?item.count:quantity;
            reason=rule.AccessRejection(new LootAccessContext(source,destination))??rule.Rejection(new DepositContext(source,destination,item,amount,purpose));
            if(reason!=null) return false;
            var reserved=item.ReservedCopy(amount);
            if(!InventoryJournal.Debit(source,transaction,item.id,amount))
            {reason=DepositNotice.Debited;return false;}
            WeaponInventory.ClearConsumedSelection(source,item.id);
            source.revision++;world.revision++;
            world.pendingDeposits.Add(new PendingDeposit {transaction=transaction,source=source.id,containerId=containerId,item=reserved,preparedRevision=world.revision});
            return true;
        }
        public bool Commit(string transaction)=>Finish(transaction,false);
        public bool Cancel(string transaction)=>Finish(transaction,true);
        private bool Finish(string transaction,bool cancel)
        {
            if(world.completedTransactions.Contains(transaction)) return false;
            var pending=world.pendingDeposits.Find(p=>p.transaction==transaction);
            if(pending==null) return false;
            if(cancel)
            {
                var source=world.Find(pending.source)??throw new InvalidOperationException($"Нет отправителя резерва: transaction={transaction}, actor={pending.source}.");
                InventoryStacks.Add(source,pending.item);source.revision++;
            }
            else
            {
                var destination=InventorySource.Resolve(world,pending.containerId)??throw new InvalidOperationException($"Нет контейнера резерва: transaction={transaction}, container={pending.containerId}.");
                destination.Add(pending.item);WorldChanges.Mark(world,destination.Part);
            }
            world.pendingDeposits.Remove(pending);world.completedTransactions.Add(transaction);world.revision++;
            return true;
        }
    }
    public static class InventoryTransactions
    {
        public const string DepositPurpose="deposit",TossPurpose="toss";
        public const string PausedReason=DepositNotice.Paused;
        public static bool Contains(WorldState world,string id)=>string.IsNullOrEmpty(id) || world.completedTransactions.Contains(id) ||
            world.pendingGrants.Exists(p=>p.transaction==id) || world.pendingDeposits.Exists(p=>p.transaction==id);
    }
}
