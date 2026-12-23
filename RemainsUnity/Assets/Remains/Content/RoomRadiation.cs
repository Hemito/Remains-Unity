using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Remains.RoomFormat;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal static class RoomRadiation
    {
        public static void Prepare(FactoryGrid grid,RoomLandCatalog catalog,RoomLayout layout)
        {
            var land=catalog.Lands.Single(l=>l.Id==Remains.Domain.WorldFactories.LandEntry(grid.Layout.Land));
            var environment=new Dictionary<FactoryRoomPlacement,(float background,float water,WaterContact.Dose damage,float range,float waterOpacity)>();
            foreach(var room in grid.Rooms)
            {
                float Read(string key,float originalDefault)
                {
                    if(!room.Template.Options.TryGetValue(key,out string value) &&
                        !land.Options.TryGetValue(key,out value))return originalDefault;
                    if(!float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float dose) ||
                        !float.IsFinite(dose) || dose<0)
                        throw new FormatException($"Недопустимый параметр среды {land.Id}, {room.Template.Template}, {key}={value}");
                    return dose;
                }
                float amount=Read("wdam",0);
                float type=Read("wtipdam",7);
                if(type!=(int)type)throw new FormatException($"Некорректный тип урона воды {room.Template.Template}, {type}.");
                var damage=amount==0?default:new WaterContact.Dose(DamageTypes.FromOriginal((int)type),amount);
                environment.Add(room,(Read("rad",0),Read("wrad",1),damage,Read("vis",1),Read("wopac",0)));
            }
            (float background,float water,WaterContact.Dose damage,float range,float waterOpacity) Sample(Vector2 point)
            {
                int x=(int)Math.Floor(point.x/grid.Level.Cell);
                int row=grid.Level.Height-1-(int)Math.Floor(point.y/grid.Level.Cell);
                if(x<0 || row<0 || x>=grid.Level.Width || row>=grid.Level.Height)return default;
                return environment[grid.Owner(x,row)];
            }
            layout.sightAt=point=>
            {
                var cell=Sample(point);
                return (cell.range,cell.waterOpacity);
            };
            layout.waterDamageAt=point=>Sample(point).damage;
            layout.radiationAt=(point,wet)=>
            {
                var dose=Sample(point);
                return dose.background+(wet?dose.water:0);
            };
        }
    }
}
