using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Content
{
    internal sealed class RoomAlarmRoster
    {
        readonly int[] ticks;
        readonly NpcLayout[] roster;
        int next;
        internal int Capacity=>roster.Length;

        // Location.signal / enemySpawn. A zero delay stops the countdown, including on the first roll.
        internal static int[] Schedule(int limit,Func<double> random)
        {
            var times=new List<int>();
            int elapsed=0;
            for(int i=0;i<limit;i++)
            {
                int delay=i==0?(int)(75*random()+.25):(int)(30*random());
                if(delay==0)break;
                elapsed+=delay;
                times.Add(elapsed);
            }
            return times.ToArray();
        }

        internal RoomAlarmRoster(WorldState world,FactoryLevelRoot root,FactoryPlacedObject trigger,
            FactoryPlacedObject[] markers,string family,int limit,string randomKey)
        {
            if(markers.Length==0)throw new FormatException("Нет точек подкрепления "+trigger.Id);
            var catalog=CreatureCatalog.Load();
            if(!catalog.TryObject(family,out var rule))throw new InvalidOperationException("Нет охраны "+family+" для "+trigger.Id);
            int floor=trigger.Room.Cell.Floor;
            string level=root.Prepared.Level;
            ticks=Schedule(limit,FactoryRandomEncounters.VariantRandom(root,randomKey+":delays"));
            var positions=FactoryRandomEncounters.VariantRandom(root,randomKey+":points");
            roster=new NpcLayout[ticks.Length];
            for(int i=0;i<ticks.Length;i++)
            {
                var marker=markers[(int)(positions()*markers.Length)];
                string local=marker.Id.Substring(level.Length+1)+":alarm:"+i;
                var random=FactoryRandomEncounters.VariantRandom(root,local);
                var type=CreatureCatalog.ChooseVariant(rule,FactoryEnemyScaling.Difficulty(level,floor),random,out string reason);
                if(type==null)throw new InvalidOperationException($"Не выбрана охрана {local}: {reason}");
                var layout=EncounterRoster.Prepare(world,catalog,level,floor,type,local,marker.Position,random,trigger.Id+":alarm-v1:"+i);
                if(family=="encl")
                {
                    var table=layout.loot[0].table;
                    table.entries=PowerArmorLoot.Items(root,catalog.Require(type),local,floor,table.entries);
                }
                roster[i]=layout;
                if(world.contentPatches.Contains(layout.patch))next=i+1;
            }
        }

        internal bool Step(WorldState world,double started,double now)
        {
            bool changed=false;
            while(next<ticks.Length && now>=started+ticks[next]/30d)
            {
                var layout=roster[next];
                if(NpcContentInstaller.Apply(world,layout))
                {
                    // Unit.alarma() without coordinates does not reveal the player's position.
                    var actor=world.Find(layout.actors[0].id);
                    AlarmArrival.Begin(actor,now-(started+ticks[next]/30d));
                    WorldChanges.Mark(world,actor);
                    changed=true;
                }
                next++;
            }
            return changed;
        }
    }
}
