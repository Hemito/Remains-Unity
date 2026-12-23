using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Gameplay
{
    // Asset/type resolution runs on world changes, not while holding E.
    public sealed class MechanismInteraction : IDisposable
    {
        private readonly CoopSession session;
        private readonly ButtonRepairProgress repair;
        private readonly Dictionary<string,MechanismButtonDefinition> types=new(StringComparer.Ordinal);
        private string repairingButton;
        private InteractionAttempt repairContext;
        public double ProgressFor(InteractionTarget target)
        {
            if(target.kind is InteractionKind.Panel or InteractionKind.Exit or InteractionKind.Door)return terminal.ProgressFor(target.id);
            return target.kind==InteractionKind.Mechanism && target.id==repairingButton &&
                repairContext.Current(session.World,session.LocalActor)?repair.Progress:0;
        }
        private readonly TerminalHold terminal=new();
        private WorldState boundWorld;
        private string boundLevel;
        public IReadOnlyList<MechanismInteractionPoint> Points {get;private set;}=Array.Empty<MechanismInteractionPoint>();
        public double Progress=>session.Mechanisms.Pending?1:repair.Active?repair.Progress:terminal.Progress;
        public bool Repairing=>repair.Active;
        public bool Pending=>session.Mechanisms.Pending;
        public MechanismInteraction(CoopSession session)
        {this.session=session;repair=new ButtonRepairProgress(session.Rules.ButtonRepair);session.Changed+=Reconcile;Reconcile();}
        private void Reconcile()
        {
            var world=session.World;
            if(ReferenceEquals(world,boundWorld) && boundLevel==session.LocalActor?.level && !session.LastChange.Any(WorldChangeKind.Skeleton)) return;
            boundWorld=world;boundLevel=session.LocalActor?.level;
            if(world==null) {Points=Array.Empty<MechanismInteractionPoint>();Cancel(Remains.Content.GameLocalization.UiText("source.MechanismInteraction.2267e70446be075f", "Ремонт отменён: сессия завершена.", "RemainsUnity/Assets/Remains/Gameplay/MechanismInteraction.cs"));return;}
            var points=new List<MechanismInteractionPoint>();
            foreach(var button in world.mechanismButtons)
            {
                if(button.level!=boundLevel || button.removed || button.IsArea || button.trial?.manual==false) continue; // Selection rechecks Spent, including temporary lockout.
                string artwork=MechanismCatalogAsset.ArtworkId(button);
                if(!types.TryGetValue(artwork,out var type))
                    types.Add(artwork,type=MechanismCatalogAsset.Load().Button(artwork).CreateDefinition());
                points.Add(new MechanismInteractionPoint(button,button.trial?.action=="generator"?
                    new Rect(button.x-3*button.trial.size,button.y,6*button.trial.size,4*button.trial.size):
                    new Rect(button.x+type.graphicOffsetX,button.y+type.graphicOffsetY,
                    type.graphicWidth,type.graphicHeight),type.interactionRadius,button.trial?.motion==null?null:ReadClock));
            }
            if(session.LocalActor is {} local && FactoryContentSources.Security(world,local.level) is {} layout)
                    foreach(var panel in layout.Panels) points.Add(new MechanismInteractionPoint(panel));
            if(boundLevel=="hub" && world.campaign!=null)
                foreach(var panel in CampResidents.Load(world).Panels)points.Add(new MechanismInteractionPoint(panel));
            Points=points.ToArray();
        }
        private double? ReadClock(string level)=>session.LevelTime.HasLocal(level)?session.LevelTime.ReadLocal(level):null;
        public void Step(InteractionTarget target,bool pressed,bool held,bool allowed,double simulationDelta)
        {
            var actor=session.LocalActor;
            if(allowed && actor!=null && !repair.Active && !Pending && (target.kind is InteractionKind.Exit or InteractionKind.Door) && target.holdSeconds>0)
            {
                var door=target.kind==InteractionKind.Door?session.World.FindDoor(target.id):null;
                if(target.kind==InteractionKind.Door && (door==null || session.Doors.Pending))
                {terminal.Cancel();return;}
                if(terminal.Step(session.World,actor,target.id,door?.revision??0,target.holdSeconds,pressed,held,session.Pause.IsPaused(actor.level),
                    simulationDelta,out double duration))
                {
                    if(door!=null)session.Doors.Request(target.id,!door.open,duration);
                    else session.Travel.RequestVia(target.id,duration);
                }
                return;
            }
            if(allowed && actor!=null && !repair.Active && !Pending && target.kind==InteractionKind.Panel)
            {
                var world=session.World;
                var panel=target.panel ?? throw new InvalidOperationException($"Не передана выбранная панель {target.id}, уровень {actor.level}.");
                bool frozen=session.Pause.IsPaused(actor.level);
                if(panel.Mechanical && panel.RequiresHold && !LockSkillRules.HasTool(actor,panel.LockKind))
                {
                    terminal.Cancel();
                    if(pressed && !frozen)session.ShowNotice(LockSkillRules.ToolNotice());
                    return;
                }
                if(panel.kind==PanelKind.Lift && !LiftAccess.CanHack(actor,panel.level))
                {
                    terminal.Cancel();
                    return;
                }
                if(panel.RequiresHold)
                {
                    world.factoryPanels.TryGetValue(target.id,out var state);
                    int attempt=target.terminalBox!=null?target.terminalBox.lockAttempts??0:state?.attempts??0;
                    if(terminal.Step(world,actor,panel,attempt,pressed,held,frozen,simulationDelta,out double seconds))
                    {
                        if(target.terminalBox!=null)session.RequestContainerUnlock(target.terminalBox,seconds);
                        else session.RequestPanel(target.id,seconds);
                    }
                }
                else
                {
                    terminal.Cancel();
                    if(pressed && !frozen)session.RequestPanel(target.id,0);
                }
                return;
            }
            terminal.Cancel();
            if(!allowed || actor==null || target.kind!=InteractionKind.Mechanism ||
                repair.Active && (target.id!=repairingButton || !repairContext.Current(session.World,actor)))
            {Cancel(Remains.Content.GameLocalization.UiText("source.MechanismInteraction.46768d3ab91dfd5b", "Ремонт отменён: цель или доступ к взаимодействию изменились.", "RemainsUnity/Assets/Remains/Gameplay/MechanismInteraction.cs"));return;}
            var button=session.World.mechanismButtons.Find(b=>b.id==target.id);
            if(button==null || button.removed) {Cancel(Remains.Content.GameLocalization.UiText("source.MechanismInteraction.4c8cd0d4507a6084", "Ремонт отменён: кнопка больше недоступна.", "RemainsUnity/Assets/Remains/Gameplay/MechanismInteraction.cs"));return;}
            bool paused=session.Pause.IsPaused(button.level);
            if(pressed && !repair.Active && !Pending && !paused)
            {
                if(button.repairState==MechanismRepairStates.Ready) session.Mechanisms.RequestActivation(button.id);
                else
                {
                    var type=types[button.definition];
                    var result=repair.Begin("mechanism:"+Guid.NewGuid().ToString("N"),actor,button,button.RepairDuration(type.repairDurationSeconds),type.interactionRadius);
                    if(result.Outcome==ButtonRepairOutcome.Rejected) session.ShowNotice(result.Reason);
                    else {repairingButton=button.id;repairContext=new InteractionAttempt(session.World,actor,0,0);}
                }
            }
            if(!repair.Active) return;
            var progress=repair.Step(actor,button,held,paused,simulationDelta);
            if(progress.Outcome==ButtonRepairOutcome.Completed)
            {repairingButton=null;session.Mechanisms.RequestRepair(progress.Candidate,progress.ElapsedSeconds);}
            else if(progress.Outcome==ButtonRepairOutcome.Cancelled) {repairingButton=null;session.ShowNotice(progress.Reason);}
        }
        private void Cancel(string reason)
        {terminal.Cancel();if(repair.Active) {repair.Cancel(reason);session.ShowNotice(reason);}repairingButton=null;}
        public void Dispose() {session.Changed-=Reconcile;}
    }
}
