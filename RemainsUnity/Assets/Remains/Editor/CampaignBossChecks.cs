using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignBossChecks
    {
        public static void Defeat(WorldState world,ActorState player,ActorState boss,SharedInventory inventory,
            string key,string artifact,string safeId,string caseId)
        {
            void Check(bool success,string detail)
            {
                if(!success)throw new InvalidOperationException(boss.id+" "+detail);
            }
            var safe=world.containers.SingleOrDefault(x=>x.id==safeId);
            var box=world.containers.SingleOrDefault(x=>x.id==caseId);
            Check(safe!=null && box!=null,$"Тайники {safeId} ({safe!=null}) и {caseId} ({box!=null})");
            CreatureDeathLootIds.PrepareWorld(world);
            var damage=new DamageReceiver(new PrototypeDamageRule());
            // rooms_minst.xml, room_3_0, t7WiuIgHUiAsFOOE. Боковой проход к складу.
            var gate=boss.id==CampaignProgress.Mchavi?world.doors.Single(d=>d.level=="minst" && d.campaignKey==key):null;
            if(gate!=null)Check(gate.id=="minst:3,1:4hjT4ogGB8PiDwFz" && gate.Blocks && gate.switchLocked &&
                !gate.CanInteract && gate.integrity==null,"Замок склада до боя");
            var receipts=new Remains.Presentation.ActorDeathReceipts();
            receipts.Bind(world);
            var outcome=default(DamageResult);
            damage.Applied+=result=>{result.world=world.worldId;outcome=result;};
            boss.owner="host";
            var initial=boss.health;
            bool hit=damage.SelfDestruct(boss,"first:"+boss.id);
            Check(hit && !boss.down &&
                Mathf.Abs((boss.factoryEnemy.maxHealth-boss.health)-.1f)<.002f && StateJson.Copy(boss).creature.secondPhase,
                $"Переход во вторую фазу {initial} -> {boss.health}/{boss.factoryEnemy.maxHealth}, попадание {hit}, лежит {boss.down}, фаза {boss.creature?.secondPhase}");
            Check(!receipts.TryObserve(world,outcome),"Эффект смерти после первой фазы");
            Check(CreatureDeathLoot.PrepareSharedHost(world,boss,true)==null,"Добыча после первой фазы");
            Check(!damage.SelfDestruct(boss,"first:"+boss.id),"Повторное попадание");
            if(boss.actorType=="bossnecr")
            {
                Check(!damage.SelfDestruct(boss,"early:"+boss.id),"Досрочное завершение боя Мчави");
                Check(boss.creature.necromancer.AdvanceRevival(3),"Подъём Мчави");
                var remote=new WorldState {worldId=world.worldId};
                var living=StateJson.Copy(boss);
                remote.actors.Add(living);
                CreatureDeathLootIds.PrepareWorld(remote);
                var fatal=StateJson.Copy(living);
                Check(new DamageReceiver(new PrototypeDamageRule()).SelfDestruct(fatal,"reflected"),"Последнее попадание");
                fatal.curseHit=new CurseEffects.Hit {id="reflected",amount=living.health};
                CurseEffects.Acknowledge(living,fatal);
                var reflected=CurseEffects.TakeHit(fatal);
                var loot=CreatureDeathLoot.Prepare(remote,living,fatal);
                Check(loot!=null && loot.ApplyAccepted(remote) && !loot.ApplyAccepted(remote) &&
                    remote.Find(boss.id).curseHit==null && reflected?.id=="reflected" &&
                    remote.containers.Count(c=>c.id==CampaignKeys.Drop(boss.id,key))==1 &&
                    remote.containers.Count(c=>c.id==CampaignKeys.Drop(boss.id,artifact))==1,
                    "Отражение последнего удара и однократная выдача добычи");
            }
            Check(damage.SelfDestruct(boss,"last:"+boss.id) && boss.down && boss.health==0,"Вторая фаза");
            Check(receipts.TryObserve(world,outcome) && !receipts.TryObserve(world,outcome),"Повтор эффекта смерти");
            var loaded=new WorldState {worldId=world.worldId};
            loaded.actors.Add(StateJson.Copy(boss));
            Check(!new Remains.Presentation.ActorDeathReceipts().TryObserve(loaded,outcome),"Эффект смерти после загрузки");
            var plan=CreatureDeathLoot.PrepareSharedHost(world,boss,true);
            Check(plan!=null && plan.ApplyAccepted(world) && !plan.ApplyAccepted(world),"Однократная выдача");
            Check(InventorySource.FromBody(boss)==null && ActorPresence.Hidden(boss),"Осталось тело");
            void Take(string id)
            {
                var drop=world.containers.SingleOrDefault(x=>x.id==CampaignKeys.Drop(boss.id,id));
                Check(drop!=null && drop.items.Single().definition=="item:"+id && !boss.inventory.Any(i=>i.definition=="item:"+id),"Добыча "+id);
                player.Position=drop.Position;
                Check(inventory.PrepareClaim("story:"+id,drop.id,drop.items.Single().id,player,out var reason),"Подбор "+id+" "+reason);
            }
            int safeLock=safe.lockLevel,caseLock=box.lockLevel;
            Check(safeLock>0 && (caseId==CampaignKeys.MinistryCase?caseLock>=0:caseLock>0),
                $"Замки до выдачи {safeLock}/{caseLock}");
            Take(key);
            Check(safe.lockLevel==safeLock && box.lockLevel==caseLock,"Резерв изменил замки");
            if(gate!=null)Check(gate.switchLocked && !gate.CanInteract,"Склад открыт до подтверждения ключа");
            CampArenaChecks.CheckAccess(world,player,boss.id==CampaignProgress.AlicornBoss?"bossalicorn1":"bossnecr1",false);
            inventory.CommitGrant(world.pendingGrants.Single());
            CampArenaChecks.CheckAccess(world,player,boss.id==CampaignProgress.AlicornBoss?"bossalicorn1":"bossnecr1",true);
            if(gate!=null)Check(gate.Blocks && gate.CanInteract && !gate.Locked &&
                StateJson.Copy(gate).CanInteract,"Ключ должен разблокировать склад без распахивания двери");
            Check(safe.lockLevel==0 && box.lockLevel==0,"Открытие тайников");
            Take(artifact);
            Debug.Log($"CampaignBossChecks PASS {boss.id}, {key}, {artifact}, два тайника");
        }
    }
}
