using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    public sealed partial class FactorySecurity
    {
        private readonly Dictionary<string,FactoryPanel> panels=new();
        private readonly Dictionary<string,FactoryRoomPlacement> terminals=new();
        private readonly Dictionary<string,FactoryRoomPlacement> linked=new();
        public IEnumerable<FactoryPanel> Panels=>panels.Values;
        public FactoryPanel Panel(string id)=>id!=null && panels.TryGetValue(id,out var panel)?panel:null;
        public static bool Disabled(WorldState world,string id)=>world.factoryPanels.TryGetValue(id,out var state) && state.resolved;

        public FactoryPanel.Result AttemptPanel(WorldState world,FactoryPanel panel,PanelState state,ActorState actor,System.Random rolls,bool usedTool=false)
        {
            var result=panel.Attempt(state,actor,rolls,usedTool);
            if(result==FactoryPanel.Result.Locked) return result;
            state.attempts++;
            world.factoryPanels[panel.id]=state;
            if(panel.Attached && (result is FactoryPanel.Result.Triggered or FactoryPanel.Result.Success))
            {
                panel.ClearProtection(world);
                if(result==FactoryPanel.Result.Triggered) ReleaseRobots(world,panel.area.center);
            }
            else if(panel.kind==PanelKind.Cell && result==FactoryPanel.Result.Retry && state.remaining==0)
                ReleaseRobots(world,panel.area.center);
            return result;
        }

        private void IndexPanels(FactoryLevelRoot root)
        {
            float cell=(float)grid.Level.Cell;
            foreach(var item in root.Objects)
            {
                var type=item.Source.Type;
                if(type=="remains:obj:termh" && root.Prepared.Trial!=null)
                {
                    var helpArea=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,helpArea,PanelKind.TrialHelp));
                    continue;
                }
                if(type=="remains:obj:detonator" && root.Prepared.Trial!=null)
                {
                    IndexCollapse(root,item,cell);
                    continue;
                }
                if(type=="remains:obj:knop4" && terrain?.IsSwitch(item.Source.Id)==true)
                {
                    var bounds=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    // Original knop4 uses an electronic lock with difficulty 2.
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,bounds,PanelKind.Data,2));
                    terrainButtons.Add(item.Id,item.Source.Id);
                    continue;
                }
                if(root.Prepared.Trial==null && OpensFields(item,out _))
                {
                    IndexDataTerminal(root,item,cell);
                    continue;
                }
                if(root.Prepared.Trial?.id=="data" && (type is "remains:obj:term" or "remains:obj:term2" or "remains:obj:term3") &&
                    (item.Source.Params.ContainsKey("allact") || item.Source.Items.Count>0))
                {
                    IndexDataTerminal(root,item,cell);
                    continue;
                }
                if(type is "remains:obj:term1" or "remains:obj:term2")
                {
                    IndexTerminalPanel(item,cell,type=="remains:obj:term1"?PanelKind.Robots:PanelKind.Locks);
                    terminals.Add(item.Id,item.Room);
                }
                else if((type=="remains:obj:safe" && item.Source.Params.TryGetValue("hack",out var hack) && hack=="1") ||
                    type is "remains:obj:wallsafe" or "remains:obj:door2" or "remains:obj:door3" or
                    "remains:obj:door4" or "remains:obj:stdoor" or "remains:obj:basedoor" or
                    "remains:obj:encldoor" or "remains:obj:enclpole") linked.Add(item.Id,item.Room);
            }
        }

        public void Unlock(WorldState world,string id)
        {
            var room=terminals[id];
            foreach(var door in world.doors)
                if(door.level==level && (door.Locked || door.alarmLevel>0) && !door.Destroyed && linked.TryGetValue(door.id,out var owner) && owner==room)
                {
                    if(door.Locked) door.skillLock.unlocked=true;
                    door.alarmLevel=0;
                    door.revision++;
                    WorldChanges.Mark(world,door);
                }
            foreach(var box in world.containers)
                if(box.level==level && (box.lockLevel>0 || box.mineLevel>0) && linked.TryGetValue(box.id,out var placement) && placement==room)
                {
                    box.lockLevel=0;box.mineLevel=0;
                    WorldChanges.Mark(world,box);
                }
        }

        public bool InRoom(string id,Vector2 position)
        {
            float cell=(float)grid.Level.Cell;
            int x=Mathf.FloorToInt(position.x/cell),row=grid.Level.Height-1-Mathf.FloorToInt(position.y/cell);
            return x>=0 && row>=0 && x<grid.Level.Width && row<grid.Level.Height && grid.Owner(x,row)==terminals[id];
        }

        public void Control(WorldState world,string id,bool allied,System.Action<ActorState> reward)
        {
            foreach(var actor in world.actors)
            {
                if(actor.player || actor.level!=level || actor.down || actor.health<=0 ||
                    actor.turretControl==TurretControl.Allied || !InRoom(id,actor.Position) ||
                    !NpcCreatureBehaviours.Fixed(ActorTypes.Get(actor.actorType).behavior)) continue;
                if(allied) reward(actor);
                actor.turretControl=allied?TurretControl.Allied:TurretControl.Offline;
                actor.target=null;
                actor.perception=new NpcPerceptionMemory();
                actor.creature=null;
                if(actor.attackBusy) NpcAttackRules.Cancel(actor);
                actor.lifecycleSequence++;
                actor.revision++;
                WorldChanges.Mark(world,actor);
            }
        }
    }
}
