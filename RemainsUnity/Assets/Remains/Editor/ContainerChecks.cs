using System;
using JsonUtility=Remains.Serialization.StateJson;
using System.IO;
using Remains.Domain;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Editor
{
    public static class ContainerChecks
    {
        private sealed class TestLootRule : ILootRule
        {
            public string AccessRejection(LootAccessContext context)=>context.body?"Тест: только контейнеры":context.distance<=8?null:"Тест: далеко";
            public string ClaimRejection(LootClaimContext context)=>context.definition=="heal"?"Тест: хилки запрещены":null;
        }
        public static void CheckPerkLoot()
        {
            var catalog=Remains.Content.ProgressionCatalog.Original;
            Require(catalog.FortuneCurrencyBonus("item:bit",3,1)==1 &&
                catalog.FortuneCurrencyBonus("item:bit",3,2)==2 &&
                catalog.FortuneCurrencyBonus("item:money",3,1)==3 &&
                catalog.FortuneCurrencyBonus("item:money",3,2)==3,
                "Бонусные стопки должны сохранять исходные множители и округление для обеих валют.");
            var world=new WorldState();
            var container=new ContainerState {x=0};
            world.containers.Add(container);
            var first=new ActorState {id="first",player=true,connected=true};
            var second=new ActorState {id="second",player=true,connected=true};
            world.actors.Add(first);world.actors.Add(second);
            var bonus=SharedInventory.Create("caps",1);
            bonus.requiredLootPerk="sparepart";
            container.items.Add(bonus);
            var inventory=new SharedInventory(world);
            first.progression=new CharacterProgression {perks={["sparepart"]=1}};
            Require(ContainerAccess.VisibleTo(first,bonus) && !ContainerAccess.VisibleTo(second,bonus),
                "Бонус должен быть виден только владельцу перка.");
            Require(!inventory.PrepareClaim("hidden",container.id,bonus.id,second),"Хост принял подбор без перка.");
            second.progression=new CharacterProgression {perks={["sparepart"]=1}};
            Require(ContainerAccess.VisibleTo(second,bonus) && inventory.PrepareClaim("first",container.id,bonus.id,first),
                "Общий бонус не доступен владельцам перка.");
            Require(!inventory.PrepareClaim("second",container.id,bonus.id,second),"Один бонус зарезервирован дважды.");
            var grant=world.pendingGrants[0];
            container.lootCategory="trash";
            container.lootGenerationVersion=Remains.Content.FactoryContainerLoot.Version;
            Require(Remains.Content.FactoryContainerLoot.InstallMissingBonus(world,container) &&
                container.perkLootVersion!=null && container.items.Count==0 &&
                !Remains.Content.FactoryContainerLoot.InstallMissingBonus(world,container),
                "Ранее созданный бонус в резерве должен получить маркер без повторной генерации.");
            inventory.CommitGrant(grant);inventory.CommitGrant(grant);
            Require(first.inventory.Count==1 && first.inventory[0].requiredLootPerk==null && second.inventory.Count==0,
                "Бонус должен выдаваться однократно и терять ограничение после выдачи.");

            var rankOne=SharedInventory.Create("caps",4);
            rankOne.requiredLootPerk="fortune";rankOne.requiredLootPerkRank=1;
            var rankTwo=SharedInventory.Create("caps",4);
            rankTwo.requiredLootPerk="fortune";rankTwo.requiredLootPerkRank=2;
            Require(!InventoryStacks.Compatible(rankOne,rankTwo),"Стопки разных рангов не должны объединяться.");
            container.items.Add(rankOne);container.items.Add(rankTwo);
            first.progression.perks["fortune"]=1;second.progression.perks["fortune"]=2;
            var saved=JsonUtility.Copy(world);
            var savedContainer=saved.containers[0];
            var low=saved.Find(first.id);var high=saved.Find(second.id);
            var restoredInventory=new SharedInventory(saved);
            Require(ContainerAccess.VisibleTo(low,savedContainer.items[0]) &&
                !ContainerAccess.VisibleTo(low,savedContainer.items[1]) &&
                ContainerAccess.VisibleTo(high,savedContainer.items[1]),"Ранг бонусных крышек должен сохраняться и ограничивать видимость.");
            Require(!restoredInventory.PrepareClaim("fortune-hidden",savedContainer.id,rankTwo.id,low) &&
                restoredInventory.PrepareClaim("fortune-rank-two",savedContainer.id,rankTwo.id,high),
                "Хост должен проверять требуемый ранг до резервирования крышек.");
            var fortuneGrant=saved.pendingGrants.Find(item=>item.transaction=="fortune-rank-two");
            restoredInventory.CommitGrant(fortuneGrant);restoredInventory.CommitGrant(fortuneGrant);
            Require(high.inventory.Count==1 && high.inventory[0].count==4 && high.inventory[0].requiredLootPerk==null &&
                high.inventory[0].requiredLootPerkRank==0 && savedContainer.items.Count==1,
                "Выдача крышек должна убрать ограничение один раз и сохранить оставшуюся стопку.");
            Debug.Log("Проверка бонусной добычи пройдена: видимость, ранги, резерв и однократная выдача.");
        }

        public static void Run()
        {
            CheckPerkLoot();
            var world=new WorldState();var container=new ContainerState {x=0};world.containers.Add(container);
            var actor=new ActorState {id="player",player=true,connected=true,level="hub"};world.actors.Add(actor);
            var item=SharedInventory.Create("caps",20);container.items.Add(item);var inventory=new SharedInventory(world);
            Require(!inventory.PrepareClaim("cross",container.id,item.id,actor),"Нет подбора из другой локации");
            actor.level=container.level;actor.x=3;
            Require(!inventory.PrepareClaim("far",container.id,item.id,actor),"Нет подбора издалека");
            actor.x=0;actor.down=true;
            Require(!inventory.PrepareClaim("down",container.id,item.id,actor),"Нет подбора без сознания");
            actor.down=false;
            var custom=new SharedInventory(world,new TestLootRule());
            actor.x=5;
            var denied=SharedInventory.Create("heal",3);container.items.Add(denied);
            long beforeRevision=world.revision;
            Require(!custom.PrepareClaim("rule-denied",container.id,denied.id,actor,out var reason) && reason=="Тест: хилки запрещены" &&
                world.revision==beforeRevision && world.pendingGrants.Count==0 && container.items.Contains(denied),"Отказ правила не меняет транзакцию или предмет");
            Require(ContainerAccess.Nearest(world,actor,new TestLootRule())?.id==container.id && ContainerAccess.Nearest(world,actor)==null,"Представление использует ту же заменяемую дальность");
            Require(custom.PrepareClaim("rule-allowed",container.id,item.id,actor),"Правило разрешает резерв за пределами базовой дальности");
            Require(!custom.PrepareClaim("rule-allowed",container.id,item.id,actor),"Мод не обходит дедупликацию");
            custom.CommitGrant(world.pendingGrants[0]);
            Require(actor.inventory.Count==1 && actor.inventory[0].id==item.id,"Выдача проходит обычный commit");
            actor.inventory.Clear();container.items.Clear();container.items.Add(item);actor.x=0;
            Require(inventory.PrepareClaim("one",container.id,item.id,actor) && actor.inventory.Count==0,"Резерв не выдаёт предмет до подтверждения");
            var other=new ActorState {id="other",connected=true,player=true};world.actors.Add(other);
            Require(!inventory.PrepareClaim("two",container.id,item.id,other),"Второй клиент не получает тот же резерв");
            var pending=world.pendingGrants[0];world.actors.Remove(actor);inventory.CommitGrant(pending);inventory.CommitGrant(pending);
            Require(container.items.Count==1 && container.items[0].id==item.id && other.inventory.Count==0,"Исчезнувший получатель возвращает один предмет в источник");
            Require(inventory.PrepareClaim("three",container.id,item.id,other),"Возвращённый предмет доступен другому игроку");
            inventory.CommitGrant(world.pendingGrants[0]);Require(other.inventory.Count==1 && container.items.Count==0,"Выдача после возврата не дублирует предмет");
            var hub=new ActorState {id="hub-player",player=true,connected=true,owner="gone",level="hub"};world.actors.Add(hub);
            var hubContainer=new ContainerState {id="hub-container",level="hub",x=0};world.containers.Add(hubContainer);
            var reserved=SharedInventory.Create("heal",3);hubContainer.items.Add(reserved);
            Require(inventory.PrepareClaim("hub-grant",hubContainer.id,reserved.id,hub),"Резерв персонажа хаба");
            ActorSessionRules.Disconnect(hub);new OwnershipService().Reassign(world,Array.Empty<string>());
            Require(!ActorPresence.IsPresent(hub) && !hub.down && hub.owner==null,"Отключённый хаб сохраняет запись без тела и чужого владельца");
            inventory.CommitGrant(world.pendingGrants[0]);
            var recovered=hub.Copy();recovered.connected=true;
            Require(ActorPresence.IsPresent(recovered) && recovered.inventory.Count==1 && recovered.inventory[0].id==reserved.id,"Завершённая выдача сохраняется в отсутствующей записи и возвращается с персонажем");
            ActorSessionRules.Disconnect(other);Require(!other.down && ActorSessionRules.IsPassive(other) && ActorPresence.IsPresent(other),"Отключение вне хаба сохраняет тело без сознания");
            var partialWorld=new WorldState();
            var partialContainer=new ContainerState {x=0};partialWorld.containers.Add(partialContainer);
            var left=new ActorState {id="left",connected=true,player=true};
            var right=new ActorState {id="right",connected=true,player=true};
            partialWorld.actors.Add(left);partialWorld.actors.Add(right);
            var stack=SharedInventory.Create("caps",5);
            stack.extensions=new System.Collections.Generic.Dictionary<string,Newtonsoft.Json.Linq.JToken> {{"mod-data",Newtonsoft.Json.Linq.JToken.Parse("{\"quality\":3}")}};
            partialContainer.items.Add(stack);var partialInventory=new SharedInventory(partialWorld);
            Require(!partialInventory.PrepareClaim("negative",partialContainer.id,stack.id,left,out _, -1) &&
                !partialInventory.PrepareClaim("oversized",partialContainer.id,stack.id,left,out _,6) && stack.count==5,"Неверное количество не меняет источник");
            Require(partialInventory.PrepareClaim("split-left",partialContainer.id,stack.id,left,out _,2) &&
                partialInventory.PrepareClaim("split-right",partialContainer.id,stack.id,right,out _,1),"Два резерва разных количеств одной стопки");
            Require(stack.count==2 && left.inventory.Count==0 && right.inventory.Count==0 &&
                !partialInventory.PrepareClaim("split-left",partialContainer.id,stack.id,left,out _,2),"Резервы не выданы заранее, повтор не списывает остаток");
            var copy=Remains.Serialization.StateJson.Copy(partialWorld);var restoredInventory=new SharedInventory(copy);
            foreach(var grant in copy.pendingGrants.ToArray()) {restoredInventory.CommitGrant(grant);restoredInventory.CommitGrant(grant);}
            var received=copy.Find("left").inventory[0];
            Require(received.count==2 && copy.Find("right").inventory[0].count==1 && copy.containers[0].items[0].count==2 &&
                received.id!=stack.id && received.id!=copy.Find("right").inventory[0].id &&
                (int)received.extensions["mod-data"]["quality"]==3,"Перезапуск резерва сохраняет сумму, новые ID и данные мода");
            string path=Path.Combine(Path.GetTempPath(),"Remains-containers-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(path);
            try
            {
                var legacy=new WorldState {container=new(){SharedInventory.Create("heal",3)}};
                File.WriteAllText(Path.Combine(path,"world.json"),JsonUtility.ToJson(legacy));
                var saves=new SaveStore(path);var migrated=saves.LoadWorld();
                Require(migrated.containers.Count==1 && migrated.containers[0].items.Count==1,"Старый глобальный список перенесён без потери");
                saves.SaveWorld(migrated);var again=saves.LoadWorld();
                Require(again.containers.Count==1 && again.containers[0].items.Count==1,"Повторная загрузка не повторяет миграцию");
            }
            finally {Directory.Delete(path,true);}
            Debug.Log("ContainerChecks PASS: доступ, резерв, конкуренция, исчезновение получателя и миграция.");
        }
        private static void Require(bool valid,string reason) {if(!valid) throw new InvalidOperationException("ContainerChecks: "+reason);}
    }
}
