using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // UnitTrigger activates only receivers in its Location, even on a seamless map.
    internal static class FactoryHazardLinks
    {
        const string Wire="remains:obj:trridge",Plate="remains:obj:trplate",Gun="remains:obj:damshot",
            Rack="remains:obj:damgren",Charge="remains:obj:expl1";

        // Box assigns an unqualified script to scrAct, called once per accepted toggle.
        internal static bool DoorRack(FactoryLevelRoot root,FactoryPlacedObject door,out FactoryPlacedObject rack)
        {
            rack=null;
            if(root.Prepared.Level!="hql" || door.Source.Extra?.Items==null)return false;
            var scripts=door.Source.Extra.Items.Select(item=>XElement.Parse(item.Text)).ToArray();
            if(scripts.Length!=1 || scripts[0].Name!="scr" || scripts[0].HasAttributes)return false;
            var actions=scripts[0].Elements().ToArray();
            if(actions.Length!=1 || actions[0].Name!="s" || (string)actions[0].Attribute("act")!="dam")return false;
            string target=(string)actions[0].Attribute("targ");
            rack=root.Objects.SingleOrDefault(p=>p.Room==door.Room && p.Source.Id==target);
            if(rack==null || rack.Source.Type!=Rack || rack.Source.Params.ContainsKey("allid"))
                throw new FormatException($"Дверь {door.Id}: не найдена отдельная установка {target} в комнате.");
            return true;
        }

        internal static HashSet<string> Install(FactoryLevelRoot root,IReadOnlyDictionary<string,FactoryPlacedObject> doorRacks)
        {
            var installed=new HashSet<string>(StringComparer.Ordinal);
            string level=root.Prepared.Level;
            if(root.Explosives is {} explosives)
            {
                Place(explosives.Charge.Id,"damexpl1",explosives.Charge.Position);
                root.HideObjectArtwork(explosives.Charge);
                return installed;
            }
            // TrialPlateLayout owns trial plates and their receivers. Standalone tripwires still need a device.
            bool trial=root.Prepared.Trial!=null;
            if(trial ? !root.Objects.Any(p=>p.Source.Type==Wire) : level is not ("raiders" or "minst" or "hql" or "art"))return installed;
            void Place(string id,string unit,Vector2 at,string[] targets=null,string weapon=null,int direction=0)
            {
                if(!installed.Add(id))return;
                var node=new GameObject("Ловушка: "+id);
                node.transform.SetParent(root.transform,false);
                node.transform.localPosition=at;
                var placement=node.AddComponent<RoomHazardPlacement>();
                placement.Configure(id.Substring(level.Length+1),unit);
                placement.Link(targets,weapon,direction);
            }

            void PlaceRack(FactoryPlacedObject device)
            {
                string grenade=device.Source.Params.TryGetValue("tr",out string tr)?tr:"hgren";
                string weapon="item:"+grenade;
                if(!WeaponCatalog.IsGrenade(weapon))
                    throw new FormatException($"Установка {device.Id}: не найдена граната {weapon}.");
                Place(device.Id,"damgren",device.Position,weapon:weapon);
            }
            foreach(var rack in doorRacks.Values)
            {
                PlaceRack(rack);
                root.HideObjectArtwork(rack);
            }
            var receivers=root.Objects.Where(p=>p.Source.Type is Gun or Rack or Charge && p.Source.Params.ContainsKey("allid"))
                .ToLookup(p=>(p.Room.Cell.X,p.Room.Cell.Y,p.Source.Params["allid"]));
            foreach(var sensor in root.Objects.Where(p=>p.Source.Type==Wire || !trial && p.Source.Type==Plate))
            {
                string[] targets;
                if(sensor.Source.Params.TryGetValue("allid",out string group))
                {
                    var devices=receivers[(sensor.Room.Cell.X,sensor.Room.Cell.Y,group)].ToArray();
                    if(devices.Length==0)throw new FormatException($"У датчика {sensor.Id} нет устройств группы {group}.");
                    foreach(var device in devices)
                    {
                        if(installed.Contains(device.Id))continue;
                        if(device.Source.Type==Gun)
                        {
                            var (weapon,direction)=TrialPlateLayout.Gun(root,device);
                            Place(device.Id,"damshot",device.Position,weapon:weapon,direction:direction);
                        }
                        else if(device.Source.Type==Rack)PlaceRack(device);
                        else Place(device.Id,"damexpl1",device.Position);
                        root.HideObjectArtwork(device);
                    }
                    targets=devices.Select(p=>p.Id).ToArray();
                }
                else
                {
                    if(sensor.Source.Type!=Wire || sensor.Source.Params.Count!=0)
                        throw new FormatException("Неизвестный автономный датчик "+sensor.Id);
                    string target=sensor.Id+":device";
                    var (unit,at,weapon,direction)=Automatic(root,sensor);
                    Place(target,unit,at,weapon:weapon,direction:direction);
                    targets=new[]{target};
                }
                Place(sensor.Id,sensor.Source.Type==Wire?"trigridge":"trigplate",sensor.Position,targets);
                root.HideObjectArtwork(sensor);
            }
            return installed;
        }

        // UnitTrigger.setDamager. Roll once from the layout seed so a rebuilt room retains its equipment.
        static (string unit,Vector2 at,string weapon,int turn) Automatic(FactoryLevelRoot root,FactoryPlacedObject point)
        {
            var random=FactoryRandomEncounters.VariantRandom(root,point.Id);
            var room=point.Room.Template;
            var rows=room.Layers[RoomLayers.Solid];
            int x=point.Source.X,y=point.Source.Y;
            float cell=(float)room.Cell;
            bool Solid(int col,int row)=>rows[room.Height-1-row][col]!=RoomFile.Empty;
            if(random()<.25 && y>=3 && !Solid(x,y-2))
                return ("damexpl1",point.Position-Vector2.up*(2*cell),null,0);
            for(int step=1;step<=10 && y+step<room.Height;step++)
            {
                if(!Solid(x,y+step))continue;
                if(step==1)break;
                return ("damgren",point.Position+Vector2.up*((step-1)*cell),"item:hgren",0);
            }
            var gun=TrialPlateLayout.Gun(root,point);
            int mirror=point.Room.Cell.Mirror?-1:1;
            for(int step=2;step<=10;step++)
                for(int sign=-1;sign<=1;sign+=2)
                {
                    int col=x+sign*step;
                    if(col>=0 && col<room.Width && Solid(col,y))
                        return ("damshot",point.Position+Vector2.right*(mirror*sign*(step-1)*cell),gun.weapon,-sign*mirror);
                }
            int turn=random()<.5?-1:1;
            return ("damshot",point.Position-Vector2.right*(turn*(3+(int)(random()*8))*cell),gun.weapon,turn);
        }
    }
}
