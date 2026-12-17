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
        static double Delay(RoomObject source)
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
                if(source.Params.ContainsKey("indestruct"))door.integrity=null;
                if(source.Params.TryGetValue("inter",out string inter) && inter=="0")door.interactive=false;
                door.closeDelay=Delay(source);
                if(controls?.mechanismButtons.Any(b=>(b.trial?.action is "unlock" or "generator") && b.doors.Contains(door.id))==true)
                    door.switchLocked=true;
            }
        }

        public static TrialSwitch Read(FactoryLevelRoot root,FactoryPlacedObject placement,HashSet<string> known,out string[] doors)
        {
            var obj=placement.Source;
            doors=Array.Empty<string>();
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
            bool objective=root.Prepared.Trial.targets.Any(t=>t.id==obj.Id && t.kind=="box");
            obj.Params.TryGetValue("allact",out string action);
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
                    if(command is not ("open" or "swap" or "close" or "unlock") || action!=null && action!=command)
                        return null;
                    action=command;
                    var target=root.Objects.SingleOrDefault(p=>p.Source.Id==(string)step.Attribute("targ"));
                    if(target!=null)targets.Add(target);
                }
            }
            else if(action!=null || !objective)return null;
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
            return new TrialSwitch
            {
                action=action??"press",objective=objective,duration=Delay(obj),size=(float)placement.Room.Template.Cell,
                manual=!obj.Params.TryGetValue("inter",out string mode) || mode!="0",
                damageType=hit?(obj.Params.TryGetValue("tipdam",out string tip)?DamageTypes.FromOriginal(int.Parse(tip)):"*"):null
            };
        }
    }
}
