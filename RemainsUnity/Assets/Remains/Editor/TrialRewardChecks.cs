using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TrialRewardChecks
    {
        public static void Check(WorldState original,string level,RoomTrial trial)
        {
            var room=FactoryContentSources.Require(original,level);
            var root=room.GetComponent<FactoryLevelRoot>();
            var boxes=new HashSet<string>(StringComparer.Ordinal);
            int placed=0,claimed=0;
            foreach(var point in root.Objects)
            {
                var source=point.Source;
                // Terminal delivery is checked after the panel action by RegionChecks.CheckData.
                if(source.Type=="remains:obj:term3")continue;
                if(source.Items.Count==0 && !trial.prizes.Contains(source.Id))continue;
                var box=original.containers.SingleOrDefault(b=>b.id==point.Id);
                if(box==null)
                {
                    if(source.Items.Count==0 && original.doors.Any(d=>d.id==point.Id && d.trialSealed!=trial.unlocked))continue;
                    var actor=original.Find(point.Id);
                    foreach(var item in source.Items)
                    {
                        if(actor==null || actor.inventory.Where(i=>i.definition=="item:"+item["id"]).Sum(i=>i.count)!=1)
                            throw new InvalidOperationException($"Испытание {trial.id}: нет предмета у NPC {point.Id}.");
                        placed++;
                    }
                    if(source.Items.Count==0)throw new InvalidOperationException("Нет призовой двери "+point.Id);
                    continue;
                }
                boxes.Add(box.id);
                if(trial.prizes.Contains(source.Id) && box.trialSealed==trial.unlocked)
                    throw new InvalidOperationException("Неверная блокировка "+box.id);
                var authored=box.items.Where(i=>i.extensions?.ContainsKey("sourceImportant")==true).ToArray();
                // В w_encl три записи bcell по 24 объединяются в одну стопку.
                var groups=source.Items.GroupBy(i=>(id:i["id"],important:i.ContainsKey("imp")?2:1)).ToArray();
                if(authored.Length!=groups.Length)
                    throw new InvalidOperationException($"Испытание {trial.id}: стопок {authored.Length}/{groups.Length} в {box.id}.");
                foreach(var group in groups)
                {
                    var parts=group.Key.id.Split('^');
                    string id=parts[0];
                    int grade=parts.Length==1?0:int.Parse(parts[1],CultureInfo.InvariantCulture);
                    var stack=authored.SingleOrDefault(i=>(int)i.extensions["sourceGrade"]==grade && (int)i.extensions["sourceImportant"]==group.Key.important &&
                        ((string)i.extensions["sourceDefinition"]).EndsWith(":"+id,StringComparison.Ordinal));
                    int quantity=group.Sum(item=>item.TryGetValue("kol",out var value)?int.Parse(value,CultureInfo.InvariantCulture):1);
                    if(stack==null || !ContainerAccess.VisibleTo(null,stack) || (int)stack.extensions["sourceImportant"]!=group.Key.important)
                        throw new InvalidOperationException($"Испытание {trial.id}: нет общего вложения {box.id}/{id}.");
                    // For a weapon kol encodes condition, not the number of copies.
                    if((string)stack.extensions["sourceDefinition"]=="weapon:"+id)
                    {
                        if(group.Count()!=1 || stack.count!=1 || quantity==2 && (double)stack.extensions["sourceConditionFraction"]!=1)
                            throw new InvalidOperationException("Неверное состояние предмета "+stack.id);
                    }
                    else if(stack.count!=quantity)throw new InvalidOperationException("Неверное количество "+stack.id);
                    placed++;
                }
            }
            if(boxes.Count>0)
            {
                var world=ValidatedStateCopy.Copy(original);
                var progress=world.trials[level];
                var first=new ActorState {id="reward-first",owner="one",level=level,player=true,connected=true};
                var second=new ActorState {id="reward-second",owner="two",level=level,player=true,connected=true};
                world.actors.Add(first);world.actors.Add(second);
                var shared=new SharedInventory(world);
                var prizes=world.containers.Where(b=>boxes.Contains(b.id)).ToArray();
                foreach(var box in prizes.Where(b=>b.trialSealed))
                {
                    first.Position=box.Position;
                    if(ContainerAccess.Accessible(first,box,null,null) ||
                        box.items.Any(i=>shared.PrepareClaim("early:"+i.id,box.id,i.id,first)))
                        throw new InvalidOperationException("Досрочная выдача "+box.id);
                }
                if(trial.id=="director")
                {
                    var security=FactoryContentSources.Security(world,level);
                    security.Unlock(world,security.Panels.Single(p=>p.kind==PanelKind.Locks).id);
                }
                // Exercise reward publication separately from the individual win-condition tests.
                progress.remaining.Clear();progress.wavesRemaining=0;
                progress.Complete(world,level);
                var legacy=prizes.FirstOrDefault(b=>progress.prizes.Contains(b.id));
                if(legacy!=null)
                {
                    legacy.mineLevel=1;legacy.signalTrap=true;
                    var batch=RoomContentBatch.Read(room,level);
                    if(!RoomContentInstaller.Apply(world,batch) ||
                        legacy.AlarmArmed || legacy.trialSealed || !progress.completed ||
                        RoomContentInstaller.Apply(world,batch))
                        throw new InvalidOperationException("Не восстановлен доступ к награде "+legacy.id);
                }
                var saved=new Dictionary<string,string>();
                var claims=new Dictionary<string,string>();
                foreach(var box in prizes)
                {
                    if(box.trialSealed)throw new InvalidOperationException("Награда осталась закрыта "+box.id);
                    first.Position=second.Position=box.Position;
                    if(LockSkillRules.IsLocked(box))
                    {
                        if(box.items.Any(i=>shared.PrepareClaim("locked:"+i.id,box.id,i.id,first)))
                            throw new InvalidOperationException("Предмет из запертого контейнера "+box.id);
                        TrialInteractionChecks.ModelUnlock(box,first);
                    }
                    foreach(var visitor in new[]{first,second})
                        if(ContainerInspectionRules.Apply(world,visitor,new ContainerInspectionContext(world,visitor,box),
                            false,null,null,out var denial)==ContainerInspectChange.Rejected)
                            throw new InvalidOperationException($"Осмотр {box.id}: {denial}");
                    foreach(var item in box.items.Where(i=>ContainerAccess.VisibleTo(first,i)).ToArray())
                    {
                        string tx="take:"+item.id;
                        if(!shared.PrepareClaim(tx,box.id,item.id,first,out var reason) ||
                            shared.PrepareClaim("race:"+item.id,box.id,item.id,second))
                            throw new InvalidOperationException($"Выдача {box.id}/{item.id}: {reason}");
                        claims.Add(tx,item.id);
                    }
                    saved.Add(box.id,StateJson.ToJson(box.items));
                }
                // Restore between reservation and delivery, as after a host handoff.
                var restored=StateJson.Copy(world);
                shared=new SharedInventory(restored);
                first=restored.Find(first.id);second=restored.Find(second.id);
                foreach(var grant in restored.pendingGrants.Where(g=>claims.ContainsKey(g.transaction)).ToArray())
                {
                    string item=claims[grant.transaction];
                    if(grant.item.id!=item || grant.recipient!=first.id)throw new InvalidOperationException("Изменился резерв "+item);
                    shared.CommitGrant(grant);
                    var received=InventoryStacks.Find(first,item);
                    if(received==null || received.definition!=grant.item.definition ||
                        InventoryStacks.Find(second,item)!=null || shared.PrepareClaim(grant.transaction,grant.containerId,item,second))
                        throw new InvalidOperationException("Потеря или повтор награды "+item);
                    claimed++;
                }
                if(trial.id=="talisman")ZambeziChecks.Talisman(restored,first);
                if(claimed!=claims.Count)throw new InvalidOperationException("Потеря резервов "+trial.id);
                restored=StateJson.Copy(restored);
                RoomContentInstaller.Apply(restored,RoomContentBatch.Read(room,level));
                foreach(var pair in saved)
                {
                    var box=restored.containers.Single(b=>b.id==pair.Key);
                    if(box.trialSealed || StateJson.ToJson(box.items)!=pair.Value || !restored.trials[level].completed)
                        throw new InvalidOperationException("Изменение награды после возврата "+box.id);
                }
            }
            Debug.Log($"Trial rewards PASS {trial.id}: placed={placed}, containers={boxes.Count}, claimed={claimed}");
        }
    }
}
