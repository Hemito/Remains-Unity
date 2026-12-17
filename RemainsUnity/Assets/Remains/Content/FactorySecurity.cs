using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // One immutable selection from the same random stream as the other factory encounters.
    public sealed partial class FactorySecurity
    {
        public sealed class Device
        {
            public string id;
            public int roomIndex;
            public Vector2 position;
            public NpcLayout robots;
            public bool IsCell=>robots!=null;
            public Rect area;
        }
        private readonly FactoryGrid grid;
        private readonly TrialTerrain terrain;
        public static void Signal(WorldState world,FactorySignal signal)
        {
            FactoryContentSources.Security(world,signal.level)?.terrain?.Apply(world,signal);
            world.factorySignals.Add(signal);
        }
        private readonly string level;
        private readonly Dictionary<FactoryRoomPlacement,List<Device>> rooms=new();
        private readonly List<Device> devices=new();
        public IReadOnlyList<Device> Devices=>devices;
        public static bool IsDevice(FactoryRandomEncounters.Encounter entry)
            =>entry.Hidden && entry.Unit is "alarm" or "robocell";

        public FactorySecurity(FactoryLevelRoot root,IReadOnlyList<FactoryRandomEncounters.Encounter> plan)
        {
            terrain=root.Prepared.Terrain;grid=root.Prepared.Grid;level=root.Prepared.Level;
            IndexPanels(root);
            foreach(var lift in root.Lifts)
                panels.Add(lift.id,new FactoryPanel(lift.id,level,lift.Bounds,PanelKind.Lift,LiftAccess.Difficulty(level),LiftAccess.Rank(level),liftNumber:LiftAccess.Number(level,lift.liftBand)));
            if(root.Prepared.Trial?.id=="generator")IndexGenerator(root);
            foreach(var entry in plan)
                if(IsDevice(entry)) Register(root,entry);
            foreach(var point in root.Objects)
            {
                if(point.Source.Type!="remains:obj:robocell" || point.Source.Params.ContainsKey("off")) continue;
                Register(root,new FactoryRandomEncounters.Encounter {Point=point,Unit="robocell",
                    Danger=FactoryEnemyScaling.Difficulty(level,point.Room.Cell.Floor)});
                root.HideObjectArtwork(point);
            }
        }

        private void Register(FactoryLevelRoot root,FactoryRandomEncounters.Encounter entry)
        {
            var point=entry.Point;
            // Location.createObj uses the left cell of enl2 even in mirrored rooms.
            var source=root.Catalog.Definitions.Require(point.Source.Type,point.Id);
            var shape=root.Catalog.Definitions.Require("remains:obj:"+entry.Unit,point.Id);
            float cell=(float)grid.Level.Cell;
            float width=shape.ObjectSize*cell;
            var position=point.Position+Vector2.right*((shape.ObjectSize-source.ObjectSize)*cell*.5f);
            var device=new Device {id=point.Id+":"+entry.Unit,position=position,
                area=new Rect(position.x-width*.5f,position.y,width,shape.ObjectWidth*cell),
                roomIndex=point.Room.Cell.X*grid.Layout.Depth+point.Room.Cell.Y};
            if(entry.Unit=="robocell") device.robots=Robot(entry,device);
            if(!rooms.TryGetValue(point.Room,out var group)) rooms.Add(point.Room,group=new List<Device>());
            group.Add(device);
            devices.Add(device);
            panels.Add(device.id,new FactoryPanel(device.id,level,device.area,device.IsCell?PanelKind.Cell:PanelKind.Alarm));
        }

        private NpcLayout Robot(FactoryRandomEncounters.Encounter entry,Device device)
        {
            var catalog=CreatureCatalog.Load();
            if(!catalog.TryObject("robot",out var rule))
                throw new InvalidOperationException("Нет определения робота для ячейки "+device.id);
            int hash=0;
            foreach(char c in device.id) hash=unchecked(hash*31+c);
            var spawn=catalog.Require(catalog.ChooseStableVariant(rule,entry.Danger,hash));
            var actor=spawn.spawn.Create(new TrainingPlacement {id=entry.LocalId+":robot",type=spawn.actorType,
                x=device.position.x,y=device.position.y,facing=(hash&1)==0?1:-1},level);
            var layout=new NpcLayout {patch=device.id,level=level,actors=new[]{actor}};
            var table=spawn.spawn.ReadInventory();
            if(table!=null) layout.loot=new[]{new NpcLootBinding {actor=actor.id,table=table}};
            return layout;
        }

        public static bool Alerted(ActorState npc)=>npc.perception.securityAlert || npc.attackBusy || ActorHoldRules.Active(npc);

        public bool Observe(WorldState world,ActorState npc,string behavior,double now)
        {
            if(npc.level!=level || npc.player || npc.down || npc.health<=0 || rooms.Count==0) return false;
            bool raider=behavior==NpcCreatureBehaviours.Raider;
            if(!raider && behavior!=NpcCreatureBehaviours.Robobrain) return false;
            if(!Alerted(npc) || raider && !npc.perception.securityAlert && !npc.attackBusy) return false;
            float cell=(float)grid.Level.Cell;
            int x=Mathf.FloorToInt(npc.x/cell),row=grid.Level.Height-1-Mathf.FloorToInt(npc.y/cell);
            if(x<0 || row<0 || x>=grid.Level.Width || row>=grid.Level.Height ||
                !rooms.TryGetValue(grid.Owner(x,row),out var group)) return false;
            bool changed=false;
            foreach(var device in group)
            {
                if(device.IsCell==raider || Disabled(world,device.id)) continue;
                if(raider)
                {
                    if(!device.area.Overlaps(InventorySource.BodyBounds(npc)) ||
                        world.factorySignals.Exists(s=>s.id==device.id)) continue;
                    Signal(world,new FactorySignal {id=device.id,level=level,
                        x=device.position.x,y=device.position.y,started=now});
                    changed=true;
                }
                else changed|=Release(world,device);
            }
            return changed;
        }

        public bool ReleaseRobots(WorldState world,Vector2 point)
        {
            float cell=(float)grid.Level.Cell;
            int x=Mathf.FloorToInt(point.x/cell),row=grid.Level.Height-1-Mathf.FloorToInt(point.y/cell);
            if(x<0 || row<0 || x>=grid.Level.Width || row>=grid.Level.Height ||
                !rooms.TryGetValue(grid.Owner(x,row),out var group)) return false;
            bool changed=false;
            foreach(var device in group)
                if(device.IsCell && !Disabled(world,device.id)) changed|=Release(world,device);
            return changed;
        }

        private bool Release(WorldState world,Device device)
        {
            if(!NpcContentInstaller.NeedsInstall(world,device.robots)) return false;
            var template=device.robots.actors[0];
            var scale=FactoryEnemyScaling.Roll(world.seed,template.id,
                FactoryEnemyScaling.PlacementFloor(template.id,level),FactoryEnemyScaling.Unit,template.health);
            if(!NpcContentInstaller.Apply(world,device.robots)) return false;
            var actor=world.Find(template.id);
            actor.factoryEnemy=scale;actor.health=scale.maxHealth;
            actor.revision++;
            WorldChanges.Mark(world,actor);
            return true;
        }
    }
}
