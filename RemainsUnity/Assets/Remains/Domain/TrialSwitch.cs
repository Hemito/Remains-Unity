using System;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class TrialSwitch
    {
        public string action,damageType;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public TrialEmitter emitter;
        public bool manual,objective;
        public float size;
        public double duration,until;

        public void Validate(string id)
        {
            if(action is not ("generator" or "lift" or "wave" or "press" or "open" or "unlock" or "swap" or "close" or "shoot") ||
                (action=="shoot")!=(emitter!=null) ||
                !double.IsFinite(duration) || duration<0 || !double.IsFinite(until) || until<0 ||
                !float.IsFinite(size) || size<=0 || (!manual && damageType==null))
                throw new InvalidOperationException("Некорректная кнопка испытания "+id);
            emitter?.Validate(id);
            if(damageType!=null && damageType!="*")DamageTypes.Validate(damageType);
        }

        public bool Accepts(string type)=>damageType!=null && (damageType=="*" || damageType==type);
        public Rect Bounds(MechanismButtonState button)=>new Rect(button.x-size*.5f,button.y,size,size);

        public static void Press(WorldState world,MechanismButtonState button,double now)
        {
            var control=button.trial;
            if(control.action=="wave")
            {
                var state=world.trials[button.level];
                if(state.wavesStarted || state.wavesRemaining<=0)return;
                state.wavesStarted=true;
                state.nextWaveAt=now+3;
            }
            button.pressed=control.action!="lift" || !button.pressed;
            button.revision++;
            if(control.duration>0)control.until=now+control.duration;
            foreach(var id in button.doors)
            {
                var door=world.doors.Find(d=>d.id==id && d.level==button.level);
                if(door==null)throw new InvalidOperationException($"Кнопка {button.id}: нет двери {id}.");
                if(door.Destroyed || door.trialSealed)continue;
                if(control.action=="unlock")
                {
                    door.switchLocked=false;
                    if(door.skillLock!=null)door.skillLock.unlocked=true;
                }
                else
                {
                    SetOpen(world,door,control.action=="swap"?!door.open:control.action=="open",now);
                    continue;
                }
                door.revision++;
                WorldChanges.Mark(world,door);
            }
            if(control.objective)TrialProgress.Record(world,button.level,button.id,"box");
        }

        public static void SetOpen(WorldState world,DoorState door,bool open,double now)
        {
            if(door.Destroyed || door.trialSealed || !open && DoorOccupancy.IsOccupied(world,door))return;
            if(door.skillLock!=null)door.skillLock.unlocked=true;
            door.open=open;
            door.closeAt=open && door.closeDelay>0?now+door.closeDelay:0;
            door.revision++;
            WorldChanges.Mark(world,door);
        }

        public static bool Expire(WorldState world,MechanismButtonState button,double now)
        {
            var control=button.trial;
            if(control==null || control.until<=0 || control.until>now)return false;
            control.until=0;
            button.pressed=false;
            button.revision++;
            if(control.objective && world.trials!=null && world.trials.TryGetValue(button.level,out var state) && !state.completed)
                state.remaining[button.id]="box";
            return true;
        }

        public static bool Close(WorldState world,DoorState door,double now)
        {
            if(door.closeAt<=0 || door.closeAt>now)return false;
            return CloseIfClear(world,door);
        }

        public static void PowerGenerator(WorldState world,MechanismButtonState button)
        {
            button.pressed=true;
            world.lampRevision++;
            foreach(string id in button.doors)
            {
                var door=world.doors.Find(d=>d.id==id && d.level==button.level)
                    ??throw new InvalidOperationException($"Генератор {button.id}: нет двери {id}.");
                if(door.Destroyed)continue;
                door.switchLocked=false;
                if(CloseOnExit(world,door))continue;
                if(door.open && !door.trialSealed)door.closeAt=double.Epsilon;
                door.revision++;
                WorldChanges.Mark(world,door);
            }
        }

        public static bool CloseOnExit(WorldState world,DoorState door)
        {
            return door.open && !door.Destroyed && !door.trialSealed && CloseIfClear(world,door);
        }

        static bool CloseIfClear(WorldState world,DoorState door)
        {
            if(DoorOccupancy.IsOccupied(world,door))return false;
            door.closeAt=0;
            door.open=false;
            door.revision++;
            WorldChanges.Mark(world,door);
            return true;
        }
    }
}
