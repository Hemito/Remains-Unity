using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class FactoryContainerLockChecks
    {
        public static void CheckSkillPointsAndMasterRank()
        {
            var progress=new CharacterProgression {skills={["lockpick"]=4,["science"]=4,["repair"]=4}};
            foreach(int kind in new[]{LockSkillRules.Mechanical,LockSkillRules.Electronic})
            {
                string skill=LockSkillRules.SkillId(kind);
                Require(LockSkillRules.SuccessChance(kind,4,1,progress)==.50,
                    "Четыре пункта должны давать 50% против замка сложности четыре.");
                Require(LockSkillRules.SuccessChance(kind,4,2,progress)==0,
                    "Пункты не должны обходить допуск по рангу.");
                progress.skills[skill]=5;
                Require(LockSkillRules.SuccessChance(kind,4,2,progress)==.75,
                    "Пятый пункт открывает второй ранг и повышает шанс до 75%.");
            }
            Require(LockSkillRules.FailedMechanicalWear(5,progress,true,1f,.5)==1f,
                "Износ должен учитывать пункты, а не ранг взлома.");
            Require(LockSkillRules.SuccessChance(LockSkillRules.Panel,4,0,progress)==.15,
                "Панель должна использовать ранг ремонта плюс один.");
            Debug.Log("Проверка прогрессии замков пройдена: шанс, допуск по рангу, износ и ремонтная панель.");
        }

        public static void CheckElectronicLockRecovery()
        {
            var hacker=new CharacterProgression {perks={["coolhacker"]=1}};
            Require(LockSkillRules.RemainingAfterHackFailure(null,null)==2,"Обычный лимит электронного замка — три попытки.");
            int remaining=LockSkillRules.RemainingAfterHackFailure(hacker,null);
            Require(remaining==4,"Перк даёт пять попыток, включая первую неудачу.");
            var door=new DoorState {skillLock=new DoorSkillLock
                {kind=LockSkillRules.Electronic,difficulty=1,hackAttemptsRemaining=remaining}};
            var box=new ContainerState {lockLevel=1,hackAttemptsRemaining=remaining,
                extensions=new Dictionary<string,JToken> {["sourceLockType"]=LockSkillRules.Electronic}};
            door=StateJson.Copy(door);box=StateJson.Copy(box);
            Require(door.skillLock.hackAttemptsRemaining==4 && box.hackAttemptsRemaining==4,
                "Сохранение потеряло остаток попыток.");
            for(int i=0;i<4;i++) remaining=LockSkillRules.RemainingAfterHackFailure(null,remaining);
            door.skillLock.hackAttemptsRemaining=box.hackAttemptsRemaining=remaining;
            Require(StateJson.Copy(door).LockJammed && ((InventorySource)StateJson.Copy(box)).LockJammed,
                "Загрузка разблокировала электронный замок или перезапустила счётчик.");
            Require(StateJson.Copy(new ContainerState()).hackAttemptsRemaining==null,
                "Старый контейнер должен начинать без счётчика.");
            Debug.Log("Сохранение электронных замков: PASS.");
        }

        public static void Run()
        {
            CheckElectronicLockRecovery();
            var world=new WorldState();
            var actor=new ActorState {id="lock-check-actor",connected=true,level="factory:0",x=0,y=0};
            var container=new ContainerState {id="lock-check-box",level=actor.level,x=.5f,y=0,lockLevel=25,
                mineLevel=0,lootGenerationVersion="factory-loot-v1",lootCategory="weapon"};
            container.items.Add(new ItemStack {id="loot",definition="heal",count=2});
            actor.inventory.Add(new ItemStack {id="deposit",definition="heal",count=1});
            world.containers.Add(container);
            // Only untyped legacy records retain the access rule from 2026-10-14.
            Require(!NearbyLootRule.SecurityEnforced && ContainerAccess.Rejection(actor,container)==null,"Старая запись без типа замка заблокировала доступ.");
            var copy=StateJson.FromJson<ContainerState>(StateJson.ToJson(container));
            Require(copy.lockLevel==25 && copy.mineLevel==0 && copy.lootGenerationVersion==container.lootGenerationVersion && copy.lootCategory=="weapon",
                "Сохранение потеряло состояние замка или происхождение лута.");
            var rules=GameplayRuleSet.CreateDefault();
            var source=(InventorySource)container;
            Require(InteractionSelection.Select(world,actor,rules,source.Bounds.center).id==container.id,"Запертый контейнер не доступен для подсказки.");
            actor.x=5;
            Require(InteractionSelection.Select(world,actor,rules,source.Bounds.center).kind==InteractionKind.None,"Подсказка замка обошла дальность.");
            actor.x=0;container.lockLevel=0;container.mineLevel=3;
            Require(ContainerAccess.Rejection(actor,container)==null,"Старая запись без типа сигнала заблокировала доступ.");
            copy=StateJson.FromJson<ContainerState>(StateJson.ToJson(container));
            Require(copy.mineLevel==3,"Сохранение потеряло мину.");
            container.mineLevel=0;
            Require(ContainerAccess.Rejection(actor,container)==null,"Обычный контейнер заблокирован.");
            Debug.Log("FactoryContainerLockChecks: PASS — сохранение и доступ для старых записей без типа защиты, дальность подсказки.");
        }
        private static void Require(bool condition,string message)
        {if(!condition) throw new InvalidOperationException(message);}
    }
}
