using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // One stop at the foot of each band. Regional exits keep their own doors.
    public static class FactoryLifts
    {
        public static void Place(FactoryLevelRoot root)
        {
            var level=root.Prepared.Level;
            if(!WorldFactories.IsFactoryLevel(level) && WorldFactories.BaseRegion(level)!=WorldFactories.Stable)return;
            var grid=root.Prepared.Grid;
            var prefab=TrialDoors.Load(TrialDoors.Return);
            var size=(Vector2)prefab.GetComponent<SpriteRenderer>().sprite.bounds.size;
            foreach(var group in root.RolePoints.Where(p=>p.Cell.Role==FactoryCellRole.Checkpoint ||
                p.Cell.Role==FactoryCellRole.Exit && p.Cell.Y<grid.Layout.Depth-1).GroupBy(p=>p.Cell.Band))
            {
                var point=group.OrderByDescending(p=>p.Cell.Y).ThenBy(p=>p.Cell.X).First();
                int band=group.Key;
                string id=level+":lift:"+band;
                var landing=FactoryArrival.InteriorLanding(root.Prepared.Physics,point.Marker);
                var door=UnityEngine.Object.Instantiate(prefab,root.transform,false);
                door.transform.localPosition=point.Position;
                door.Configure(id,TravelPointKind.Lift,"Лифт","hub","original:hub:worldMap",size,landing,band:band);
                root.Lifts.Add(door.Read(root.Authoring,level));
            }
        }

        static string Patch(string level)=>level+":lift-cards-v1";
        public static bool Needed(WorldState world,RoomContentBatch batch)=>
            batch.lifts?.Count>0 && !world.contentPatches.Contains(Patch(batch.npcs.level));

        public static bool Install(WorldState world,RoomContentBatch batch)
        {
            if(!Needed(world,batch))return false;
            var level=batch.npcs.level;
            // Bind to the original spawn room even after a save, when patrols have moved.
            var carriers=new Dictionary<int,List<ActorState>>();
            foreach(var spawn in batch.npcs.actors)
            {
                if(!batch.spawnBands.TryGetValue(spawn.id,out int band) || !SapientPonies.Is(spawn) ||
                    !ActorTypes.Get(spawn.actorType).bodyInventory)continue;
                var actor=world.Find(spawn.id);
                if(actor==null || actor.level!=level || actor.player)continue;
                if(!carriers.TryGetValue(band,out var group))carriers[band]=group=new List<ActorState>();
                group.Add(actor);
            }
            foreach(var lift in batch.lifts)
            {
                if(!carriers.TryGetValue(lift.liftBand,out var candidates))
                {
                    Debug.LogWarning($"Лифт {lift.id}, seed={world.seed}: на этаже нет носителя карты, доступен взлом.");
                    continue;
                }
                var holder=candidates.OrderBy(n=>n.down).ThenBy(n=>n.id,StringComparer.Ordinal).First();
                InventoryStacks.Add(holder,LiftAccess.Issue(world,lift.id,LiftAccess.Number(level,lift.liftBand)));
                holder.revision++;
                WorldChanges.Mark(world,holder);
            }
            world.contentPatches.Add(Patch(level));
            return true;
        }
    }
}
