using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class ItemShortcutChecks
    {
        private static void CheckDropIndex()
        {
            var world=new WorldState();
            for(int i=0;i<4096;i++)
            {
                var drop=new ContainerState {id="drop:"+i,presentationItem="p10"};
                world.containers.Add(drop);
                if(i%4==0)world.pendingDeposits.Add(new PendingDeposit {containerId=drop.id});
                if(i%4==1)world.pendingGrants.Add(new PendingGrant {containerId=drop.id});
                if(i%4==2)drop.items.Add(SharedInventory.Create("p10",1));
            }
            var box=new ContainerState {id="box"};
            world.containers.Add(box);
            var sender=new ActorState {id="drop-owner",character="drop-owner",player=true,connected=true,loadoutVersion=1,weaponInventoryVersion=1};
            world.actors.Add(sender);
            var stack=InventoryStacks.Add(sender,SharedInventory.Create("p10",2));
            bool Toss()=>DroppedItemTransfer.Prepare(world,sender,"tail",stack.id,1,new Vector2(.3f,.7f),Vector2.zero,new NearbyDepositRule(),out _);
            Require(Toss() && ReferenceEquals(WorldProps.Find(world,"drop:tail"),world.containers[4097]) &&
                !Toss() && WorldProps.IndexBuilds(world)==1,"Повторный обход или дублирование при броске.");
            Require(new SharedDeposits(world).Cancel("tail") && sender.inventory.Count==1 && sender.inventory[0].count==2,
                "Отмена броска не вернула предмет.");
            long revision=world.revision;
            Require(DroppedItemTransfer.PruneEmpty(world) && world.revision==revision+1 &&
                !DroppedItemTransfer.PruneEmpty(world) && world.revision==revision+1 && world.containers.Count==3073,
                "Неверная очистка пустых стопок.");
            for(int i=0;i<3072;i++)
            {
                string expected="drop:"+(i/3*4+i%3);
                Require(world.containers[i].id==expected && ReferenceEquals(WorldProps.Find(world,expected),world.containers[i]),
                    "Потерян резерв или сдвинут индекс "+expected);
            }
            Require(WorldProps.IndexBuilds(world)==2 && ReferenceEquals(WorldProps.Find(world,"box"),box),
                "Повторная индексация после очистки.");
            world.pendingDeposits.Clear();world.pendingGrants.Clear();
            Require(DroppedItemTransfer.PruneEmpty(world) && world.containers.Count==1025 &&
                world.containers[1024]==box,"После завершения передач остались пустые стопки.");
            Debug.Log("Drop index PASS: 4096 стопок, 2048 резервов, одна сборка при добавлении и одна после удаления.");
        }

        public static void Run()
        {
            Remains.Content.WeaponCatalog.Load();
            CheckDropIndex();
            var world=new WorldState();var sender=new ActorState {id="sender",character="sender",player=true,connected=true,loadoutVersion=1,weaponInventoryVersion=1,x=0};
            var recipient=new ActorState {id="recipient",character="recipient",player=true,connected=true,loadoutVersion=1,weaponInventoryVersion=1,x=.5f};
            world.actors.Add(sender);world.actors.Add(recipient);
            var ammunition=InventoryStacks.Add(sender,SharedInventory.Create("p10",20));
            var controls=new HashSet<UnityEngine.InputSystem.Key>();
            foreach(var key in ItemShortcuts.Keys)
            {
                Require(controls.Add(ItemShortcutInput.KeyFor(key)),"Повтор физической клавиши: "+key);
                Require(ItemShortcuts.Assign(sender,key,ammunition.id,out _) && ItemShortcuts.Get(sender,key)==ammunition,"Нельзя назначить боеприпасы на ["+key+"]");
            }
            Require(ItemShortcuts.Keys.Count==12 && ItemShortcuts.Keys[9]=="0" && ItemShortcuts.Keys[11]=="=","Не соответствует ряд клавиш 1234567890-=");
            var saved=sender.Copy();Require(ItemShortcuts.Get(saved,"=")?.id==ammunition.id,"Сохранение потеряло назначение обычного предмета");
            var binding=sender.weaponShortcuts.Find(value=>value.slot=="=");
            binding.extensions=new Dictionary<string,JToken> {["mod:shortcut"]=new JObject {["mode"]="hold"}};
            Require(ItemShortcuts.Assign(sender,"=",ammunition.id,out _) && sender.weaponShortcuts.Find(value=>value.slot=="=")==binding &&
                (string)sender.Copy().weaponShortcuts.Find(value=>value.slot=="=").extensions["mod:shortcut"]["mode"]=="hold",
                "Переназначение стёрло дополнительные данные быстрой клавиши");
            Require(!ItemShortcuts.Assign(sender,"13",ammunition.id,out _) && !ItemShortcuts.Assign(sender,"5","absent",out _),"Принято неизвестное назначение");
            Require(!WeaponInventory.Select(sender,ammunition.id,out _),"Патроны превратились в стреляющее оружие");
            var actions=new StandardItemActions();Require(actions.Action(ammunition)==StandardItemActions.Hold &&
                actions.Action(SharedInventory.Create("heal",1))==StandardItemActions.Heal &&
                actions.Action(SharedInventory.Create("grenade",1))==StandardItemActions.Equip,"Не различаются действия предметов");
            var origin=new Vector2(.3f,.7f);var velocity=new Vector2(4,5);
            Require(DroppedItemTransfer.Prepare(world,sender,"toss",ammunition.id,5,origin,velocity,new NearbyDepositRule(),out _),"Бросок не подготовлен");
            var drop=world.containers.Find(value=>value.id=="drop:toss");
            Require(ammunition.count==15 && drop.items.Count==0 && world.pendingDeposits[0].item.count==5 &&
                drop.presentationItem=="p10" && drop.vx==4 && drop.vy==5 && ItemShortcuts.Get(sender,"0")==ammunition,
                "Бросок потерял количество, запуск, настоящее изображение или ссылку оставшейся стопки");
            string pending=StateJson.ToJson(world);
            Require(!DroppedItemTransfer.PruneEmpty(world) && !DroppedItemTransfer.Prepare(world,sender,"toss",ammunition.id,5,origin,velocity,new NearbyDepositRule(),out _) &&
                StateJson.ToJson(world)==pending,"Резерв удалён или повтор броска изменил состояние");
            string savePath=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests/item-shortcuts-persistence-"+Guid.NewGuid().ToString("N")));
            Require(HeldItemSelection.Select(sender,ammunition.id,out _),"Не выбран остаток для сохранения удержания");
            var store=new SaveStore(savePath);store.SaveWorld(world);store.SaveCharacter(sender);
            var recovered=store.LoadWorld();var loadedCharacter=store.LoadCharacter();
            Require(loadedCharacter.inventory[0].count==15 && HeldItemSelection.Selected(loadedCharacter)?.id==ammunition.id && ItemShortcuts.Get(loadedCharacter,"=")?.id==ammunition.id &&
                recovered.pendingDeposits.Count==1 && recovered.containers.Find(value=>value.id==drop.id).presentationItem=="p10",
                "Запись и загрузка потеряли резерв броска, его изображение, количество или назначение");
            Require(new SharedDeposits(recovered).Commit("toss") && !new SharedDeposits(recovered).Commit("toss"),"Восстановленный бросок потерян/применён дважды");
            var stored=recovered.containers.Find(value=>value.id==drop.id);
            var target=recovered.Find(recipient.id);InventoryStacks.Add(target,SharedInventory.Create("p10",3));
            var claims=new SharedInventory(recovered);
            Require(claims.PrepareClaim("take",stored.id,stored.items[0].id,target) && !DroppedItemTransfer.PruneEmpty(recovered),"Бросок нельзя подобрать или источник удалён до подтверждения");
            claims.CommitGrant(recovered.pendingGrants[0]);
            Require(DroppedItemTransfer.PruneEmpty(recovered) && recovered.containers.Count==0 && target.inventory.Count==1 && target.inventory[0].count==8 &&
                InventoryJournal.Count(recovered.Find(sender.id),"p10")==15,"Подбор не сохранил сумму/стопку или оставил пустой предмет");
            string before=StateJson.ToJson(recovered);var actor=recovered.Find(sender.id);
            Require(!DroppedItemTransfer.Prepare(recovered,actor,"paused",actor.inventory[0].id,1,origin,velocity,new NearbyDepositRule(),out _,true) &&
                !DroppedItemTransfer.Prepare(recovered,actor,"far",actor.inventory[0].id,1,Vector2.one*100,velocity,new NearbyDepositRule(),out _) &&
                StateJson.ToJson(recovered)==before,"Отказ броска потратил вещь или создал пустой объект");
            Debug.Log("Клавиши предметов: PASS — 12 назначений, сохранение, действия, единый резерв броска/подбора, восстановление и отсутствие повторов.");
        }
        private static void Require(bool condition,string reason) {if(!condition) throw new InvalidOperationException(reason);}
    }
}
