using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    public sealed partial class FactorySecurity
    {
        private readonly Dictionary<string,double> doorHolds=new();
        public double DoorHold(string id)=>doorHolds.TryGetValue(id,out var seconds)?seconds:0;
        internal static bool TimedDoor(string type)=>type.StartsWith("remains:obj:door",System.StringComparison.Ordinal) ||
            type.StartsWith("remains:obj:hatch",System.StringComparison.Ordinal);
        private readonly Dictionary<string,FactoryPanel> panels=new();
        private readonly Dictionary<string,FactoryRoomPlacement> terminals=new();
        private readonly Dictionary<FactoryRoomPlacement,List<FactoryPlacedObject>> linked=new();
        private readonly Dictionary<string,string> unlockGroups=new();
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
                if(root.Checkpoints.TryGetValue(item,out var station) && station.checkpointLock is {} gate)
                {
                    panels.Add(gate.id,gate);
                    continue;
                }
                if(root.Prepared.Trial!=null && TimedDoor(type) && item.Source.Params.ContainsKey("time"))
                    doorHolds.Add(item.Id,CampaignInteraction.Duration(item));
                if(root.Prepared.Trial?.id==AwaySafe.Trial && item.Source.Id==AwaySafe.Source)
                {
                    var face=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,face,PanelKind.RetreatingSafe,0));
                    continue;
                }
                if(type=="remains:obj:dsph")
                {
                    var sphere=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,sphere,PanelKind.DarkSphere,0));
                    continue;
                }
                if(level==CampaignCaptives.Level && type=="remains:obj:captive")
                {
                    var args=item.Source.Params;
                    if(!args.TryGetValue("qid",out var task) || task!="capt_raiders" ||
                        !args.TryGetValue("key",out var key) || key!="key_raiders")
                        throw new System.FormatException("Неизвестный пленник "+item.Id);
                    int difficulty=1;
                    if(args.TryGetValue("lock",out var value))
                    {
                        var random=new FactoryContainerLoot.Stream(grid.Layout.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+item.Id+"|key-v1");
                        difficulty=LockSkillRules.RolledDifficulty(int.Parse(value,System.Globalization.CultureInfo.InvariantCulture),
                            LockSkillRules.Mechanical,root.Prepared.Difficulty(item.Room.Cell.Floor),random.Next());
                    }
                    var area=new Rect(item.Position.x-.6f,item.Position.y,1.2f,1.5f);
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,area,PanelKind.Captive,difficulty));
                    continue;
                }
                if(level=="surf" && item.Id==root.Rescue.Id)
                {
                    panels.Add(item.Id,FactoryPanel.ForConversation(item.Id,level,root.Rescue.Contact,"calam"));
                    continue;
                }
                if(type is "remains:obj:npc" or "remains:obj:vendor" &&
                    item.Source.Params.TryGetValue("npc",out string npc) &&
                    (CampaignFinal.SurfaceContact(level,npc)!=null || PiConversations.Dialogue(level,npc)!=null || level==CampRooms.Bar && CampRooms.Contact(npc) || level=="src" && npc is "steel" or "vendor_sr" || level=="covert" && npc is "patient" or "velvet" or CraftingStation.Zambezi or ZebraEncounter.Guide or ObserverDeparture.Npc))
                {
                    var area=new Rect(item.Position.x-cell,item.Position.y,cell*2,cell*2);
                    panels.Add(item.Id,FactoryPanel.ForConversation(item.Id,level,area,npc));
                    continue;
                }
                if(WorldFactories.BaseRegion(level)=="bunker" && type=="remains:obj:term" && BunkerEncounter.Terminal(root,item,cell) is {} terminalPanel)
                {
                    panels.Add(item.Id,terminalPanel);
                    continue;
                }
                if(level=="core" && type=="remains:obj:term" && item.Source.Id==CampaignInteraction.CoreTerminal)
                {
                    var screen=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    panels.Add(item.Id,CampaignInteraction.CoreReport(root,item,screen));
                    continue;
                }
                if(type is "remains:obj:term" or "remains:obj:brspr" && item.Source.Params.TryGetValue("scr",out string script))
                {
                    var screen=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    if(FactoryPanel.ForConversation(item.Id,level,screen,script,script=="brspr"?CampaignInteraction.Duration(item):0) is { } terminal)
                    {
                        panels.Add(item.Id,terminal);
                        continue;
                    }
                }
                if(type=="remains:obj:camp" && root.Prepared.Trial?.id=="camp")
                {
                    CampaignInteraction.CampScript(item,false);
                    panels.Add(item.Id,FactoryPanel.ForCampInspection(item.Id,level,CampaignAreas.AreaBounds(item),CampaignInteraction.Duration(item)));
                    continue;
                }
                if(type=="remains:obj:termh" && root.Prepared.Trial!=null)
                {
                    var helpArea=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,helpArea,PanelKind.TrialHelp));
                    continue;
                }
                if(item==root.Explosives?.Button)
                {
                    tunnelCharge=root.Explosives.Charge.Id;
                    RegisterSwitch(item,cell,tunnelCharge);
                    continue;
                }
                if(type=="remains:obj:detonator" && root.Prepared.Trial!=null)
                {
                    IndexCollapse(root,item,cell);
                    continue;
                }
                if(FactoryMechanismAdapter.Control(item) is FactoryMechanismAdapter.LocalControl.PlateCode or FactoryMechanismAdapter.LocalControl.DoorCode)
                {
                    var random=new FactoryContainerLoot.Stream(grid.Layout.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+item.Id+"|plate-lock-v1");
                    int difficulty=System.Math.Min(24,LockSkillRules.RolledDifficulty(2,LockSkillRules.Electronic,
                        root.Prepared.Difficulty(item.Room.Cell.Floor),random.Next()));
                    if(FactoryContainerLoot.CanRaiseLock(level) && random.Next()<.2)difficulty+=2+(int)(random.Next()*2);
                    var bounds=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,bounds,PanelKind.Data,difficulty,
                        CampaignBarriers.MechanicalRank(difficulty,random)));
                    codedButtons.Add(item.Id);
                    continue;
                }
                if(EnclaveFieldControl.Code(item))
                {
                    var bounds=new Rect(item.Position.x-cell*.5f,item.Position.y,cell,cell);
                    panels.Add(item.Id,new FactoryPanel(item.Id,level,bounds,PanelKind.Data,2));
                    codedButtons.Add(item.Id);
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
                if(root.Prepared.Trial==null && (OpensFields(item,out _) || DirectFieldTerminal(item)) || IsHydroponicsTerminal(root,item))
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
                    if(CampaignBarriers.UnlockTerminal(item))unlockGroups.Add(item.Id,item.Source.Params["allid"]);
                }
                else if((type=="remains:obj:safe" && item.Source.Params.TryGetValue("hack",out var hack) && hack=="1") ||
                    type is "remains:obj:wallsafe" or "remains:obj:door2" or "remains:obj:door3" or
                    "remains:obj:door4" or "remains:obj:stdoor" or "remains:obj:basedoor" or
                    "remains:obj:encldoor" or "remains:obj:enclpole")
                {
                    if(!linked.TryGetValue(item.Room,out var targets))
                        linked.Add(item.Room,targets=new List<FactoryPlacedObject>());
                    targets.Add(item);
                }
            }
        }

        public void Unlock(WorldState world,string id)
        {
            var room=terminals[id];
            bool grouped=unlockGroups.TryGetValue(id,out var group);
            if(!linked.TryGetValue(room,out var targets))return;
            foreach(var target in targets)
            {
                var parameters=target.Source.Params;
                if(grouped && (!parameters.TryGetValue("allid",out var value) || value!=group))continue;
                if(target.Source.Type is "remains:obj:safe" or "remains:obj:wallsafe")
                {
                    var box=world.FindContainer(target.Id);
                    if(box==null || box.level!=level || box.lockLevel<=0 && box.mineLevel<=0)continue;
                    box.lockLevel=0;box.mineLevel=0;
                    WorldChanges.Mark(world,box);
                    continue;
                }
                var door=world.FindDoor(target.Id);
                if(door==null || door.level!=level || door.Destroyed)continue;
                if(!grouped && world.trials?.ContainsKey(level)==true)
                {
                    if(parameters.TryGetValue("hack",out var enabled) && enabled=="0")continue;
                    if(TrialDoorRules.SignalOnly(target.Source) && TrialDoorRules.Hackable(target.Source))
                        TrialSwitch.Unlock(world,door);
                }
                if(!grouped && door.definition=="door4")
                {
                    if(!door.CanInteract || parameters.TryGetValue("hack",out var hack) && hack!="1")continue;
                    // hack_lock runs the field action even if the player already opened it.
                    TrialSwitch.SetOpen(world,door,!door.open,0);
                }
                if(!door.Locked && door.alarmLevel==0)continue;
                DoorOperations.ReleaseLock(door,false);
                door.alarmLevel=0;
                door.revision++;
                WorldChanges.Mark(world,door);
            }
        }

        public bool InRoom(string id,Vector2 position)
        {
            float cell=(float)grid.Level.Cell;
            int x=Mathf.FloorToInt(position.x/cell),row=grid.Level.Height-1-Mathf.FloorToInt(position.y/cell);
            return x>=0 && row>=0 && x<grid.Level.Width && row<grid.Level.Height && grid.Owner(x,row)==terminals[id];
        }

        internal static void SetTurretControl(WorldState world,ActorState actor,bool allied)
        {
            actor.turretControl=allied?TurretControl.Allied:TurretControl.Offline;
            actor.target=null;
            actor.perception=new NpcPerceptionMemory();
            actor.creature=null;
            if(actor.attackBusy) NpcAttackRules.Cancel(actor);
            actor.lifecycleSequence++;
            actor.revision++;
            WorldChanges.Mark(world,actor);
            if(!allied && NpcCreatureBehaviours.BossTurret(actor))
            {
                actor.weaponAngle=-90;
                actor.pose="down";
                actor.poseTime=0;
            }
        }

        public void Control(WorldState world,string id,bool allied,System.Action<ActorState> reward)
        {
            foreach(var actor in world.actors)
            {
                if(actor.player || actor.level!=level || actor.down || actor.health<=0 ||
                    actor.turretControl==TurretControl.Allied || !InRoom(id,actor.Position) ||
                    !NpcCreatureBehaviours.Fixed(ActorTypes.Get(actor.actorType).behavior)) continue;
                if(allied) reward(actor);
                SetTurretControl(world,actor,allied);
            }
        }
    }
}
