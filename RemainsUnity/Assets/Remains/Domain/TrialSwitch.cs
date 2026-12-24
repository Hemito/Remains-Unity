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
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public PlatformCommand platform;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public TrialTargetMotion motion;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool coded;
        public bool Locked(WorldState world,MechanismButtonState button)=>action=="painting"
            ?world.trials[button.level].cover.Blocked(world,button)
            :coded && (!world.factoryPanels.TryGetValue(button.id,out var state) || !state.resolved);
        public bool manual,objective;
        public float size;
        public double duration,until;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int disorientSeconds;

        public void Validate(string id)
        {
            if(action is not ("generator" or "lift" or "liftOn" or "liftOff" or "wave" or "press" or "open" or "unlock" or "swap" or "close" or "shoot" or "painting") ||
                (action=="shoot")!=(emitter!=null) || coded && (!manual || damageType!=null || action is not ("swap" or "open")) ||
                disorientSeconds<0 || disorientSeconds>30 || disorientSeconds>0 && (!manual || damageType!=null) ||
                !double.IsFinite(duration) || duration<0 || !double.IsFinite(until) || until<0 ||
                !float.IsFinite(size) || size<=0 || (!manual && damageType==null))
                throw new InvalidOperationException("Некорректная кнопка испытания "+id);
            emitter?.Validate(id);
            platform?.Validate(id);
            motion?.Validate(id);
            if(damageType!=null && damageType!="*")DamageTypes.Validate(damageType);
        }

        public bool Accepts(string type)=>damageType!=null && (damageType=="*" || damageType==type);
        public Rect Bounds(MechanismButtonState button,double now=0)
        {
            var offset=motion?.Offset(now)??Vector2.zero;
            return new Rect(button.x-size*.5f+offset.x,button.y+offset.y,size,size);
        }

        public static void Press(WorldState world,MechanismButtonState button,double now)
        {
            var control=button.trial;
            control.platform?.Execute(world,button,now);
            if(control.action=="painting")
            {
                world.trials[button.level].cover.Move(world,button,now);
                return;
            }
            if(control.action=="wave")
            {
                var state=world.trials[button.level];
                if(state.wavesStarted || state.wavesRemaining<=0)return;
                state.wavesStarted=true;
                state.nextWaveAt=now+3;
            }
            if(control.action=="liftOff")
            {
                var enable=world.mechanismButtons.Find(b=>b.level==button.level && b.roomId==button.roomId &&
                    b.groupId==button.groupId && b.trial?.action=="liftOn");
                if(enable==null)throw new InvalidOperationException("Нет кнопки включения подъёмника "+button.id);
                if(enable.pressed){enable.pressed=false;enable.Changed(world);}
            }
            bool toggle=control.action=="lift" || control.coded || control.manual && control.platform?.action=="pop";
            button.pressed=!toggle || !button.pressed;
            button.Changed(world);
            if(control.duration>0)control.until=now+control.duration;
            foreach(var id in button.doors)
            {
                var door=world.doors.Find(d=>d.id==id && d.level==button.level);
                if(door==null)throw new InvalidOperationException($"Кнопка {button.id}: нет двери {id}.");
                if(door.Destroyed || door.trialSealed)continue;
                if(control.action=="unlock")Unlock(world,door);
                else
                {
                    bool open=control.action=="swap"?!door.open:control.action=="open";
                    // Interact.setAct("open",1) releases the lock, including the signal-only hatch.
                    if(open && (world.trials?.ContainsKey(button.level)==true ||
                        control.action=="open" && door.campaignKey==null &&
                        (door.definition is "hatch1" or "hatch2" || door.definition=="door3" && control.damageType!=null)))
                        door.switchLocked=false;
                    SetOpen(world,door,open,now);
                }
            }
            if(control.objective)TrialProgress.Record(world,button.level,button.id,"box");
        }

        internal static bool Unlock(WorldState world,DoorState door)
        {
            if(door.Destroyed || door.trialSealed || !door.switchLocked && !door.Locked)return false;
            door.switchLocked=false;
            if(door.skillLock!=null)door.skillLock.unlocked=true;
            door.revision++;
            WorldChanges.Mark(world,door);
            return true;
        }

        public static void ScheduleClose(DoorState door,double now)=>
            door.closeAt=door.open && door.closeDelay>0?now+door.closeDelay:0;

        public static void SetOpen(WorldState world,DoorState door,bool open,double now)
        {
            if(door.Destroyed || door.trialSealed || !open && DoorOccupancy.IsOccupied(world,door))return;
            if(door.skillLock!=null)door.skillLock.unlocked=true;
            door.open=open;
            ScheduleClose(door,now);
            door.revision++;
            WorldChanges.Mark(world,door);
        }

        public static bool Expire(WorldState world,MechanismButtonState button,double now)
        {
            var control=button.trial;
            if(control==null || control.until<=0 || control.until>now)return false;
            control.until=0;
            button.pressed=false;
            button.Changed(world);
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
