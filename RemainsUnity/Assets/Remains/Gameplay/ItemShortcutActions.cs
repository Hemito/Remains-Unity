using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    public readonly struct ItemActionContext
    {
        public Vector2? Aim {get;}
        public bool WholeStack {get;}
        public bool ToggleEquipped {get;}
        public ItemActionContext(Vector2? aim,bool wholeStack=false,bool toggleEquipped=false)
        {Aim=aim;WholeStack=wholeStack;ToggleEquipped=toggleEquipped;}
    }
    public readonly struct ItemActionAvailability
    {
        public string ItemId {get;}
        public string ActionId {get;}
        public string Caption {get;}
        public string Rejection {get;}
        public bool Enabled=>ItemId!=null && ActionId!=null && Rejection==null;
        public ItemActionAvailability(string itemId,string actionId,string caption,string rejection)
        {ItemId=itemId;ActionId=actionId;Caption=caption;Rejection=rejection;}
    }
    public sealed class ItemShortcutActions
    {
        private sealed class Handler
        {
            public Action<ItemStack,ItemActionContext> Execute;
            public Func<ItemStack,ItemActionContext,string> Rejection,Caption;
        }
        private readonly CoopSession session;
        private (string world,string actor,int generation,int lifecycle,string level,string item) pendingReturn;
        private double confirmUntil;

        private void ConfirmReturn(ItemStack item,ItemActionContext context)
        {
            var actor=session.LocalActor;
            string reason=ReturnRune.Rejection(session.World,actor,item.id);
            if(reason!=null)
            {
                pendingReturn=default;
                session.ShowNotice(TravelNotice.Localize(reason));
                return;
            }
            var key=(session.World.worldId,actor.id,actor.generation,actor.lifecycleSequence,actor.level,item.id);
            if(pendingReturn==key && Time.unscaledTimeAsDouble<=confirmUntil)
            {
                pendingReturn=default;
                session.Travel.RequestReturn(item.id);
                return;
            }
            pendingReturn=key;
            confirmUntil=Time.unscaledTimeAsDouble+5;
            session.ShowNotice(Remains.Content.GameLocalization.UiText("items.return.confirm","Нажмите ещё раз, чтобы потратить руну и вернуться в хаб.",nameof(ItemShortcutActions)));
        }

        public Action<CraftingStation> OpenKit {get;set;}
        public Action<string> OpenNote {get;set;}
        public Action<string> SelectLockTool {get;set;}
        public Action<string> SelectPaint {get;set;}
        private readonly Dictionary<string,Handler> handlers=new(StringComparer.Ordinal);
        private readonly HashSet<string> missing=new(StringComparer.Ordinal);
        public ItemShortcutActions(CoopSession session,Action<string> equip)
        {
            this.session=session??throw new ArgumentNullException(nameof(session));
            if(equip==null) throw new ArgumentNullException(nameof(equip));
            Register(StandardItemActions.Equip,(item,context)=>equip(IsEquipped(item,context)?null:item.id),
                rejection:(item,_)=>WeaponInventory.IsEquippable(item)?null:Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.9129aea12899167c", "Этот предмет нельзя экипировать.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"),
                caption:(item,context)=>IsEquipped(item,context)?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.43d496940c2bb17a", "Убрать оружие", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.cddd8a2bb549751d", "Взять в копыта", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));
            Register(StandardItemActions.FeedPet,(item,_)=>session.FeedPhoenix(item),
                rejection:(item,_)=>PhoenixHealth.CanFeed(session.World?.campaign?.phoenix,session.LocalActor,item)
                    ?null:Remains.Content.GameLocalization.Text("info:petNot2[0]/n[0]","Действие недоступно",nameof(ItemShortcutActions)));
            Register(StandardItemActions.CallPet,(item,_)=>session.CallPhoenix(item),
                rejection:(item,_)=>PhoenixCompanion.OwnsWhistle(session.World?.campaign?.phoenix,session.LocalActor,item)
                    ?null:Remains.Content.GameLocalization.Text("info:petNot2[0]/n[0]","Действие недоступно",nameof(ItemShortcutActions)));
            Register(StandardItemActions.SelectAmmo,(item,_)=>session.SelectAmmo(item),
                rejection:(item,_)=>AmmoVariants.CanSelect(session.LocalActor,item)?null:
                    Remains.Content.GameLocalization.UiText("items.ammo.mismatch","Выберите совместимую модель с другим типом боеприпасов.",nameof(ItemShortcutActions)),
                caption:(_,_)=>Remains.Content.GameLocalization.UiText("items.ammo.select","Сменить тип и разрядить",nameof(ItemShortcutActions)));
            Register(StandardItemActions.Heal,(item,_)=>session.RequestSelfHeal(item.id),
                rejection:(item,_)=>HealingRules.Rejection(session.LocalActor,session.LocalActor,true));
            Register(StandardItemActions.ReadSkillBook,(item,_)=>session.RequestSkillBook(item.id));
            Register(StandardItemActions.Return,ConfirmReturn,
                caption:(_,_)=>Remains.Content.GameLocalization.Text("pip:retr[0]/n[0]","В базовый лагерь",nameof(ItemShortcutActions)));
            Register(StandardItemActions.Paint,(item,_)=>SelectPaint(item.id),
                rejection:(_,_)=>SelectPaint==null?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.f58da301eb9f950e","Действие предмета не подключено. Подробности в журнале.",nameof(ItemShortcutActions)):
                    PaintPage.Full(session.World)?PaintBrush.FullNotice():null,
                caption:(_,_)=>Remains.Content.GameLocalization.UiText("items.paint.action","Рисовать",nameof(ItemShortcutActions)));
            Register(StandardItemActions.ReadNote,(item,_)=>OpenNote(Remains.Content.InventoryNotes.Key(item.definition)),
                rejection:(_,_)=>OpenNote==null?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.f58da301eb9f950e","Действие предмета не подключено. Подробности в журнале.",nameof(ItemShortcutActions)):null,
                caption:(_,_)=>Remains.Content.GameLocalization.UiText("items.read.note","Прочитать",nameof(ItemShortcutActions)));
            Register(StandardItemActions.OpenKit,(item,_)=>
            {
                var actor=session.LocalActor;
                if(session.World.IsTargeted(actor))
                {
                    session.ShowNotice(Remains.Content.GameLocalization.Text("info:noUseCombat[0]/n[0]","Нельзя использовать во время боя!",nameof(ItemShortcutActions)));
                    return;
                }
                if(OpenKit==null)throw new InvalidOperationException("Не подключён экран походной станции "+item.definition);
                OpenKit(CraftingStation.ForKit(item.definition,actor.level));
            },caption:(item,_)=>CraftingStation.PortableKind(item.definition)=="mworkbench"?
                Remains.Content.GameLocalization.Text("pip:work3[0]/n[0]","Ремонт",nameof(ItemShortcutActions)):
                Remains.Content.GameLocalization.Text("pip:work1[0]/n[0]","Создать",nameof(ItemShortcutActions)));
            Register(StandardItemActions.InstallModule,(item,_)=>session.RequestSkillBook(item.id),
                rejection:(item,_)=>session.LocalActor.progression?.installedModules.Contains(Remains.Content.CraftingCatalog.ModuleKey(item.definition))==true?
                    Remains.Content.GameLocalization.UiText("items.module.installed","Этот модуль уже установлен.",nameof(ItemShortcutActions)):null,
                caption:(_,_)=>Remains.Content.GameLocalization.UiText("items.module.install","Установить",nameof(ItemShortcutActions)));
            Register(StandardItemActions.RepairWeapon,(item,_)=>session.RequestWeaponRepair(item.id));
            Register(StandardItemActions.Unlock,(item,_)=>SelectLockTool(item.id),
                rejection:(_,_)=>SelectLockTool==null?CoopSession.LockToolPrompt():null);
            // A radiation cure: the owner spends it through the inventory journal (as ammunition) and takes the radiation
            // away (PlayerRadiation.Cure); the coordinator merges the spent item.
            Register(StandardItemActions.Consume,(item,_)=>
            {
                if(Remains.Content.ProgressionCatalog.IsProgressionPotion(item.definition)) {session.RequestSkillBook(item.id);return;}
                var actor=session.LocalActor;float amount=Remains.Content.ItemRadiationCures.Amount(item.definition);
                if(!InventoryJournal.Consume(actor,item.definition,1)) {session.ShowNotice(Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.8d5d334ceba75901", "Предмет закончился или зарезервирован.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));return;}
                PlayerRadiation.Cure(actor,amount);session.PublishActor(actor);
            },rejection:(item,_)=>
            {
                var dose=Remains.Content.Restorative.Find(item.definition);
                if(dose!=null && !dose.CanUse(session.LocalActor) || !ManaHealth.Needed(item.definition,session.LocalActor.progression))
                    return Remains.Content.GameLocalization.Text("info:noMedic[0]/n[0]","@1 не требуется",nameof(ItemShortcutActions))
                        .Replace("@1",Remains.Content.ItemTextCatalog.Load().Name(dose?.key??Remains.Content.ProgressionCatalog.ItemKey(item.definition),nameof(ItemShortcutActions)));
                return !Remains.Content.ProgressionCatalog.IsProgressionPotion(item.definition) && session.LocalActor.radiation<=0?
                    Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.304a470a47e39828", "Радиации нет — лекарство не нужно.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):null;
            },caption:(_,_)=>Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.9659ad64c284dce8", "Принять", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));
            Register(StandardItemActions.Wear,(item,context)=>
            {
                if(!CosmeticEquipment.TryEquip(session.LocalActor,item.id,context.ToggleEquipped,out var reason))
                {session.ShowNotice(reason);return;}
                session.PublishActor(session.LocalActor);
            },rejection:(item,_)=>CosmeticEquipment.IsWearable(item)?null:Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.cda48623c4016582", "Для предмета не подключён внешний вид.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"),
                caption:(item,context)=>context.ToggleEquipped && CosmeticEquipment.IsEquipped(session.LocalActor,item.id)?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.d4b51f7a04de69d1", "Снять", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.05378324d95c9b4c", "Надеть", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));
            Action<ItemStack,ItemActionContext> hold=(item,context)=>
            {
                if(IsHeld(item,context)) {equip(null);return;}
                if(!HeldItemSelection.Select(session.LocalActor,item.id,out var reason)) {session.ShowNotice(reason);return;}
                session.PublishActor(session.LocalActor);
            };
            Func<ItemStack,ItemActionContext,string> holdRejection=(item,_)=>WeaponInventory.IsEquippable(item)?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.3c3836682ec3bb75", "Этот предмет не является обычной удерживаемой вещью.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):null;
            Func<ItemStack,ItemActionContext,string> holdCaption=(item,context)=>IsHeld(item,context)?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.8081e518981b3354", "Убрать из копыт", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.cddd8a2bb549751d", "Взять в копыта", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs");
            Register(StandardItemActions.Hold,hold,rejection:holdRejection,caption:holdCaption);
            Register(StandardItemActions.Toss,hold,rejection:holdRejection,caption:holdCaption); // Explicit compatibility for mods using the former action ID.
        }
        private bool IsEquipped(ItemStack item,ItemActionContext context)=>context.ToggleEquipped &&
            !HeldItemSelection.HasSelection(session.LocalActor) && session.LocalActor?.equippedWeaponItem==item.id;
        private bool IsHeld(ItemStack item,ItemActionContext context)=>context.ToggleEquipped &&
            HeldItemSelection.Selected(session.LocalActor)?.id==item.id;
        public bool UseHeldItem(Vector2 aim,bool whole=false)
        {
            var actor=session.LocalActor;
            if(!LightTestItems.IsHandheldTool(HeldItemSelection.Selected(actor)))return TryThrow(aim,whole);
            if(session.GameplayFailurePending || session.Travel.Pending || session.Pause.IsPaused(actor.level) ||
                !HeldItemSelection.ToggleFlashlight(actor))return false;
            session.PublishActor(actor);
            return true;
        }
        public bool TryThrow(Vector2 aim,bool whole=false)
        {
            if(session.GameplayFailurePending) return false;
            var actor=session.LocalActor;
            if(actor==null || !actor.connected || actor.down || session.Travel.Pending || session.Pause.IsPaused(actor.level)) return false;
            var item=HeldItemSelection.Selected(actor);
            if(item==null) {session.ShowNotice(Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.635497f7eb729e72", "Удерживаемый предмет закончился. Выберите другой предмет.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));return false;}
            if(InventoryAvailability.Count(actor,item)<=0) {session.ShowNotice(Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.aa5b6c28a5cfe979", "Предмет зарезервирован для передачи.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));return false;}
            return session.Deposits.Toss(item.id,aim,whole?0:1);
        }
        public void Register(string id,Action<ItemStack,bool,Vector2?> action,bool replace=false)
        {
            if(action==null) throw new ArgumentNullException(nameof(action));
            Register(id,(item,context)=>action(item,context.WholeStack,context.Aim),replace);
        }
        // Replacing a handler also replaces its predicate/caption; omitted delegates
        // intentionally leave only the shared actor/inventory gates, not old built-in rules.
        public void Register(string id,Action<ItemStack,ItemActionContext> action,bool replace=false,
            Func<ItemStack,ItemActionContext,string> rejection=null,Func<ItemStack,ItemActionContext,string> caption=null)
        {
            if(string.IsNullOrWhiteSpace(id) || action==null || !replace && handlers.ContainsKey(id))
                throw new InvalidOperationException("Некорректный или повторный обработчик предмета: "+id);
            handlers[id]=new Handler {Execute=action,Rejection=rejection,Caption=caption};
        }
        public bool Activate(string slot,Vector2? aim,bool whole=false)
        {
            if(session.GameplayFailurePending) return false;
            try
            {
                var item=ItemShortcuts.Get(session.LocalActor,slot);
                if(item==null) {session.ShowNotice(Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.1a7119b142fae5ce", "Быстрая клавиша не назначена или предмет закончился.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));return false;}
                // The same key again puts it away: a weapon, a held item, clothes (user 2026-11-06).
                return ActivateItem(item.id,aim,whole,toggleEquipped:true);
            }
            catch(Exception error) {Failure(slot,"разрешение быстрой клавиши",error);return false;}
        }
        public ItemActionAvailability GetAvailability(string itemId,bool toggleEquipped=false,Vector2? aim=null,bool whole=false)
            =>Resolve(itemId,new ItemActionContext(aim,whole,toggleEquipped),out _,out _);
        public bool ActivateItem(string itemId,Vector2? aim=null,bool whole=false,bool toggleEquipped=false)
        {
            var context=new ItemActionContext(aim,whole,toggleEquipped);
            var availability=Resolve(itemId,context,out var item,out var handler);
            if(!availability.Enabled || availability.ActionId!=StandardItemActions.Return)pendingReturn=default;
            if(!availability.Enabled) {if(!session.GameplayFailurePending) session.ShowNotice(availability.Rejection);return false;}
            try
            {
                if(availability.ActionId!=StandardItemActions.Paint)SelectPaint?.Invoke(null);
                handler.Execute(item,context);return true;
            }
            catch(Exception error) {Failure(itemId,"исполнение action="+availability.ActionId,error);return false;}
        }
        private ItemActionAvailability Resolve(string itemId,ItemActionContext context,out ItemStack item,out Handler handler)
        {
            item=null;handler=null;
            if(session.GameplayFailurePending) return FailedAvailability(itemId);
            try {return ResolveAvailable(itemId,context,out item,out handler);}
            catch(Exception error)
            {item=null;handler=null;Failure(itemId,"проверка правила, подписи или доступности",error);return FailedAvailability(itemId);}
        }
        private static ItemActionAvailability FailedAvailability(string itemId)=>new(itemId,null,Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.2c3624a41884a7c0", "Использовать", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"),Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.6f0c69ed0a863d8d", "Ошибка действия предмета. Подробности — в журнале.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"));
        private void Failure(string itemId,string stage,Exception error)=>session.ReportGameplayPreparationFailure(
            new InvalidOperationException($"Ошибка действия предмета: actor={session.LocalActor?.id}, item={itemId}, этап={stage}. Действие не подменяется другим обработчиком.",error));
        private ItemActionAvailability ResolveAvailable(string itemId,ItemActionContext context,out ItemStack item,out Handler handler)
        {
            var actor=session.LocalActor;item=InventoryStacks.Find(actor,itemId);handler=null;
            string action=item==null?null:session.Rules.ItemActions.Action(item);
            string reason=actor==null || !actor.connected?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.56126a612eec5166", "Персонаж не подключён.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):
                actor.weaponInventoryVersion!=1?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.2d5bfbd8b3a5215f", "Инвентарь предметов ещё не подготовлен.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):
                session.Travel.Pending?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.b960e07aa32d1a13", "Переход в другую область ещё не завершён.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):
                action is not (StandardItemActions.ReadSkillBook or StandardItemActions.ReadNote or StandardItemActions.Unlock) && session.Pause.IsPaused(actor.level)?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.a553f23c59a68abb", "Область на паузе. Действия временно недоступны.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):
                actor.down?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.973bdc830ffd6cbf", "Без сознания нельзя использовать предметы.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):
                item==null?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.dcdb4764fc242b0e", "Предмет закончился или отсутствует.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):
                InventoryAvailability.Count(actor,item)<=0?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.aa5b6c28a5cfe979", "Предмет зарезервирован для передачи.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):null;
            if(item!=null && (action==null || !handlers.TryGetValue(action,out handler)))
            {
                string key=session.Rules.ItemActions.GetType().FullName+":"+action;
                if(missing.Add(key)) Debug.LogWarning($"Не найден обработчик действия предмета: actor={actor.id}, item={item.id}, definition={item.definition}, action={action}, rule={session.Rules.ItemActions.GetType().FullName}.");
                reason??=Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.f58da301eb9f950e", "Действие предмета не подключено. Подробности в журнале.", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs");
            }
            string label=handler?.Caption==null?Remains.Content.GameLocalization.UiText("source.ItemShortcutActions.2c3624a41884a7c0", "Использовать", "RemainsUnity/Assets/Remains/Gameplay/ItemShortcutActions.cs"):handler.Caption(item,context);
            if(string.IsNullOrWhiteSpace(label)) throw new InvalidOperationException($"Обработчик предмета {action} вернул пустую подпись: item={itemId}.");
            if(reason==null)
            {
                reason=handler?.Rejection?.Invoke(item,context);
                if(reason!=null && string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException($"Обработчик предмета {action} вернул пустую причину запрета: item={itemId}. Для разрешения верните null.");
            }
            return new ItemActionAvailability(item?.id,action,label,reason);
        }
    }
}
