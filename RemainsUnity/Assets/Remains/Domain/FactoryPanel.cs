using System;
using UnityEngine;

namespace Remains.Domain
{
    public enum TurretControl { Normal, Offline, Allied }
    public enum PanelKind { Alarm, Cell, Robots, Locks, Data, Trigger, TrialHelp, Lift }
    [Serializable] public sealed class PanelState
    {
        public int attempts;
        public int? remaining;
        public bool resolved,allied;
    }

    public sealed class FactoryPanel
    {
        public readonly string id,level;
        public readonly Rect area;
        public readonly PanelKind kind;
        public string LiftNumber {get;}
        private readonly string requiredHazard;
        private readonly int difficulty,masterRank;
        private readonly int? attempts;
        private readonly DoorState door;
        private readonly ContainerState box;
        public FactoryPanel Alarm {get;}
        private readonly string protectedTerminal;
        public bool Attached=>door!=null || box!=null || protectedTerminal!=null;
        private FactoryPanel(FactoryPanel terminal,int alarmLevel)
            :this(terminal.id+":alarm",terminal.level,terminal.area,PanelKind.Alarm,alarmLevel)
            =>protectedTerminal=terminal.id;
        public static string SignalText()=>Content.GameLocalization.Text("gui:signal[0]/n[0]","Сигнализация",nameof(FactoryPanel));
        public FactoryPanel(DoorState target):this(target.id,target.level,target.InteractionBounds,PanelKind.Alarm)=>door=target;
        public FactoryPanel(ContainerState target):this(target.id,target.level,((InventorySource)target).Bounds,PanelKind.Alarm)=>box=target;
        public static bool InformationLock(ContainerState box)=>box is {definition:"term3",trialSealed:false,AlarmArmed:false} &&
            LockSkillRules.IsLocked(box) && LockSkillRules.Type(box)==LockSkillRules.Electronic;
        private readonly bool information;
        private FactoryPanel(ContainerState target,int difficulty):this(target.id,target.level,
            ((InventorySource)target).Bounds,PanelKind.Data,difficulty,LockSkillRules.MasterRank(target))=>information=true;
        public static FactoryPanel Information(ContainerState target)=>new FactoryPanel(target,target.lockLevel);
        public static FactoryPanel AttachedTo(WorldState world,string level,string id)
        {
            var door=world.doors.Find(d=>d.id==id && d.level==level && d.alarmLevel>0 && d.CanInteract && !d.open);
            if(door!=null) return new FactoryPanel(door);
            var box=world.containers.Find(b=>b.id==id && b.level==level && b.AlarmArmed);
            return box==null?null:new FactoryPanel(box);
        }
        public void ClearProtection(WorldState world)
        {
            if(door!=null)
            {
                door.alarmLevel=0;
                door.revision++;
                WorldChanges.Mark(world,door);
            }
            if(box!=null)
            {
                box.mineLevel=0;
                WorldChanges.Mark(world,box);
            }
        }
        public FactoryPanel(string id,string level,Rect area,PanelKind kind,int? difficulty=null,int masterRank=0,int? attempts=null,string requiredHazard=null,int alarmLevel=0,string liftNumber=null)
        {
            LiftNumber=liftNumber;this.id=id;this.level=level;this.area=area;this.kind=kind;
            this.difficulty=difficulty??(kind==PanelKind.Robots?3:2);
            if(alarmLevel>0) Alarm=new FactoryPanel(this,alarmLevel);
            this.masterRank=masterRank;this.attempts=attempts;this.requiredHazard=requiredHazard;
        }

        public static bool Expert(ActorState actor)=>actor.progression!=null &&
            actor.progression.perks.TryGetValue("security",out int rank) && rank>0;

        internal bool NeedsQuickTool(CharacterProgression progress)=>kind!=PanelKind.Lift && RequiresHold &&
            LockTools.NeedsQuickTool(LockSkillRules.Electronic,difficulty,masterRank,progress);
        public bool RequiresHold=>kind is PanelKind.Lift or PanelKind.Cell or PanelKind.Robots or PanelKind.Locks or PanelKind.Data;
        public double HoldSeconds(ActorState actor)=>!RequiresHold?0:
            LockSkillRules.AttemptRating(LockSkillRules.Electronic,actor.progression)>difficulty ? .6 : 1;
        public bool AcceptsDuration(ActorState actor,double seconds)=>
            double.IsFinite(seconds) && seconds>=HoldSeconds(actor);

        public bool Available(WorldState world,ActorState actor,RoomLayout room)
        {
            if(actor.level!=level || actor.down || actor.health<=0 || room==null) return false;
            // An already completed terminal in an older save must never re-arm.
            if(protectedTerminal!=null && world.factoryPanels.TryGetValue(protectedTerminal,out var terminal) && terminal.resolved) return false;
            if(Alarm!=null && !(world.factoryPanels.TryGetValue(Alarm.id,out var guard) && guard.resolved) &&
                !(world.factoryPanels.TryGetValue(id,out var prior) && prior.resolved)) return false;
            if(door!=null)
            {
                if(door.alarmLevel<=0 || !door.CanInteract || door.open || door.DistanceTo(actor.Position)>2) return false;
            }
            else if(box!=null)
            {
                if(!box.AlarmArmed || (actor.Position-box.Position).sqrMagnitude>4f) return false;
            }
            else if((actor.BodyPosition-area.center).sqrMagnitude>4f) return false;
            if(kind==PanelKind.Lift && LiftAccess.Granted(world,actor,id))return false;
            if(!information && world.factoryPanels.TryGetValue(id,out var state) && state.resolved &&
                !(kind==PanelKind.Robots && !state.allied && Expert(actor))) return false;
            if(kind==PanelKind.Alarm && world.factorySignals.Exists(s=>s.id==id) ||
                kind==PanelKind.Cell && world.contentPatches.Contains(id)) return false;
            if(requiredHazard!=null && !world.hazards.Exists(h=>h.id==requiredHazard && h.level==level))return false;
            var start=actor.BodyPosition+Vector2.up*.55f;
            var end=area.center;
            if(door!=null)
            {
                var bounds=door.Bounds;
                end=new Vector2(Mathf.Clamp(start.x,bounds.xMin,bounds.xMax),Mathf.Clamp(start.y,bounds.yMin,bounds.yMax));
                end=Vector2.MoveTowards(end,start,.02f);
            }
            return RoomVisibility.Clear(room,start,end);
        }

        public enum Result { Success, Retry, Triggered, Locked }
        public Result Attempt(PanelState state,ActorState actor,System.Random rolls,bool usedTool=false)
        {
            if(kind==PanelKind.TrialHelp || kind==PanelKind.Lift && (state.resolved || usedTool ||
                !LiftAccess.CanHack(actor,level)))return Result.Locked;
            if(kind==PanelKind.Alarm)
            {
                int gap=(door?.alarmLevel??box?.mineLevel??(protectedTerminal!=null?difficulty:1))-(1+Content.ProgressionCatalog.Original.SkillRank(actor.progression,"sneak"));
                var outcome=Disarm(gap,rolls);
                if(outcome==Result.Triggered && Attached) state.resolved=true;
                if(outcome!=Result.Success) return outcome;
            }
            else if(kind!=PanelKind.Trigger && !state.resolved && !usedTool)
            {
                if(state.remaining==0) return Result.Locked;
                double chance=LockSkillRules.SuccessChance(LockSkillRules.Electronic,difficulty,masterRank,actor.progression);
                if(rolls.NextDouble()>=chance)
                {
                    state.remaining=LockSkillRules.RemainingAfterHackFailure(actor.progression,state.remaining??attempts);
                    return Result.Retry;
                }
            }
            state.resolved=true;
            state.allied=kind==PanelKind.Robots && Expert(actor);
            return Result.Success;
        }
        public static Result Disarm(int gap,System.Random rolls)
        {
            if(gap>0 && rolls.NextDouble()<(gap+1)*.15) return Result.Triggered;
            return rolls.NextDouble()<(gap+2)*.2?Result.Retry:Result.Success;
        }
    }
}
