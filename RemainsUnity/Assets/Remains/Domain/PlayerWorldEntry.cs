using System;
using System.Linq;
using System.Collections.Generic;
using Remains.Serialization;

namespace Remains.Domain
{
    // Personal progress follows the character. A disconnected body outside the hub
    // remains world-owned until that same body is resumed, including its consequences.
    public static class PlayerWorldEntry
    {
        public static ActorState Reconcile(WorldState world,ActorState saved,ActorState profile,out string notice)
        {
            notice=null;
            if(saved==null) return profile;
            if(!saved.player || saved.connected || profile!=null && (!profile.player || profile.character!=saved.character))
                throw new InvalidOperationException($"Нельзя согласовать вход персонажа: world={world.worldId}, actor={saved.id}, character={saved.character}, connected={saved.connected}.");
            if(saved.level!="hub")
            {
                if(profile!=null && (StateJson.ToJson(profile.inventory)!=StateJson.ToJson(saved.inventory) ||
                    StateJson.ToJson(profile.appearance)!=StateJson.ToJson(saved.appearance) || profile.health!=saved.health))
                    notice=$"Персонаж {saved.character} возвращается в оставленное тело: его здоровье, вещи и последствия в этом мире сохранены. Отличающийся личный профиль не объединяется с телом автоматически.";
                if(profile?.progression!=null)
                    saved.progression=StateJson.Copy(profile.progression);
                if(saved.organs!=null) saved.organs.Sync(saved.progression??=new CharacterProgression());
                CarriedItems.Bind(saved);
                CosmeticEquipment.ReconcileInventory(saved);return saved;
            }
            if(profile==null)
                throw new InvalidOperationException($"Для входа из хаба нужен личный профиль: world={world.worldId}, actor={saved.id}, character={saved.character}. Сохранённая копия мира не заменяет библиотеку персонажей.");
            var result=profile.Copy();
            if(result.progression==null && saved.progression!=null)
                result.progression=StateJson.Copy(saved.progression);
            // Reapply only coordinated, recorded debits not yet present in this profile.
            // Never merge unrelated personal journals or restore stale weapon state.
            var pendingIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var pending in world.pendingDeposits)
                if(pending.source==saved.id) pendingIds.Add(pending.transaction);
            var coordinated=new List<InventoryUse>();
            if(saved.inventoryUses.Count>0 && (world.completedTransactions.Count>0 || pendingIds.Count>0))
            {
                // Keep the index bounded by this character's history, even in a long-lived shared world.
                var recorded=new HashSet<string>(saved.inventoryUses.Select(use=>use.id),StringComparer.Ordinal);
                recorded.IntersectWith(world.completedTransactions);
                foreach(var use in saved.inventoryUses)
                    if(recorded.Contains(use.id) || pendingIds.Contains(use.id)) coordinated.Add(use);
                pendingIds.ExceptWith(coordinated.Select(use=>use.id));
            }
            if(pendingIds.Count!=0)
                throw new InvalidOperationException($"Не найден журнал резерва: world={world.worldId}, actor={saved.id}, transaction={pendingIds.First()}. Вход отменён, исходные состояния сохранены.");
            var profileUses=new Dictionary<string,InventoryUse>(StringComparer.Ordinal);
            if(coordinated.Count>0)
                foreach(var use in result.inventoryUses)
                    if(use.id!=null) profileUses.TryAdd(use.id,use);
            foreach(var use in coordinated)
            {
                if(use.id!=null && profileUses.TryGetValue(use.id,out var existing) && StateJson.ToJson(existing)!=StateJson.ToJson(use))
                    throw new InvalidOperationException($"Различается журнал операции: world={world.worldId}, actor={saved.id}, transaction={use.id}. Автоматическое объединение отменено.");
            }
            var debitJournal=new ActorState {inventoryUses=coordinated};
            if(!InventoryJournal.Merge(result,debitJournal,out var inventory,out var uses))
                throw new InvalidOperationException($"Личный профиль не согласуется с подтверждённым расходом: world={world.worldId}, actor={saved.id}. Вход отменён, копии сохранены; требуется восстановление согласованной пары мира и персонажа.");
            result.inventory=inventory;result.inventoryUses=uses;
            CarriedItems.Bind(result);
            CosmeticEquipment.ReconcileInventory(result);
            foreach(var use in coordinated)
                foreach(var debit in use.debits) WeaponInventory.ClearConsumedSelection(result,debit.item);
            result.id=saved.id;result.character=saved.character;result.player=true;
            CampaignSuit.Transfer(result,saved.level);
            result.level=saved.level;result.x=saved.x;result.y=saved.y;result.facing=saved.facing;
            result.generation=saved.generation;result.lifecycleSequence=saved.lifecycleSequence;
            result.revision=Math.Max(saved.revision,result.revision);
            result.connected=false;result.owner=null;result.target=null;
            result.vx=result.vy=0;result.climbing=result.crouched=false;
            result.attackBusy=false;result.attackRemaining=0;result.attackId=result.attackTarget=null;
            ActorPose.Select(result,result.down?"down":"idle");
            return result;
        }
    }
}
