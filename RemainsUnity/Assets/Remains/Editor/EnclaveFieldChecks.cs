using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class EnclaveFieldChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Поля Анклава. "+context);
        }
        public static void Run(WorldState source,FactoryLevelRoot root)
        {
            const string level="encl";
            var world=StateJson.Copy(source);
            var security=FactoryContentSources.Security(world,level);
            var controls=root.Objects.Where(EnclaveFieldControl.Code).ToArray();
            var fields=root.Objects.Where(EnclaveFieldControl.Field).ToArray();
            Check(controls.Length==2 && fields.Length==5,"Группы на seed 104");
            var doors=fields.Select(p=>world.FindDoor(p.Id)).ToArray();
            Check(doors.All(d=>d!=null && !d.open) && doors.Count(d=>d.skillLock is {difficulty:3,kind:LockSkillRules.Panel})==4,
                "Начальное состояние полей");
            var actor=new ActorState {id="field-test",player=true,connected=true,level=level,health=100,actorType="pony"};
            world.actors.Add(actor);
            var operations=new MechanismOperations(world);
            var catalog=MechanismCatalogAsset.Load();
            foreach(var p in controls)
            {
                var button=world.mechanismButtons.Single(b=>b.id==p.Id);
                actor.Position=new Vector2(button.x,button.y);
                bool Toggle(int attempt)
                {
                    var r=operations.TryToggleDoors(actor,button,
                    catalog.Button(button.definition).CreateDefinition().interactionRadius,button.revision,
                    "mechanism:test:"+attempt+":"+button.id,10);
                    if(!r.Changed && attempt>1)throw new InvalidOperationException(button.id+" "+r.Reason);
                    return r.Changed;
                }
                Check(button.doors.Count==2 && button.trial.coded && !Toggle(1),"Обход кода "+p.Id);
                var panel=security.Panel(p.Id);
                Check(panel!=null && panel.RequiresHold && !panel.OpenTerminal &&
                    security.AttemptPanel(world,panel,new PanelState(),actor,null,true)==FactoryPanel.Result.Success,"Снятие кода "+p.Id);
                security.ReadData(world,actor,p.Id);
                Check(doors.All(d=>!d.open) && Toggle(2) &&
                    doors.All(d=>d.open==button.doors.Contains(d.id)),"Отдельное включение "+p.Id+" "+string.Join(",",button.doors)+" / "+string.Join(",",doors.Select(d=>d.id+"="+d.open+" seal="+d.trialSealed+" destroyed="+d.Destroyed)));
                Check(Toggle(3) && doors.All(d=>!d.open),"Возврат полей "+p.Id);
            }
            var target=root.Objects.Single(EnclaveFieldControl.Target);
            var shot=world.mechanismButtons.Single(b=>b.id==target.Id);
            var point=shot.trial.Bounds(shot).center;
            var muzzle=point+(target.Room.Cell.Mirror?Vector2.right:Vector2.left)*1.6f;
            var gate=world.FindDoor(shot.doors.Single());
            var shots=new TrialControls(world);
            var room=RoomLayout.Load(level,world);
            Check(!gate.interactive && shots.HasTargets(level),"Способ включения грузового барьера");
            Check(shots.Flight(level,muzzle,point,DamageTypes.Bullet,room,10),
                $"Выстрел {muzzle} → {point}, препятствие {ShotObstacles.Limit(room,muzzle,point)}, нажата {shot.pressed}");
            Check(gate.open && doors.Count(d=>d.open)==1,"Связи кнопки грузового отсека "+gate.id);
            world.actors.Remove(actor);
            var saved=StateJson.Copy(world);
            var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
            RoomContentInstaller.Apply(saved,batch);
            Check(saved.FindDoor(gate.id).open && controls.All(p=>FactorySecurity.Disabled(saved,p.Id)) &&
                saved.mechanismButtons.Count(b=>b.level==level && b.trial?.coded==true)==2,"Повторная установка");
            var prior=StateJson.Copy(source);
            prior.doors.RemoveAll(d=>fields.Any(p=>p.Id==d.id));
            prior.mechanismButtons.RemoveAll(b=>b.id==target.Id || controls.Any(p=>p.Id==b.id));
            prior.contentPatches.Remove(batch.doors.patch);
            prior.contentPatches.Add(batch.doors.expansion.previousPatch);
            prior.contentPatches.Remove(batch.mechanisms.patch);
            if(prior.mechanismButtons.Any(b=>b.level==level))
                prior.contentPatches.Add(batch.mechanisms.expansion.previousPatch);
            Check(RoomContentInstaller.Apply(prior,batch) &&
                fields.All(p=>prior.doors.Count(d=>d.id==p.Id)==1) &&
                prior.mechanismButtons.Count(b=>b.level==level && b.trial?.coded==true)==2,"Загрузка старой базы");
            Debug.Log("EnclaveFieldChecks PASS, пять полей, две кодовые кнопки, выстрел и загрузка");
        }
    }
}
