using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using Remains.RoomFormat;

namespace Remains.Content
{
    internal static class TrialSwitchLayout
    {
        internal static bool IsHint(FactoryPlacedObject placement,string id)=>!string.IsNullOrEmpty(id) &&
            placement.Room.Template.Objects.Any(o=>o.Id==id && o.Type=="remains:obj:area" && o.Params.ContainsKey("mess"));

        internal static double Delay(RoomObject source)
        {
            if(!source.Params.TryGetValue("autoclose",out var frames))return 0;
            if(!int.TryParse(frames,out int count) || count<=0)
                throw new FormatException($"Некорректный таймер {source.Id}: {frames}.");
            return count/30.0;
        }

        public static HashSet<string> ExitDoors(FactoryLevelRoot root)
        {
            var trial=root.Prepared.Trial;
            if(trial==null)return null;
            HashSet<string> result=null;
            foreach(var command in trial.commands)
            {
                if(command.@event!="out")continue;
                if(command.action!="allact" || command.value!="close" || string.IsNullOrEmpty(command.group))
                    throw new FormatException($"Испытание {trial.id}: неизвестная команда выхода {command.action}/{command.group}/{command.value}.");
                result??=new HashSet<string>(StringComparer.Ordinal);
                bool matched=false;
                foreach(var placement in root.Objects)
                    if(GroupDoor(placement.Source,command.group))
                    {
                        result.Add(placement.Id);
                        matched=true;
                    }
                if(!matched)throw new FormatException($"Испытание {trial.id}: нет дверей группы выхода {command.group}.");
            }
            return result;
        }

        internal static bool GroupDoor(RoomObject source,string group)=>
            source.Params.TryGetValue("allid",out var target) && target==group &&
            (source.Type.StartsWith("remains:obj:door",StringComparison.Ordinal) ||
             source.Type is "remains:obj:platform1" or "remains:obj:grate" || source.Type.StartsWith("remains:obj:hatch",StringComparison.Ordinal));

        public static void Doors(FactoryLevelRoot root,DoorLayout layout,MechanismLayout controls)
        {
            if(layout==null)return;
            var objects=root.Objects.ToDictionary(p=>p.Id,p=>p.Source,StringComparer.Ordinal);
            foreach(var door in layout.doors)
            {
                if(!objects.TryGetValue(door.id,out var source))continue;
                if(TrialDoorRules.CellarDoor(source))
                {
                    door.campaignKey=CampaignKeys.Cellar;
                    door.switchLocked=true;
                }
                if(source.Params.ContainsKey("indestruct"))door.integrity=null;
                if(source.Params.TryGetValue("inter",out string inter) && inter=="0")door.interactive=false;
                door.closeDelay=Delay(source);
                if(controls?.mechanismButtons.Any(b=>(b.trial?.action is "unlock" or "generator") && b.doors.Contains(door.id))==true)
                    door.switchLocked=true;
            }
        }

        static bool MovesPainting(RoomObject obj)=>obj.Links.Any(link=>link.TryGetValue("act",out var action) && action=="move3" &&
            link.TryGetValue("targ",out var target) && target==HiddenSafe.Painting);

        internal static HiddenSafe Painting(FactoryLevelRoot root)
        {
            var painting=root.Objects.Single(p=>p.Source.Id==HiddenSafe.Painting);
            var button=root.Objects.Single(p=>p.Room==painting.Room && MovesPainting(p.Source));
            var crate=root.Objects.Single(p=>p.Room==button.Room && p.Source.Type=="remains:obj:box" &&
                p.Source.Params.ContainsKey("pokr") && p.Source.X==button.Source.X && p.Source.Y==button.Source.Y);
            if(painting.Source.Type!="remains:obj:p_luna" ||
                !FactoryMechanismAdapter.TryMove(painting,(float)painting.Room.Template.Cell,out var delta,out int ticks,out _,out bool automatic) || automatic)
                throw new FormatException("Не задан сдвиг картины "+painting.Id);
            return new HiddenSafe {button=button.Id,crate=crate.Id,box=root.Objects.Single(p=>p.Source.Id==HiddenSafe.Safe).Id,
                dx=delta.x,dy=delta.y,ticks=ticks};
        }

        public static TrialSwitch Read(FactoryLevelRoot root,FactoryPlacedObject placement,HashSet<string> known,out string[] doors)
        {
            var obj=placement.Source;
            doors=Array.Empty<string>();
            if(root.Prepared.Trial?.id==HiddenSafe.Trial && MovesPainting(obj))
                return new TrialSwitch {action="painting",manual=true,size=(float)placement.Room.Template.Cell};
            if(obj.Links.Any(link=>link.TryGetValue("act",out string act) && act=="wave"))
                return root.Waves?.Available==true?new TrialSwitch {action="wave",manual=true,size=(float)placement.Room.Template.Cell}:null;
            foreach(var link in obj.Links)
            {
                if(!link.TryGetValue("act",out var act) || act!="shoot")continue;
                string targetId=link["targ"];
                var target=root.Objects.SingleOrDefault(p=>p.Room==placement.Room && p.Source.Id==targetId);
                if(target==null || target.Source.Type!="remains:obj:wturret" || !target.Source.Params.TryGetValue("tr",out var variant))
                    throw new FormatException($"Кнопка {placement.Id}: нет настенной турели {targetId} с заданным вариантом.");
                float size=(float)placement.Room.Template.Cell;
                string profile=$"weapon:turret{variant}:grade:0";
                if(WeaponCatalog.Get(profile).projectileSpeed<=0)
                    throw new FormatException($"Кнопка {placement.Id}: у {targetId} отсутствует полёт {profile}.");
                return new TrialSwitch {action="shoot",manual=true,duration=Delay(obj),size=size,
                    emitter=new TrialEmitter {id=target.Id,profile=profile,x=target.Position.x,y=target.Position.y+size*.5f,
                        direction=placement.Room.Cell.Mirror?1:-1}};
            }
            bool objective=root.Prepared.Trial?.targets.Any(t=>t.id==obj.Id && t.kind=="box")==true;
            bool tutorial=root.Prepared.Level=="begin";
            obj.Params.TryGetValue("allact",out string action);
            int disorient=0;
            var targets=new List<FactoryPlacedObject>();
            if(action is "open" or "close" or "swap" or "unlock")
            {
                if(!obj.Params.TryGetValue("allid",out var group))throw new FormatException("Нет группы "+placement.Id);
                targets.AddRange(root.Objects.Where(p=>p!=placement && GroupDoor(p.Source,group)));
            }
            else if(action==null && obj.Extra?.Items!=null)
            {
                foreach(var xml in obj.Extra.Items)
                foreach(var step in XElement.Parse(xml.Text).Elements("s"))
                {
                    string command=(string)step.Attribute("act");
                    // Tutorial hints are independent of the mechanical command in the same script.
                    if(tutorial && (command=="mess" || command=="off" && IsHint(placement,(string)step.Attribute("targ"))))continue;
                    if(command=="eff" && (string)step.Attribute("val")=="disorient")
                    {
                        if(disorient>0 || !int.TryParse((string)step.Attribute("opt2"),out disorient) || disorient is <=0 or >30)
                            throw new FormatException("Некорректная длительность дезориентации "+placement.Id);
                        continue;
                    }
                    if(command is not ("open" or "swap" or "close" or "unlock") || action!=null && action!=command)
                        return null;
                    action=command;
                    var target=root.Objects.SingleOrDefault(p=>(!tutorial || p.Room==placement.Room) && p.Source.Id==(string)step.Attribute("targ"));
                    if(target!=null)targets.Add(target);
                }
            }
            else if(action!=null || !objective)return null;
            if(tutorial && action==null)return null;
            if(action!=null)
            {
                doors=targets.Select(p=>$"{p.Room.Cell.X},{p.Room.Cell.Y}:{p.Source.Id}").Where(known.Contains).Distinct().ToArray();
                if(doors.Length==0 || doors.Length!=targets.Count)
                {
                    UnityEngine.Debug.LogWarning($"Кнопка {placement.Id}: найдены двери {doors.Length}/{targets.Count}, команда {action}.");
                    if(doors.Length==0 && !objective)return null;
                }
            }
            bool hit=obj.Type=="remains:obj:knop2";
            TrialTargetMotion motion=null;
            if(hit && obj.Extra?.Items?.Any(item=>item.Text?.Contains("<move")==true)==true)
            {
                if(!FactoryMechanismAdapter.TryMove(placement,(float)placement.Room.Template.Cell,out var delta,out int move,out int wait,out bool on) || !on)
                    throw new FormatException("Неизвестный ход мишени "+placement.Id);
                motion=new TrialTargetMotion {dx=delta.x,dy=delta.y,travel=move,wait=wait};
            }
            return new TrialSwitch
            {
                action=action??"press",objective=objective,disorientSeconds=disorient,motion=motion,duration=Delay(obj),size=(float)placement.Room.Template.Cell,
                manual=!obj.Params.TryGetValue("inter",out string mode) || mode!="0",
                damageType=hit?(obj.Params.TryGetValue("tipdam",out string tip)?DamageTypes.FromOriginal(int.Parse(tip)):"*"):null
            };
        }
    }
}
