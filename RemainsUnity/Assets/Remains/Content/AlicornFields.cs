using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal static class AlicornFields
    {
        const string Hall="dialAlicorn1",Area="area";
        internal static bool AwaitingArrival(ActorState actor)=>actor.creature?.dormantUntil is Hall or Area;
        public static bool IsField(FactoryPlacedObject point)=>point.Source.Type is "remains:obj:alib1" or "remains:obj:alib2";
        static bool Guard(FactoryPlacedObject p)=>p.Source.Type=="remains:obj:alicorn";
        static string Trigger(FactoryPlacedObject p)=>p.Room.Cell.Y==7 && p.Room.Cell.X==2 ? Hall : Area;
        public static void Configure(FactoryLevelRoot root,RoomContentBatch batch)
        {
            var actors=batch.npcs.actors.ToDictionary(a=>a.id,StringComparer.Ordinal);
            foreach(var p in root.Objects.Where(Guard))
            {
                var data=p.Source.Params;
                if(!data.ContainsKey("dis") && !data.ContainsKey("pole"))continue;
                if(!actors.TryGetValue(p.Id,out var actor))throw new FormatException("Отсутствует аликорн "+p.Id);
                actor.creature??=new NpcCreatureState();
                if(data.ContainsKey("dis"))actor.creature.dormantUntil=Trigger(p);
                actor.creature.holdingField=data.ContainsKey("pole");
            }
        }

        static bool Wake(WorldState world,string id,string trigger)
        {
            var actor=world.Find(id);
            if(actor?.creature?.dormantUntil!=trigger)return false;
            actor.creature.dormantUntil=null;
            WorldChanges.Mark(world,actor);
            return true;
        }

        internal static string[] HallGuards(FactoryLevelRoot root)
        {
            var trigger=root.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out string id) && id=="maneStory1");
            var ids=root.Objects.Where(p=>p.Room==trigger.Room && Guard(p) && p.Source.Params.ContainsKey("dis") &&
                p.Source.Params.TryGetValue("allid",out var group) && group=="1").Select(p=>p.Id).ToArray();
            if(ids.Length!=3)throw new FormatException($"Для {trigger.Id} в группе 1 ожидаются три аликорна, найдено {ids.Length}.");
            return ids;
        }

        internal static void WakeHall(WorldState world,string[] ids)
        {
            foreach(var id in ids)Wake(world,id,Hall);
        }

        // Compatibility with a pending dialogue saved before timed meetings.
        public static void WakeHall(WorldState world)
        {
            foreach(var actor in world.actors)
                if(actor.level=="mtn" && actor.creature?.dormantUntil==Hall)Wake(world,actor.id,Hall);
        }

        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            var level=root.Prepared.Level;
            float cell=(float)root.Prepared.Grid.Level.Cell;
            var fields=root.Objects.Where(IsField).ToLookup(p=>(p.Room,p.Source.Params["allid"]));
            var guards=root.Objects.Where(Guard).ToArray();
            var owners=new HashSet<string>(StringComparer.Ordinal);
            foreach(var point in guards)
            {
                if(!point.Source.Params.TryGetValue("pole",out var key))continue;
                var ids=fields[(point.Room,key)].Select(p=>p.Id).ToArray();
                var actor=world.Find(point.Id);
                foreach(var id in ids)
                    if(!owners.Add(id) || world.FindDoor(id)==null)throw new FormatException("Неоднозначное или отсутствующее поле "+id);
                if(actor==null)throw new FormatException("Нет хранителя поля "+point.Id);
                float max=actor.factoryEnemy?.maxHealth??CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth;
                controls.BindWard(actor,max,ids);
            }
            foreach(var point in root.Objects.Where(IsField))
                if(!owners.Contains(point.Id))throw new FormatException("Нет владельца поля "+point.Id);
            var sleeping=guards.Where(p=>p.Source.Params.ContainsKey("dis") && Trigger(p)!=Hall)
                .ToLookup(p=>(p.Room,p.Source.Params["allid"]));
            foreach(var point in root.Objects.Where(p=>p.Source.Type=="remains:obj:area"))
            {
                string activate=null,close=null;
                if(point.Source.Params.TryGetValue("allact",out string action) && action=="activate")activate=point.Source.Params["allid"];
                if(point.Source.Extra!=null)
                    foreach(var item in point.Source.Extra.Items)
                    {
                        if(item.Text?.Contains("<scr")!=true)continue;
                        foreach(var step in XElement.Parse(item.Text).Elements("s"))
                        {
                            if((string)step.Attribute("act")!="allact")continue;
                            if((string)step.Attribute("val")=="activate")activate=(string)step.Attribute("n");
                            if((string)step.Attribute("val")=="close")close=(string)step.Attribute("n");
                        }
                    }
                if(activate==null)continue;
                var group=sleeping[(point.Room,activate)].Select(p=>p.Id).ToArray();
                if(group.Length==0)throw new FormatException("Пустая группа аликорнов "+point.Id);
                if(!group.Any(id=>world.Find(id)?.creature?.dormantUntil==Area))continue;
                var gates=close==null?Array.Empty<string>():fields[(point.Room,close)].Select(p=>p.Id).ToArray();
                if(close!=null && gates.Length==0)throw new FormatException("Нет поля зоны "+point.Id);
                var rect=FactoryMechanismAdapter.AreaCells(point.Room,point.Source);
                var bounds=new Rect(root.Offset(point.Room)+(Vector2)rect.min*cell,(Vector2)rect.size*cell);
                controls.OnEntry(level,bounds,()=>
                {
                    bool changed=false;
                    foreach(var id in group)changed|=Wake(world,id,Area);
                    if(changed)foreach(var id in gates)TrialSwitch.SetOpen(world,world.FindDoor(id),false,0);
                    return changed;
                });
            }
        }
    }
}
