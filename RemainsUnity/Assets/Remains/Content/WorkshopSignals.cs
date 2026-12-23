using System;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // rooms_workshop.xml uses room-local uid targets in addition to the allid groups.
    internal static class WorkshopSignals
    {
        public const string Level="workshop";
        public const string Rear=Level+":back:1";

        // The drones wait behind wall1. The source area turns itself off after a single lethal hit.
        internal static (RoomObject wall,RoomObject sensor,int damage) DroneWall(FactoryGrid grid)
        {
            var room=grid.Rooms.SingleOrDefault(r=>r.Template.Template=="remains:workshop:room_0_1_1");
            var areas=room?.Template.Objects.Where(o=>o.Type=="remains:obj:area").ToArray()
                ??throw new FormatException("Цех: нет комнаты с дронами на втором слое.");
            var sensor=areas.SingleOrDefault(o=>o.Extra?.Items!=null);
            var script=sensor?.Extra.Items.Select(x=>XElement.Parse(x.Text)).SingleOrDefault();
            var steps=script?.Elements().ToArray();
            if(script?.Name!="scr" || steps.Length!=2 || steps.Any(s=>s.Name!="s") ||
                (string)steps[0].Attribute("act")!="dam" || (string)steps[0].Attribute("targ")!="wall1" ||
                (string)steps[1].Attribute("act")!="off" || (string)steps[1].Attribute("targ")!="this")
                throw new FormatException("Цех: изменилась команда разрушения стены у дронов "+sensor?.Id);
            var wall=areas.SingleOrDefault(o=>o.Id=="wall1" && o.Params.ContainsKey("tilehp"));
            if(wall==null || (int?)steps[0].Attribute("val") is not int damage || damage<=0)
                throw new FormatException("Цех: нет стены wall1 или не задан урон "+sensor.Id);
            return (wall,sensor,damage);
        }

        const string Shaft="remains:workshop:room_0_2";
        public static bool Field(FactoryPlacedObject point)=>
            point.Room.Template.Template is Shaft or "remains:workshop:room_1_2" &&
            point.Source.Type=="remains:obj:door4" && !point.Source.Params.ContainsKey("allid") &&
            point.Source.Params.TryGetValue("inter",out string mode) && mode=="0";

        public static bool Guard(FactoryPlacedObject point)=>
            point.Room.Template.Template==Shaft && point.Source.Type=="remains:obj:sentinel";

        public static bool Control(FactoryPlacedObject point)=>point.Room.Template.Template==Shaft &&
            point.Source.Type is "remains:obj:knop1" or "remains:obj:area" && point.Source.Extra?.Items!=null;

        internal static FactoryPlacedObject[] Targets(FactoryLevelRoot root,FactoryPlacedObject point)
        {
            var script=point.Source.Extra?.Items?.Select(x=>XElement.Parse(x.Text)).SingleOrDefault();
            if(script==null || script.Name!="scr" || (string)script.Attribute("eve")!=(Guard(point)?"die":null))
                throw new FormatException("Не задано событие цеха "+point.Id);
            var targets=script.Elements().Select(step=>
            {
                string key=(string)step.Attribute("targ");
                var target=root.Objects.SingleOrDefault(p=>p.Room==point.Room && p.Source.Id==key);
                if(step.Name!="s" || (string)step.Attribute("act")!="open" || target==null ||
                    target.Source.Type is not ("remains:obj:door3" or "remains:obj:door4" or "remains:obj:platform1"))
                    throw new FormatException($"Неизвестная команда цеха {point.Id} → {step}.");
                return target;
            }).ToArray();
            if(targets.Length==0 || targets.Distinct().Count()!=targets.Length)
                throw new FormatException("Пустая или повторная команда цеха "+point.Id);
            return targets;
        }

        // The two single-use areas are on the front layer. Resolve and verify the scripts at load time.
        internal sealed class Zones
        {
            readonly Rect bypass,supply;
            readonly string turret,pane;
            public Zones(FactoryLevelRoot root)
            {
                var place=Read("room_1_2",("hack","turr1b"),("unlock","door1b"),("die","window1b"),("off","this"));
                bypass=CampaignAreas.AreaBounds(place);
                supply=CampaignAreas.AreaBounds(Read("room_2_2",("refill",null),("off","this")));
                string Target(string key,string kind)
                {
                    var p=root.Objects.SingleOrDefault(x=>x.Room==place.Room && x.Source.Id==key);
                    if(p?.Source.Type!="remains:obj:"+kind)
                        throw new FormatException($"Цех {place.Id}: нет цели {key} типа {kind}.");
                    return p.Id;
                }
                turret=Target("turr1b","bossturret");
                pane=Target("window1b","window2");
                if(Target("door1b","indoor4")!=CampaignRoute.WorkshopPassage)
                    throw new FormatException("Изменился переход цеха "+place.Id);

                FactoryPlacedObject Read(string room,params (string,string)[] expected)
                {
                    var area=root.Objects.SingleOrDefault(x=>x.Room.Template.Template=="remains:workshop:"+room &&
                        x.Source.Type=="remains:obj:area" && x.Source.Extra?.Items!=null);
                    var script=area?.Source.Extra.Items.Select(x=>XElement.Parse(x.Text)).SingleOrDefault();
                    if(script?.Name!="scr" || !script.Elements().Select(x=>((string)x.Attribute("act"),(string)x.Attribute("targ"))).SequenceEqual(expected))
                        throw new FormatException($"Цех {room}: отсутствует или изменена команда зоны {area?.Id}.");
                    return area;
                }
            }

            public bool Enter(WorldState world,ActorState actor)
            {
                var state=world.campaign;
                if(!state.workshopBypassed && CampaignAreas.InArea(actor,bypass))
                {
                    var gun=world.Find(turret);
                    var glass=world.FindDoor(pane);
                    if(gun==null || !NpcCreatureBehaviours.BossTurret(gun) || glass?.integrity==null)
                        throw new InvalidOperationException($"Цех {actor.id}: не установлена турель {turret} или стекло {pane}.");
                    if(!glass.Destroyed)
                    {
                        if(DoorDamageOperations.Apply(glass,"workshop:die:"+pane,glass.integrity.health,out string error)!=DoorChange.Changed)
                            throw new InvalidOperationException($"Цех {pane}: стекло не разбилось. {error}");
                        WorldChanges.Mark(world,glass);
                    }
                    FactorySecurity.SetTurretControl(world,gun,false);
                    state.workshopBypassed=true;
                    return true;
                }
                if(!state.workshopResupplied && CampaignAreas.InArea(actor,supply))
                {
                    // Land.refill: the workshop is a fixed map, so no XP threshold applies.
                    CampaignSupply.Refill(state);
                    state.workshopResupplied=true;
                    return true;
                }
                return false;
            }
        }

        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            foreach(var guard in root.Objects.Where(Guard))
            {
                if(world.Find(guard.Id) is not {} actor)continue;
                controls.BindDefeatOpen(actor,Targets(root,guard).Select(p=>p.Id).ToArray());
            }
        }
    }
}
