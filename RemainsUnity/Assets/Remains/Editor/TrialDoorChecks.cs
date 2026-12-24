using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TrialDoorChecks
    {
        internal static void Check(WorldState source,string level,RoomTrial trial)
        {
            var room=FactoryContentSources.Require(source,level);
            var root=room.GetComponent<FactoryLevelRoot>();
            var doors=source.doors.Where(d=>d.level==level).ToDictionary(d=>d.id);
            foreach(var placement in root.Objects)
            {
                var obj=placement.Source;
                if(!doors.TryGetValue(placement.Id,out var door))continue;
                void Assert(bool valid,string rule)
                {
                    if(!valid)throw new InvalidOperationException($"Испытание {trial.id}, {door.id}, {obj.Type}, код {obj.Code}: {rule}.");
                }
                if(obj.Type is "remains:obj:window1" or "remains:obj:window2" or "remains:obj:grate" or "remains:obj:hgrate" or
                    "remains:obj:septum" or "remains:obj:platform1")
                    Assert(!door.Locked && !door.CanInteract,"ручное открытие неподвижной преграды");
                if(obj.Params.ContainsKey("indestruct"))Assert(door.integrity==null,"разрушаемая преграда");
                if(obj.Params.ContainsKey("inter"))Assert(!door.CanInteract,"ручное открытие");
                if(obj.Params.ContainsKey("prize"))
                    Assert(!door.Locked && !door.switchLocked && door.trialSealed!=trial.unlocked,"защита приза");
                if(obj.Params.TryGetValue("lock",out var raw) && raw=="0")Assert(!door.Locked,"явно снятый замок");
                if(obj.Params.Count==0 && obj.Type=="remains:obj:door3")
                    Assert(door is {Locked:true,skillLock:{kind:LockSkillRules.Mechanical,difficulty:>=3,lockHealth:16}},"замок бронедвери");
                if(obj.Params.Count==0 && obj.Type=="remains:obj:door4")
                    Assert(door is {Locked:true,skillLock:{kind:LockSkillRules.Panel,difficulty:>=3 and <=7}},"защита поля");
            }
            if(trial.id=="director")
            {
                var point=root.Objects.Single(p=>p.Source.Type=="remains:obj:door1");
                var baseline=doors[point.Id];
                var example=StateJson.Copy(source);
                var door=example.FindDoor(baseline.id);
                bool unlocked=false,locked=false;
                for(int seed=104;seed<168 && !(unlocked && locked);seed++)
                {
                    var candidate=new WorldState{worldId=source.worldId,seed=seed};
                    var roll=TrialDoorRules.Roll(point,level,candidate);
                    if(StateJson.ToJson(new[]{roll})!=StateJson.ToJson(new[]{TrialDoorRules.Roll(point,level,candidate)}))
                        throw new InvalidOperationException("Директор: замок изменился при повторной генерации.");
                    if(roll==null)unlocked=true;
                    else
                    {
                        if(roll.kind!=LockSkillRules.Mechanical || roll.difficulty<1 || roll.lockHealth!=10)
                            throw new InvalidOperationException("Директор: неверная прочность или тип замка.");
                        locked=true;
                    }
                    if(baseline.Locked!=(roll!=null))door.skillLock=roll;
                }
                if(!unlocked || !locked || baseline.Locked==door.Locked)
                    throw new InvalidOperationException("Директор: не проверены оба состояния входа.");
                TrialInteractionChecks.WalkDirector(example,level,room);
            }
            if(trial.id=="podval")
            {
                var world=StateJson.Copy(source);
                var hatch=world.FindDoor(root.Objects.Single(p=>p.Source.Code=="VxFe2tnmq1k9nL5M").Id);
                var entrance=world.FindDoor(root.Objects.Single(p=>p.Source.Code=="MkRYCCgSefQyxfSV").Id);
                var button=world.mechanismButtons.Single(b=>b.level==level && b.doors.Contains(hatch.id));
                if(!hatch.switchLocked || hatch.CanInteract || hatch.open || button.doors.Count!=2)
                    throw new InvalidOperationException("Подвал: люк доступен до сигнала.");
                TrialSwitch.Press(world,button,42);
                var saved=StateJson.Copy(world);
                if(!saved.FindDoor(hatch.id).CanInteract || button.doors.Any(id=>!saved.FindDoor(id).open) ||
                    !saved.FindDoor(entrance.id).switchLocked || saved.trials[level].completed)
                    throw new InvalidOperationException("Подвал: сигнал должен открыть решётку и люк.");
            }
            if(trial.id=="sttech")
            {
                var marker=root.Objects.Single(p=>p.Source.Code=="jfbo6A4BxBcH8agV");
                var world=StateJson.Copy(source);
                var door=world.FindDoor(level+":0,0:sttechA1");
                var guard=world.Find(marker.Id);
                var visitor=new ActorState{id="sttech-player",level=level,player=true,connected=true,health=100,
                    Position=door.Bounds.center};
                var access=new NearbyDoorAccess();
                if(!door.switchLocked || DoorOperations.SetOpen(door,visitor,door.revision,true,access,false,out _)!=DoorChange.Rejected)
                    throw new InvalidOperationException("Стойл-Тек: доступ к двери до победы над охранником.");
                var layout=RoomContentBatch.Read(room,level).doors;
                door.switchLocked=false; // Legacy untouched door.
                int backups=0;
                void Restore(WorldState save)=>DoorContentInstaller.RestoreUnusedSkillLocks(save,new[]{layout},()=>backups++);
                Restore(world);
                Restore(world);
                if(!door.switchLocked || backups!=1)throw new InvalidOperationException("Стойл-Тек: восстановление старого замка.");
                var controls=FactoryContentSources.CreateTrialControls(world);
                float normal=CreatureCatalog.Load().Require(guard.actorType).spawn.InitialHealth;
                if(guard.factoryEnemy.rolledChampion!=1 || guard.factoryEnemy.ActiveRank()!=0 ||
                    !Mathf.Approximately(guard.factoryEnemy.baseHealth,3*normal) ||
                    !Mathf.Approximately(guard.factoryEnemy.maxHealth,3*normal*FactoryEnemyScaling.HealthFactor(guard.factoryEnemy.enemyLevel)) ||
                    !door.switchLocked || door.CanInteract || controls.OnActorChanged(guard))
                    throw new InvalidOperationException($"Офис Стойл-Тек, охранник {guard.id}, здоровье {guard.factoryEnemy.baseHealth}, дверь {door.id}.");
                var damage=new DamageReceiver(new PrototypeDamageRule());
                if(!damage.ApplyContact(guard,"sttech-shot",DamageTypes.Laser,guard.health*1000f) ||
                    !controls.OnActorChanged(guard) || controls.OnActorChanged(guard) || door.open || !door.CanInteract ||
                    door.Locked || world.trials[level].completed)
                    throw new InvalidOperationException("Стойл-Тек: гибель охранника должна только снять замок.");
                var restored=StateJson.Copy(world);
                Restore(restored);
                FactoryContentSources.CreateTrialControls(restored);
                var copy=restored.FindDoor(door.id);
                if(backups!=1 || copy.revision!=door.revision || !copy.CanInteract || copy.open ||
                    DoorOperations.SetOpen(copy,visitor,copy.revision,true,access,false,out _)!=DoorChange.Changed ||
                    restored.trials[level].completed)
                    throw new InvalidOperationException("Стойл-Тек: состояние после загрузки.");
            }
            if(trial.id is "biblio" or "sentinels")
            {
                var world=StateJson.Copy(source);
                var gates=world.doors.Where(d=>d.level==level && d.switchLocked).ToArray();
                var security=FactoryContentSources.Security(world,level);
                if(gates.Length!=(trial.id=="biblio"?2:1) || gates.Any(d=>d.CanInteract))
                    throw new InvalidOperationException("Доступ до взлома "+level);
                security.Unlock(world,security.Panels.Single(p=>p.kind==PanelKind.Locks).id);
                if(gates.Any(d=>!d.CanInteract || d.open || d.Locked) || world.trials[level].completed ||
                    world.doors.Any(d=>d.level==level && trial.prizes.Any(p=>d.id==level+":0,0:"+p) && !d.trialSealed))
                    throw new InvalidOperationException("Связь терминала с дверями "+level);
            }
            Debug.Log($"TrialDoorChecks PASS {trial.id} дверей {doors.Count}, замков {doors.Values.Count(d=>d.Locked)}.");
        }
    }
}
