using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Gameplay;

namespace Remains.Content
{
    // One plan per loaded server world. A rejected trip must not consume deferred restoration.
    public sealed class StartupRoomPlan
    {
        private readonly HashSet<string> deferred=new(StringComparer.Ordinal);
        public string[] SavedLevels {get;}
        public string[] InitialLevels {get;}
        public bool Deferred(string level)=>deferred.Contains(level);

        public StartupRoomPlan(WorldState world,IPartyDefeatRule defeat)
        {
            SavedLevels=world.actors.Select(a=>a.level).Concat(world.containers.Select(c=>c.level))
                .Concat(world.props.Select(p=>p.level)).Concat(world.doors.Select(d=>d.level))
                .Append("hub").Append(CampaignState.EntryLevel(world)).Distinct().ToArray();
            // Custom recovery rules can move players directly to a different room without travel.
            if(defeat is HubPartyDefeatRule)
            {
                var required=new HashSet<string>(world.actors.Where(a=>a.player).Select(a=>a.level)){"hub",CampaignState.EntryLevel(world)};
                foreach(var level in SavedLevels)
                    if(!required.Contains(level) && FactoryContentSources.IsGenerated(world,level))
                        deferred.Add(level);
            }
            InitialLevels=SavedLevels.Where(level=>!Deferred(level)).ToArray();
        }

        // Called once on a freshly loaded layout, before checking any saved positions.
        // Use the same obstacle projection as simulation so an existing gap stays passable.
        public static void PreparePlacement(WorldState world,string level,RoomLayout room,double elapsed)
        {
            new RoomDoorGeometry(room).Reconcile(world.doors,level,world.wallBlocks);
            PlatformSimulation.RestoreSupport(world,room,level,elapsed);
        }

        public void Restore(WorldState world,string level,RoomLayout room,double elapsed,RoomContentBatch content,Action preserve)
        {
            if(!Deferred(level))return;
            DoorContentInstaller.RestoreUnusedSkillLocks(world,new[]{content.doors},preserve);
            PreparePlacement(world,level,room,elapsed);
            bool repaired=false;
            foreach(var actor in world.actors)
            {
                if(actor.level!=level)continue;
                if(!SavedActorPlacement.Repair(actor,room,"первый вход после загрузки мира "+world.worldId))continue;
                if(!repaired)preserve();
                repaired=true;
                WorldChanges.Mark(world,actor);
            }
            if(repaired)world.revision++;
            deferred.Remove(level);
        }
    }
}
