using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Content
{
    internal static class TrialInstallation
    {
        public static bool Missing(WorldState world,string level,RoomTrial trial)=>
            trial!=null && (world.trials==null || !world.trials.ContainsKey(level));

        // Earlier saves could contain an opened, destroyed objective still waiting for its first inspection.
        static bool BrokenObjective(TrialProgress progress,ContainerState box,string level)=>
            box.level==level && box.shell is {Destroyed:true} && box.appearance is {opened:true} &&
            progress.remaining.TryGetValue(box.id,out var kind) && kind=="box";

        public static bool NeedsInstall(WorldState world,string level,RoomTrial trial)=>
            Missing(world,level,trial) || trial!=null && (ClearPrizeProtection(world,level,trial,false) ||
            world.trials[level] is {completed:false} progress && progress.remaining.ContainsValue("box") &&
            world.containers.Exists(b=>BrokenObjective(progress,b,level)));

        // Prize objects are gated by trial completion, including in worlds generated before this rule.
        private static bool ClearPrizeProtection(WorldState world,string level,RoomTrial trial,bool apply)
        {
            bool changed=false;
            foreach(string prize in trial.prizes)
            {
                string key=level+":0,0:"+prize;
                var box=world.containers.Find(c=>c.id==key);
                if(box!=null)
                {
                    if(box.mineLevel<=0)continue;
                    if(!apply)return true;
                    box.mineLevel=0;
                    WorldChanges.Mark(world,box);
                }
                else
                {
                    var door=world.FindDoor(key);
                    if(door==null || door.alarmLevel<=0)continue;
                    if(!apply)return true;
                    door.alarmLevel=0;
                    door.revision++;
                    WorldChanges.Mark(world,door);
                }
                changed=true;
            }
            return changed;
        }

        public static TrialProgress Prepare(WorldState world,string level,RoomTrial trial)
        {
            if(!Missing(world,level,trial))return null;
            string prefix=level+":0,0:";
            var state=new TrialProgress {id=trial.id,wavesRemaining=trial.waves.Length};
            if(trial.id==HiddenSafe.Trial)
            {
                var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
                state.cover=TrialSwitchLayout.Painting(root);
                state.spectre=TrialSensors.Spectre(root);
            }
            foreach(var target in trial.targets)
            {
                string key=prefix+target.id;
                state.remaining.Add(key,target.kind);
                bool present=target.kind=="unit"?world.Find(key)!=null:
                    world.containers.Exists(c=>c.id==key) || world.mechanismButtons.Exists(b=>b.id==key) ||
                    FactoryContentSources.Security(world,level)?.Panel(key)?.kind==PanelKind.Data;
                if(!present)UnityEngine.Debug.LogWarning($"Испытание {trial.id}: цель {key} ({target.type}) не установлена, автоматический зачёт запрещён.");
            }
            foreach(string prize in trial.prizes)
            {
                string key=prefix+prize;
                var box=world.containers.Find(c=>c.id==key);
                var door=world.doors.Find(d=>d.id==key);
                if((box==null)==(door==null))
                    throw new InvalidOperationException($"Испытание {trial.id}: требуется ровно одна награда {key}.");
                if(!trial.unlocked)state.prizes.Add(key);
            }
            if(state.remaining.Count==0 && state.wavesRemaining==0)
                throw new InvalidOperationException($"Пустое испытание {level}/{trial.id}.");
            return state;
        }

        // Before armored panes existed, players could save inside or beyond either sealed gallery.
        // On that upgrade only, move those bodies to the accessible face, keeping height and progress.
        internal static void RestoreGalleryPlayers(WorldState world,string level)
        {
            var control=world.mechanismButtons.Find(b=>b.level==level && b.trial?.emitter!=null);
            if(control==null)throw new InvalidOperationException($"Нет пульта галереи {level}.");
            foreach(var actor in world.actors)
            {
                if(!actor.player || actor.level!=level)continue;
                var hull=Anatomy.Movement(actor);
                foreach(var pane in world.doors)
                {
                    if(pane.level!=level || pane.definition!="window2" || !pane.Blocks ||
                        actor.y>=pane.y+pane.height || actor.y+hull.height<=pane.y)continue;
                    bool left=control.x<pane.x;
                    float edge=left?pane.x-hull.width*.5f:pane.x+pane.width+hull.width*.5f;
                    if(left?actor.x<=edge:actor.x>=edge)continue;
                    UnityEngine.Debug.LogWarning($"Обновление {level}: персонаж {actor.id} за новым окном {pane.id}, X {actor.x} → {edge}.");
                    actor.x=edge;
                    break;
                }
            }
        }

        public static bool Install(WorldState world,string level,RoomTrial trial,TrialProgress state)
        {
            if(state==null)
            {
                if(trial==null)return false;
                var progress=world.trials[level];
                bool changed=ClearPrizeProtection(world,level,trial,true);
                if(!progress.completed && progress.remaining.ContainsValue("box"))
                    foreach(var box in world.containers)
                        if(BrokenObjective(progress,box,level))changed|=TrialProgress.Record(world,level,box.id,"box");
                if(changed)world.revision++;
                return changed;
            }
            foreach(string prize in trial.prizes)
            {
                string key=level+":0,0:"+prize;
                var box=world.containers.Find(c=>c.id==key);
                if(box!=null)
                {
                    box.trialSealed=box.retreat!=null || !trial.unlocked;
                    box.mineLevel=0;
                    box.lockLevel=0;
                    WorldChanges.Mark(world,box);
                }
                else
                {
                    var door=world.doors.Find(d=>d.id==key);
                    door.trialSealed=!trial.unlocked;
                    door.alarmLevel=0;
                    if(door.skillLock!=null)door.skillLock.unlocked=true;
                    WorldChanges.Mark(world,door);
                }
            }
            world.trials??=new Dictionary<string,TrialProgress>(StringComparer.Ordinal);
            world.trials.Add(level,state);
            state.cover?.Seal(world,true);
            return true;
        }
    }
}
