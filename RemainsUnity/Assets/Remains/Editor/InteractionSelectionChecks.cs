using System;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    public static class InteractionSelectionChecks
    {
        private sealed class ExtendedCursorAccess : ILootRule
        {
            public string AccessRejection(LootAccessContext context)=>!context.body && context.connected && !context.down &&
                context.actorLevel==context.containerLevel && context.distance<=8?null:"Тест: доступ отклонён.";
            public string ClaimRejection(LootClaimContext context)=>null;
        }
        public static void Run()
        {
            Anatomy.Load();Remains.Content.ActorTypes.Load();
            var world=new WorldState();var rules=GameplayRuleSet.CreateDefault();var room=new RoomLayout {platforms=Array.Empty<RoomSurface>()};
            var actor=new ActorState {id="player",player=true,connected=true,x=0,y=0};world.actors.Add(actor);
            var container=new ContainerState {id="box",level=actor.level,x=1.5f,y=0};world.containers.Add(container);
            var door=new DoorState {id="door",definition="test",level=actor.level,x=1,y=0,width=.2f,height=2,surfaceTexture="floor"};
            world.doors.Add(door);
            Require(InteractionSelection.Select(world,actor,rules).id==door.id,"Ближайшая дверь не выбрана.");
            container.x=.5f;Require(InteractionSelection.Select(world,actor,rules).id==container.id,"Ближайший контейнер не выбран.");
            container.x=1;Require(InteractionSelection.Select(world,actor,rules).kind==InteractionKind.Container,"Равная дистанция не сохраняет выбор контейнера.");
            actor.inventory.Add(new ItemStack {id="heal",definition="heal",count=1});
            var ally=new ActorState {id="ally",player=true,connected=true,down=true,x=-1.8f,y=0};world.actors.Add(ally);
            Require(InteractionSelection.Select(world,actor,rules,room:room).kind==InteractionKind.Revival,"Окно или дверь перехватывает поднятие союзника.");
            var revival=InteractionSelection.Select(world,actor,rules,InventorySource.BodyBounds(ally).center,room:room);
            Require(revival.kind==InteractionKind.Revival && revival.id==ally.id && revival.bounds==InventorySource.BodyBounds(ally),
                "Наведение на союзника не выбирает его поднятие или теряет габариты.");
            Require(InteractionSelection.Select(world,actor,rules,((InventorySource)container).Bounds.center).id==container.id,
                "Союзник вне курсора перехватывает взаимодействие с контейнером.");
            Require(InteractionSelection.Select(world,actor,rules,new Vector2(0,4)).kind==InteractionKind.None,
                "Доступный союзник или контейнер выбирается без наведения.");
            actor.inventory.Clear();Require(InteractionSelection.Select(world,actor,rules).kind!=InteractionKind.Revival,"Недоступное лечение блокирует E.");
            world.actors.Remove(ally);container.level="hub";door.level="hub";
            Require(InteractionSelection.Select(world,actor,rules).kind==InteractionKind.None,"Выбрана цель из другой локации.");
            door.level=actor.level;actor.down=true;
            Require(InteractionSelection.Select(world,actor,rules).kind==InteractionKind.None,"Тело может взаимодействовать.");
            CheckIndexedPointer();
            CursorSelection();PointerRequired();LooseReservation();PendingClaims();
            Debug.Log("Выбор E: PASS — совместимость инструментов, только наведение в игре, союзник, габариты, движущиеся источники, тело, дальность, блокировка и целый подтверждаемый подбор.");
        }
        private static void CheckIndexedPointer()
        {
            var world=new WorldState();var rules=GameplayRuleSet.CreateDefault();
            var room=new RoomLayout {platforms=Array.Empty<RoomSurface>()};
            var actor=new ActorState {id="me",player=true,connected=true,x=23,y=23};
            actor.inventory.Add(new ItemStack {id="heal",definition="heal",count=1});
            world.actors.Add(actor);
            var ally=new ActorState {id="first",player=true,connected=true,down=true,x=23.99f,y=23.99f};
            world.actors.Add(ally);
            world.actors.Add(new ActorState {id="second",player=true,connected=true,down=true,x=24,y=23.99f});
            world.containers.Add(new ContainerState {id="under",level=actor.level,x=24,y=24,width=1,height=1});
            for(int i=0;i<2048;i++)world.actors.Add(new ActorState {id="far"+i,x=i%2==0?24:500+i,y=24,level=i%2==0?"other":actor.level});
            var index=new ActorFrameIndex();index.Reconcile(world);
            var cursor=new Vector2(24.01f,24.01f);
            void Compare(Vector2 point)
            {
                var before=InteractionSelection.Select(world,actor,rules,point,room:room);
                var after=InteractionSelection.Select(world,actor,rules,point,room:room,actors:index);
                Require(before.kind==after.kind && before.id==after.id && before.bounds==after.bounds,"Индекс изменил цель у "+point);
            }
            Require(InteractionSelection.Select(world,actor,rules,cursor,room:room,actors:index).id==ally.id,"Потерян приоритет первого союзника на границе ячеек");
            for(int i=-6;i<=6;i++)for(int j=-6;j<=6;j++)Compare(cursor+new Vector2(i*.25f,j*.25f));
            ally.x=-.01f;index.Observe(ally);Compare(cursor);Compare(new Vector2(.01f,24.01f));
            Require(index.AtPointer(actor.level,new Vector2(.01f,24.01f)).Count==1,"Переход через нулевую координату");
            var branch=new WorldState {worldId=world.worldId,branchId="other-branch"};
            index.Reconcile(branch,Array.Empty<string>());
            Require(index.AtPointer(actor.level,cursor).Count==0 && index.Find(actor.id)==null,"Остались тела другой ветки");
            Debug.Log("Indexed pointer PASS");
        }
        private static void CursorSelection()
        {
            var world=new WorldState();var rules=GameplayRuleSet.CreateDefault();var room=new RoomLayout {platforms=Array.Empty<RoomSurface>()};
            var actor=new ActorState {id="cursor-player",player=true,connected=true,x=0,y=0};world.actors.Add(actor);
            var near=new ContainerState {id="near",level=actor.level,x=.2f,y=0,width=.3f,height=.3f};
            var chosen=new ContainerState {id="chosen",level=actor.level,x=1.6f,y=0,width=.3f,height=.3f};
            var far=new ContainerState {id="far",level=actor.level,x=5,y=0,width=.3f,height=.3f};
            world.containers.Add(near);world.containers.Add(chosen);world.containers.Add(far);
            var cursor=((InventorySource)chosen).Bounds.center;
            Require(InteractionSelection.Select(world,actor,rules,cursor).id==chosen.id,"Курсор проигрывает близости контейнера к персонажу.");
            actor.x=.3f;
            Require(InteractionSelection.Select(world,actor,rules,cursor).id==chosen.id,"Перемещение игрока меняет выбранный курсором доступный объект.");
            Require(InteractionSelection.Select(world,actor,rules,((InventorySource)far).Bounds.center).id!=far.id,"Курсор обходит дальность доступа.");
            var extended=new GameplayRuleSet(rules.Damage,rules.Knockdown,rules.PartyDefeat,new ExtendedCursorAccess());
            Require(InteractionSelection.Select(world,actor,extended,((InventorySource)far).Bounds.center).id==far.id,"Курсор игнорирует заменённое модом правило доступа.");
            chosen.x=5;
            Require(InteractionSelection.Select(world,actor,rules,cursor).kind==InteractionKind.None,"Ушедшую из-под курсора цель заменил соседний ящик.");
            chosen.x=1.6f;chosen.presentationItem="p10";chosen.items.Add(SharedInventory.Create("p10",7));
            Require(InteractionSelection.Select(world,actor,rules,cursor).kind==InteractionKind.Pickup &&
                InteractionSelection.Select(world,actor,rules,((InventorySource)near).Bounds.center).kind==InteractionKind.Container,
                "Свободная вещь не отделена от обычного ящика.");
            var focus=new InteractionFocus();focus.Step(world,actor,rules,cursor,false,null);
            Require(focus.Target.id==chosen.id && focus.Target.bounds==((InventorySource)chosen).Bounds,"Источник живой цели потерял ID или габариты.");
            focus.Step(world,actor,rules,cursor,true,null);Require(focus.Target.kind==InteractionKind.None,"UI не блокирует живую цель.");
            focus.Step(world,actor,rules,null,false,null);Require(focus.Target.kind==InteractionKind.None,"Отсутствующий указатель включает ближайшую цель.");
            focus.Step(world,actor,rules,new Vector2(-.4f,.15f),false,null);
            Require(focus.Target.kind==InteractionKind.None,"Увод указателя оставил прежнюю или ближайшую цель.");
            var body=new ActorState {id="cursor-body",player=true,connected=false,down=true,x=-.8f,y=0,level=actor.level};world.actors.Add(body);
            var source=InventorySource.Resolve(world,InventorySource.BodyId(body.id));
            Require(InteractionSelection.Select(world,actor,rules,source.Bounds.center).kind==InteractionKind.Container &&
                InteractionSelection.Select(world,actor,rules,source.Bounds.center).id==source.id,"Тело потеряло контейнерное взаимодействие.");
            body.down=false;body.connected=true;
            Require(InteractionSelection.Select(world,actor,rules,source.Bounds.center).id!=source.id,"Активный персонаж доступен как тело.");
            chosen.level="hub";near.level="hub";
            Require(InteractionSelection.Select(world,actor,rules,cursor).kind==InteractionKind.None,"Курсор выбирает источник из другой локации.");
        }
        private static void PointerRequired()
        {
            var world=new WorldState();var rules=GameplayRuleSet.CreateDefault();var room=new RoomLayout {platforms=Array.Empty<RoomSurface>()};
            var actor=new ActorState {id="pointer-player",player=true,connected=true};world.actors.Add(actor);
            var door=new DoorState {id="pointer-door",definition="check",level=actor.level,x=.5f,width=.2f,height=2,surfaceTexture="floor"};
            world.doors.Add(door);
            var map=new TravelPoint {id="pointer-map",level=actor.level,x=-1.5f,y=.5f,width=.4f,height=.5f,range=3,kind=TravelPointKind.Map};
            var exit=new TravelPoint {id="pointer-exit",level=actor.level,x=1.5f,y=.5f,width=.4f,height=.5f,range=3,kind=TravelPointKind.Exit};
            var points=new[]{map,exit};
            var button=new MechanismButtonState {id="pointer-button",level=actor.level,x=0,y=1.5f,repairState=MechanismRepairStates.Ready};
            var mechanisms=new[]{new MechanismInteractionPoint(button,new Rect(-.2f,1.3f,.4f,.4f),3)};
            Require(InteractionSelection.Select(world,actor,rules,new Vector2(0,3),points,mechanisms).kind==InteractionKind.None,
                "Карта, выход, дверь или кнопка выбраны при пустом месте под курсором.");
            Require(InteractionSelection.Select(world,actor,rules,door.InteractionBounds.center,points,mechanisms).id==door.id,"Наведение не выбирает дверь.");
            Require(InteractionSelection.Select(world,actor,rules,map.Bounds.center,points,mechanisms).kind==InteractionKind.Map,"Наведение не выбирает карту.");
            Require(InteractionSelection.Select(world,actor,rules,exit.Bounds.center,points,mechanisms).kind==InteractionKind.Exit,"Наведение не выбирает выход.");
            Require(InteractionSelection.Select(world,actor,rules,mechanisms[0].Bounds.center,points,mechanisms).id==button.id,"Наведение не выбирает кнопку.");
            actor.x=10;
            Require(InteractionSelection.Select(world,actor,rules,map.Bounds.center,points,mechanisms).kind==InteractionKind.None &&
                InteractionSelection.Select(world,actor,rules,door.InteractionBounds.center,points,mechanisms).kind==InteractionKind.None &&
                InteractionSelection.Select(world,actor,rules,mechanisms[0].Bounds.center,points,mechanisms).kind==InteractionKind.None,
                "Наведение отменило дальность взаимодействия.");
        }
        private static void LooseReservation()
        {
            var world=new WorldState();var actor=new ActorState {id="pickup-one",player=true,connected=true,x=0};
            var other=new ActorState {id="pickup-two",player=true,connected=true,x=0};world.actors.Add(actor);world.actors.Add(other);
            var item=SharedInventory.Create("p10",9);
            var loose=new ContainerState {id="drop:cursor-test",level=actor.level,x=.5f,presentationItem="p10"};loose.items.Add(item);world.containers.Add(loose);
            var claims=new SharedInventory(world);var rules=GameplayRuleSet.CreateDefault();
            Require(claims.PrepareClaim("pickup-whole",loose.id,item.id,actor,out _,0) && world.pendingGrants[0].item.count==9 &&
                actor.inventory.Count==0 && loose.items.Count==0 && !DroppedItemTransfer.PruneEmpty(world),"Резерв не сохраняет всю стопку и источник до выдачи.");
            Require(!claims.PrepareClaim("pickup-rival",loose.id,item.id,other) && !claims.PrepareClaim("pickup-whole",loose.id,item.id,actor),
                "Одновременный или повторный запрос выдаёт тот же предмет.");
            loose.x=.7f;
            Require(InteractionSelection.Select(world,actor,rules,((InventorySource)loose).Bounds.center).id==loose.id,
                "Движущийся источник исчез из цели во время подтверждения.");
            var restored=world.Copy();var pending=restored.pendingGrants[0];var restoredClaims=new SharedInventory(restored);
            restoredClaims.CommitGrant(pending);restoredClaims.CommitGrant(pending);
            Require(restored.Find(actor.id).inventory.Count==1 && restored.Find(actor.id).inventory[0].id==item.id &&
                restored.Find(actor.id).inventory[0].count==9 && restored.Find(other.id).inventory.Count==0 && DroppedItemTransfer.PruneEmpty(restored),
                "Восстановление/повтор выдачи потерял стабильный ID, количество или единственного получателя.");
            var paused=new ContainerState {id="drop:paused",level=actor.level,x=0,presentationItem="p10"};paused.items.Add(SharedInventory.Create("p10",3));world.containers.Add(paused);
            Require(!claims.PrepareClaim("paused-pickup",paused.id,paused.items[0].id,actor,out _,0,true) && paused.items[0].count==3,
                "Пауза позволила подобрать свободную вещь.");
        }
        private static void PendingClaims()
        {
            var actor=new ActorState {id="intent-player",generation=2,lifecycleSequence=3};var world=new WorldState();
            var pending=new PendingItemClaim();
            Require(pending.Capture("intent-one",actor,"drop:one","item-one",world) && !pending.Capture("intent-two",actor,"drop:two","item-two",world),
                "Повтор E заменил уже отправленную цель.");
            pending.Prepared("unrelated",false);pending.Step(world,actor,true);
            Require(pending.Pending && pending.SourceId=="drop:one" && pending.ItemId=="item-one","Чужой ответ или отсутствие визуального источника сбросили запрос.");
            actor.x=100;pending.Prepared("intent-one",true);pending.Prepared("intent-one",true);pending.Prepared("intent-one",false);
            Require(pending.Pending && pending.ReservationAccepted && actor.inventory.Count==0,"Принятый резерв выдан заранее или повторный ответ сбросил его.");
            world.completedTransactions.Add("intent-one");pending.Step(world,actor,true);Require(!pending.Pending,"Подтверждённый commit не завершил локальное ожидание.");
            pending.Capture("intent-two",actor,"drop:two","item-two",world);pending.Prepared("intent-one",false);
            Require(pending.Transaction=="intent-two","Поздний ответ прежней цели сбросил новый запрос.");
            pending.Prepared("intent-two",false);Require(!pending.Pending,"Явный отказ не завершил ожидание.");
            pending.Capture("intent-three",actor,"drop:three","item-three",world);actor.lifecycleSequence++;pending.Step(world,actor,true);
            Require(!pending.Pending,"Смена жизненного цикла оставила старый запрос в интерфейсе.");
            pending.Capture("intent-four",actor,"drop:four","item-four",world);pending.Step(world,actor,false);
            Require(!pending.Pending,"Отключение не очистило локальный запрос.");
        }
        private static void Require(bool condition,string reason) {if(!condition) throw new InvalidOperationException(reason);}
    }
}
