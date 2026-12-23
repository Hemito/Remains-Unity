using System;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    public static class TrialSensors
    {
        public const string LaserSound="sound:32"; // mine_bip

        public static bool OwnsGuard(RoomObject source) =>
            source.Type=="remains:obj:trlaser" && !source.Params.ContainsKey("allid") &&
            (!source.Params.TryGetValue("res",out var res) || res=="hturret2");

        // UnitTrigger.setDamager searches upward, then checks the two adjacent columns.
        // Work in template coordinates so a reflected room keeps the same support.
        internal static Vector2 CeilingMount(FactoryPlacedObject sensor)
        {
            var room=sensor.Room.Template;
            var rows=room.Layers[RoomLayers.Solid];
            int x=sensor.Source.X,y=sensor.Source.Y;
            float cell=(float)room.Cell;
            for(int step=1;step<=10 && y+step<room.Height;step++)
            {
                string row=rows[room.Height-1-y-step];
                if(row[x]!=RoomFile.Empty)
                {
                    if(step==1)break;
                    return sensor.Position+Vector2.up*((step-1)*cell);
                }
                int side=x>0 && row[x-1]!=RoomFile.Empty?-1:x+1<room.Width && row[x+1]!=RoomFile.Empty?1:0;
                if(side!=0)return sensor.Position+new Vector2(sensor.Room.Cell.Mirror?-side:side,step-1)*cell;
            }
            throw new FormatException($"У лазера {sensor.Id} нет потолочной опоры над ({x},{y}) в {room.Template}.");
        }

        internal static SpectreState Spectre(FactoryLevelRoot root)
        {
            var commands=root.Prepared.Trial.commands;
            var show=commands.Single(c=>c.action=="show");
            var point=root.Objects.Single(p=>p.Source.Id==show.target && p.Source.Type=="remains:obj:spectre");
            if(commands.Length!=12 || commands.Any(c=>c.@event!="close") ||
                commands[0].ticks!=3 || commands[1].action!="control off" || commands[2]!=show ||
                commands[3].action!="dam" || commands[4].action!="turn" || commands[4].value!="-1" ||
                commands[9].action!="turn" || commands[9].value!="1" || commands[10].action!="eff" ||
                commands[10].value!="horror" || commands[10].option!="3" || commands[11].action!="control on")
                throw new FormatException("Неизвестный сценарий призрака "+point.Id);
            for(int i=0;i<4;i++)
                if(commands[5+i].action!="dial" || commands[5+i].value!=SpectreState.Dialogue || commands[5+i].group!=i.ToString())
                    throw new FormatException("Неверный диалог призрака "+point.Id);
            return new SpectreState {x=point.Position.x,y=point.Position.y,facing=point.Room.Cell.Mirror?-1:1};
        }

        internal static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            if(root.Prepared.Trial==null)return;
            string level=root.Prepared.Level;
            TrialPlateLayout.Bind(root,world,controls);
            if(root.Prepared.Trial.id==HiddenSafe.Trial)controls.BindSpectre(level,root.Prepared.Terrain.Collapse(world,level));
            if(root.Prepared.Trial.id==AwaySafe.Trial)AwayAlarm.Bind(root,world,controls);
            if(root.Prepared.Trial.id==GriffonSupport.Trial)controls.BindSupport(level,new GriffonSupport(root,world.seed).Step);
            foreach(var point in root.Objects)
            {
                var source=point.Source;
                if(source.Type!="remains:obj:trlaser")continue;
                source.Params.TryGetValue("allact",out var action);
                if(action=="spawn")continue; // Reinforcements follow the separate spawn policy.
                DoorState[] targets=Array.Empty<DoorState>();
                if(action=="open")
                {
                    string group=source.Params["allid"];
                    var ids=root.Objects.Where(p=>TrialSwitchLayout.GroupDoor(p.Source,group)).Select(p=>p.Id).ToHashSet();
                    targets=world.doors.Where(d=>d.level==level && ids.Contains(d.id)).ToArray();
                    if(targets.Length==0 || targets.Length!=ids.Count)
                        throw new FormatException($"Датчик {point.Id}: в группе {group} установлено проходов {targets.Length}/{ids.Count}.");
                }
                else if(action!=null)throw new FormatException($"Неизвестная команда датчика {point.Id}: {action}.");
                source.Params.TryGetValue("res",out var response);
                if(response is not (null or "" or "hturret2" or "noise"))
                    throw new FormatException($"Неизвестная реакция {point.Id}: {response}.");
                float scale=(float)point.Room.Template.Cell/40;
                var area=new Rect(point.Position.x-5*scale,point.Position.y+20*scale,10*scale,10*scale);
                controls.OnContact(level,source.Id,area,now=>
                {
                    foreach(var door in targets)TrialSwitch.SetOpen(world,door,true,now);
                    // An explicit empty res suppresses the noise. A group name alone is not an alarm command.
                    controls.Laser(point.Id,level,point.Position,response!="");
                });
            }
        }
    }
}
