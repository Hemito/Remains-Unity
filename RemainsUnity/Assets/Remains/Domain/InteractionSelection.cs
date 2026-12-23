using System;
using UnityEngine;

namespace Remains.Domain
{
    public enum InteractionKind { None, Revival, Container, Door, Map, Exit, Pickup, Mechanism, Mine, Hazard, Bed, Panel, Craft }
    public readonly struct InteractionTarget
    {
        public readonly InteractionKind kind;
        public readonly string id;
        public readonly Rect bounds;
        public readonly CraftingStation station;
        public readonly ContainerState terminalBox;
        public readonly FactoryPanel panel;
        public readonly double holdSeconds;
        public InteractionTarget(CraftingStation point)
        {holdSeconds=0;panel=null;terminalBox=null;kind=InteractionKind.Craft;station=point;id=point.id;bounds=point.Bounds;}
        public InteractionTarget(InteractionKind kind,string id) :this(kind,id,default) { }
        public InteractionTarget(InteractionKind kind,string id,Rect bounds,ContainerState terminalBox=null,FactoryPanel panel=null,double holdSeconds=0) {this.holdSeconds=holdSeconds;this.panel=panel;this.terminalBox=terminalBox;this.kind=kind;this.id=id;this.bounds=bounds;station=null;}
    }
    public static class InteractionSelection
    {
        // Pointerless compatibility for tools/mods. Live input uses the cursor overload exclusively.
        public static InteractionTarget Select(WorldState world,ActorState actor,GameplayRuleSet rules,
            System.Collections.Generic.IReadOnlyList<TravelPoint> travelPoints=null,RoomLayout room=null)
        {
            if(world==null || actor==null || actor.down || !actor.connected) return default;
            // Holding E must not open a window or door when an ally can be revived.
            foreach(var other in world.actors)
                if(HealingRules.CanRevive(actor,other,room)) return new(InteractionKind.Revival,other.id);
            var nearest=ContainerAccess.Nearest(world,actor,rules.Loot,rules.Deposit);
            var result=nearest==null?default:new InteractionTarget(InteractionKind.Container,nearest.id);
            float distance=nearest==null?float.PositiveInfinity:Vector2.Distance(actor.Position,nearest.Position);
            foreach(var door in world.doors)
            {
                if(!door.CanUse(actor) || rules.DoorAccess.Rejection(actor,door)!=null) continue;
                float next=door.DistanceTo(actor.Position);
                if(next>distance || next==distance && (result.kind!=InteractionKind.Door ||
                    StringComparer.Ordinal.Compare(door.id,result.id)>=0)) continue;
                distance=next;result=new(InteractionKind.Door,door.id);
            }
            if(travelPoints!=null) foreach(var point in travelPoints)
            {
                if(!point.Interactable(world,actor,room))continue;
                float next=point.Distance(actor);
                if(next>distance || next==distance && StringComparer.Ordinal.Compare(point.id,result.id)>=0) continue;
                distance=next;result=new(point.OpensMap?InteractionKind.Map:InteractionKind.Exit,point.id,point.Bounds,holdSeconds:point.holdSeconds);
            }
            return result;
        }

        public static InteractionTarget Select(WorldState world,ActorState actor,GameplayRuleSet rules,Vector2 cursor,
            System.Collections.Generic.IReadOnlyList<TravelPoint> travelPoints=null,
            System.Collections.Generic.IReadOnlyList<MechanismInteractionPoint> mechanismPoints=null,
            System.Collections.Generic.IReadOnlyList<RoomRest> beds=null,RoomLayout room=null,ContainerPointerIndex containers=null,ActorFrameIndex actors=null,DoorPointerIndex doors=null)
        {
            if(world==null || actor==null || actor.down || !actor.connected || !float.IsFinite(cursor.x) || !float.IsFinite(cursor.y)) return default;
            var candidates=actors?.AtPointer(actor.level,cursor)??world.actors;
            foreach(var other in candidates)
                if(HealingRules.CanApply(actor,other,false) && (actors!=null || InventorySource.BodyBounds(other).Contains(cursor)) && HealingRules.RevivalPathClear(room,actor,other))
                    return new(InteractionKind.Revival,other.id,InventorySource.BodyBounds(other));
            InteractionTarget selected=default;float centerDistance=float.PositiveInfinity;
            var closest=containers?.NearestPickup(world,actor.level,cursor);
            if(closest!=null)ConsiderSource(closest);
            if(selected.kind==InteractionKind.None)
            {
                foreach(var container in containers==null?world.containers:containers.Candidates(world,actor.level,cursor))
                {
                    if(container.id.StartsWith(InventorySource.BodyPrefix,StringComparison.Ordinal))
                        throw new InvalidOperationException($"ID контейнера использует префикс инвентарей тел: {container.id}.");
                    if(container.level!=actor.level || ReferenceEquals(container,closest))continue;
                    ConsiderSource(container);
                }
            }
            foreach(var other in candidates)
            {
                if(other.level!=actor.level) continue;
                ConsiderSource(InventorySource.FromBody(other));
            }
            foreach(var door in doors?.Candidates(world,actor.level,cursor)??world.doors)
                if(door.level==actor.level && door.CanUse(actor) && door.InteractionBounds.Contains(cursor) && rules.DoorAccess.Rejection(actor,door)==null)
                {
                    if(door.alarmLevel<=0 || door.open) Consider(InteractionKind.Door,door.id,door.InteractionBounds,holdSeconds:DoorRequestRules.HoldSeconds(world,door));
                    else ConsiderPanel(new FactoryPanel(door),door.InteractionBounds);
                }
            if(travelPoints!=null) foreach(var point in travelPoints)
                if(point.Bounds.Contains(cursor) && point.Interactable(world,actor,room)) Consider(point.OpensMap?InteractionKind.Map:InteractionKind.Exit,point.id,point.Bounds,holdSeconds:point.holdSeconds);
            if(mechanismPoints!=null) foreach(var point in mechanismPoints)
            {
                if(!point.TrySample(out var buttonBounds,out var elapsed) || !buttonBounds.Contains(cursor))continue;
                if(point.Panel!=null)ConsiderPanel(point.Panel.ForWorld(world),buttonBounds);
                else if(point.Button?.trial?.Locked(world,point.Button)!=true && MechanismButtonAccess.Rejection(actor,point.Button,point.Radius,elapsed)==null)
                    Consider(InteractionKind.Mechanism,point.Button.id,buttonBounds);
            }
            foreach(var mine in world.mines)
            {
                if(mine.level!=actor.level || mine.triggered) continue;
                var profile=MineRules.Profile(mine);
                if(MineRules.Bounds(mine,profile).Contains(cursor) && MineRules.DisarmRejection(mine,actor,profile,room)==null) Consider(InteractionKind.Mine,mine.id,MineRules.Bounds(mine,profile));
            }
            foreach(var hazard in world.hazards)
            {
                if(hazard.level!=actor.level) continue;
                var profile=HazardRules.Profile(hazard);
                if(HazardRules.Bounds(hazard,profile).Contains(cursor) && HazardRules.DisarmRejection(hazard,actor,profile,room)==null) Consider(InteractionKind.Hazard,hazard.id,HazardRules.Bounds(hazard,profile));
            }
            if(room?.stations!=null) foreach(var station in room.stations)
                if(station.Bounds.Contains(cursor) && station.Accessible(actor,room))
                {
                    Consider(InteractionKind.Craft,station.id,station.Bounds);
                    if(selected.kind==InteractionKind.Craft && selected.id==station.id) selected=new InteractionTarget(station);
                }
            // Beds of the actor's level (its room geometry).
            if(beds!=null) foreach(var bed in beds)
                if(BedRest.Rejection(actor,bed)==null) Consider(InteractionKind.Bed,bed.id,BedRest.Bounds(bed));
            return selected;

            void ConsiderSource(InventorySource source)
            {
                // The pointer test (required by Consider) before the access rules, which build per-source contexts.
                if(source==null || source.Part is ContainerState {trialSealed:true} || !source.Bounds.Contains(cursor)) return;
                if(source.Part is ContainerState {AlarmArmed:true} box)
                {
                    ConsiderPanel(new FactoryPanel(box),source.Bounds);
                    return;
                }
                if(source.Part is ContainerState info && FactoryPanel.InformationLock(info) && !source.LockJammed)
                {
                    if((actor.Position-info.Position).sqrMagnitude<=4)
                        ConsiderPanel(FactoryPanel.Information(info),source.Bounds,info);
                    return;
                }
                if(!ContainerAccess.Accessible(actor,source,rules.Loot,rules.Deposit) &&
                    !(source!=null && source.Body==null && (source.LockLevel>0 || source.MineLevel>0) &&
                      actor.level==source.level && Vector2.Distance(actor.Position,source.Position)<=2)) return;
                Consider(source.IsLooseItem?InteractionKind.Pickup:InteractionKind.Container,source.id,source.Bounds);
            }
            void ConsiderPanel(FactoryPanel panel,Rect bounds,ContainerState info=null)
            {
                if(panel.Available(world,actor,room)) Consider(InteractionKind.Panel,panel.id,bounds,info,panel);
            }
            void Consider(InteractionKind kind,string id,Rect bounds,ContainerState info=null,FactoryPanel panel=null,double holdSeconds=0)
            {
                // Access radius and pointer hit are independent requirements. A nearby
                // object never becomes a target while the pointer is outside its bounds.
                if(!bounds.Contains(cursor)) return;
                float center=(cursor-bounds.center).sqrMagnitude;
                if(center>centerDistance || center==centerDistance &&
                    ((int)kind>(int)selected.kind || kind==selected.kind && StringComparer.Ordinal.Compare(id,selected.id)>=0)) return;
                centerDistance=center;selected=new InteractionTarget(kind,id,bounds,info,panel,holdSeconds);
            }
        }
    }
}
