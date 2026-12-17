using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    internal static class RoomRadiation
    {
        public static Func<Vector2,bool,float> Prepare(FactoryGrid grid,RoomLandCatalog catalog)
        {
            var land=catalog.Lands.Single(l=>l.Id=="random_"+grid.Layout.Land);
            var doses=new Dictionary<FactoryRoomPlacement,(float background,float water)>();
            foreach(var room in grid.Rooms)
            {
                float Read(string key,float originalDefault)
                {
                    if(!room.Template.Options.TryGetValue(key,out string value) &&
                        !land.Options.TryGetValue(key,out value))return originalDefault;
                    if(!float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float dose) ||
                        !float.IsFinite(dose) || dose<0)
                        throw new FormatException($"Недопустимая радиация {land.Id}, {room.Template.Template}, {key}={value}");
                    return dose;
                }
                doses.Add(room,(Read("rad",0),Read("wrad",1)));
            }
            return (point,wet)=>
            {
                int x=(int)Math.Floor(point.x/grid.Level.Cell);
                int row=grid.Level.Height-1-(int)Math.Floor(point.y/grid.Level.Cell);
                if(x<0 || row<0 || x>=grid.Level.Width || row>=grid.Level.Height)return 0;
                var dose=doses[grid.Owner(x,row)];
                return dose.background+(wet?dose.water:0);
            };
        }
    }
}
