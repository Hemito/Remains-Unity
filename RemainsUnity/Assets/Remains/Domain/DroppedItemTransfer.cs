using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // A loose item uses the same recoverable inventory transfer as a container deposit.
    // The empty target and pending item are saved together before the item becomes claimable.
    public static class DroppedItemTransfer
    {
        public const float Width=.35f,Height=.3f;
        public static bool HasPreparedShape(string definition)=>MineRules.PlacedWeapon(definition)!=null || Remains.Content.DroppedItemShapeCatalog.TryGet(definition,out _);
        // A loose body's opaque, oriented artwork bounds; mines retain their authored world-scale body.
        public static Vector2 Size(string definition,float angle=0,bool mirrored=false)
        {
            string mine=MineRules.PlacedWeapon(definition);
            if(mine==null) return Remains.Content.DroppedItemShapeCatalog.Require(definition).WorldBounds(angle,mirrored).size;
            var profile=Remains.Content.WeaponCatalog.Get(mine).mine;
            return new Vector2(profile.width,profile.height);
        }
        public static ContainerState Preview(ActorState actor,string transaction,string definition,Vector2 origin,Vector2 velocity,float angle=0,bool mirrored=false)
        {
            var size=Size(definition,angle,mirrored);
            var centre=MineRules.PlacedWeapon(definition)==null?
                Remains.Content.DroppedItemShapeCatalog.Require(definition).WorldBounds(angle,mirrored).center:Vector2.zero;
            return new ContainerState {id="drop:"+transaction,definition="loose-item",presentationItem=definition,level=actor.level,
                x=origin.x+centre.x,y=origin.y+centre.y,vx=velocity.x,vy=velocity.y,width=size.x,height=size.y,anchorHeight=size.y*.5f,presentationAngle=angle,presentationMirrored=mirrored,
                mass=.1f,owner=actor.owner,generation=1};
        }
        public static bool Prepare(WorldState world,ActorState actor,string transaction,string itemId,int quantity,
            Vector2 origin,Vector2 velocity,IDepositRule rule,out string reason,bool paused=false,float angle=0,bool mirrored=false)
        {
            reason=DepositNotice.Origin;
            if(actor==null || !actor.player || !actor.connected || actor.down ||
                !float.IsFinite(angle) || !float.IsFinite(origin.x) || !float.IsFinite(origin.y) || !float.IsFinite(velocity.sqrMagnitude) ||
                Vector2.Distance(origin,actor.Position)>2 || InventoryTransactions.Contains(world,transaction)) return false;
            var item=InventoryStacks.Find(actor,itemId);
            if(item==null || quantity<0) return false;
            if(CampaignArmory.Issued(item.id)) {reason=DepositNotice.Reserved;return false;}
            int available=InventoryAvailability.Count(actor,item),amount=quantity==0?available:quantity;
            if(amount<=0 || amount>available) return false;
            if(!HasPreparedShape(item.definition))
            {
                reason=DepositNotice.Shape;
                Debug.LogWarning($"Бросок отклонён без расхода предмета: actor={actor.id}, item={item.id}, definition={item.definition}, transaction={transaction}; нет формы изображения.");
                return false;
            }
            string id="drop:"+transaction;
            var drop=Preview(actor,transaction,item.definition,origin,velocity,angle,mirrored);
            if(!WorldProps.TryAppendDrop(world,drop)) return false;
            if(new SharedDeposits(world,rule).Prepare(transaction,actor,id,item.id,amount,out reason,paused,InventoryTransactions.TossPurpose)) return true;
            // The deposit rule normally leaves the appended target at the tail.
            // A changed count invalidates the index on its next lookup.
            int last=world.containers.Count-1;
            if(last>=0 && ReferenceEquals(world.containers[last],drop)) world.containers.RemoveAt(last);
            else world.containers.Remove(drop);
            return false;
        }
        private static bool EmptyDrop(ContainerState container)=>container.presentationItem!=null && container.items.Count==0;
        private static int PruneUnreserved(WorldState world)
        {
            HashSet<string> reserved=null;
            return world.containers.RemoveAll(container=>
            {
                if(!EmptyDrop(container)) return false;
                if(reserved==null)
                {
                    reserved=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var deposit in world.pendingDeposits) reserved.Add(deposit.containerId);
                    foreach(var grant in world.pendingGrants) reserved.Add(grant.containerId);
                }
                return !reserved.Contains(container.id);
            });
        }
        public static bool PruneEmpty(WorldState world)
        {
            if(world.containers.Count==0) return false;
            int count=world.pendingDeposits.Count==0 && world.pendingGrants.Count==0
                ?world.containers.RemoveAll(EmptyDrop):PruneUnreserved(world);
            if(count>0) world.revision++;
            return count>0;
        }
    }
}
