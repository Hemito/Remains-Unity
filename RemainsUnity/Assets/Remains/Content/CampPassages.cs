using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // rooms_rbl.xml. Match by the script keys, never by order in the prefab.
    internal static class CampPassages
    {
        public static string Front(RoomObject obj)=>obj.Code switch
        {
            "ODC5BZa1WIb7Jqvx"=>CampRooms.Upper,
            "BJ1whp5k1LO1jk6w"=>CampRooms.Lower,
            "VF3JsLQwR2txZ4yZ"=>CampRooms.Store,
            _=>null
        };
        public static string Rear(RoomObject obj)=>obj.Code switch
        {
            "mkeoGYb1uxHC8l4H"=>CampRooms.Upper,
            "KwKX3BsUmwSX92Dp"=>CampRooms.Lower,
            _=>null
        };

        private static TravelPoint Passage(string front,string side,Vector2 center,float cell,float width,Vector2 landing)
        {
            bool outbound=side=="hub";
            string other=front==CampRooms.Store?CampRooms.Storeroom:CampRooms.Bar;
            string back=front+":return";
            var point=new TravelPoint
            {
                id=outbound?front:back,level=side,kind=TravelPointKind.Interior,title="Открыть дверь",
                destination=outbound?other:"hub",arrivalPoint=outbound?back:front,
                x=center.x-width*.5f,y=center.y,width=width,height=3*cell,
                range=1.3f,arrivalX=landing.x,arrivalY=landing.y
            };
            point.Validate();
            return point;
        }
        public static string Arena(RoomObject source)
        {
            if(source.Type!="remains:obj:doorboss" || source.Code.StartsWith("cheat_",StringComparison.Ordinal) ||
                !source.Params.TryGetValue("prob",out var id))return null;
            return CampArena.Level(id);
        }

        public static TravelPoint[] Hub(HubTemplateLevel hub)
        {
            var room=hub.Camp;
            var routes=new List<TravelPoint>();
            float cell=(float)room.Cell;
            foreach(var obj in room.Objects)
            {
                var id=Front(obj);
                if(id==null)continue;
                var definition=hub.Definitions.Require(obj.Type,obj.Id);
                float width=definition.ObjectSize*cell;
                var pos=new Vector2(RoomSpriteLayout.ObjectCellX(room,obj,definition,false)*cell+width*.5f,obj.Y*cell);
                routes.Add(Passage(id,"hub",pos,cell,width,id==CampRooms.Store?pos+Vector2.right*2*cell:pos));
            }
            if(routes.Select(p=>p.id).Distinct().Count()!=3 || routes.Count!=3)
                throw new InvalidOperationException("В лагере ожидаются две двери бара и вход в подсобку.");
            foreach(var obj in hub.Hall.Objects)
            {
                string level=Arena(obj);
                if(level==null)continue;
                var trial=CampArena.Trial(level);
                var definition=hub.Definitions.Require(obj.Type,obj.Id);
                float width=definition.ObjectSize*cell;
                float left=(room.Width+RoomSpriteLayout.ObjectCellX(hub.Hall,obj,definition,false))*cell;
                var point=new TravelPoint {
                    id=level+":entrance",level="hub",destination=level,arrivalPoint=level+":return",
                    kind=TravelPointKind.Interior,title="Открыть дверь",trialId=trial.id,arenaKey="item:"+obj.Params["key"],
                    x=left,y=obj.Y*cell,width=width,height=3*cell,range=1.3f,
                    arrivalX=left+width*.5f,arrivalY=obj.Y*cell
                };
                point.Validate();
                routes.Add(point);
            }
            return routes.ToArray();
        }

        public static TravelPoint[] Annex(PreparedFactory prepared,IReadOnlyList<FactoryPlacedObject> objects)
        {
            string level=prepared.Level;
            var room=prepared.Grid.Rooms.Single().Template;
            float cell=(float)room.Cell;
            if(level==CampRooms.Storeroom)
            {
                // In the original the edge column is shared with the three-high door on the hub side.
                // Keep the landing one full hull inside the level, above the right-hand ledge.
                var door=prepared.Templates.Templates["remains:rbl:room_0_0"].Objects.Single(o=>Front(o)==CampRooms.Store);
                var edge=new Vector2((room.Width-.5f)*cell,door.Y*cell);
                return new[]{Passage(CampRooms.Store,level,edge,cell,cell,edge-Vector2.right*2*cell)};
            }
            var result=new List<TravelPoint>();
            foreach(var obj in objects)
            {
                var id=Rear(obj.Source);
                if(id==null)continue;
                var landing=FactoryArrival.InteriorLanding(prepared.Physics,obj);
                result.Add(Passage(id,level,obj.Position,cell,cell*2,landing));
            }
            if(result.Count!=2 || result[0].id==result[1].id)
                throw new InvalidOperationException("В баре ожидаются две обратные двери.");
            return result.ToArray();
        }
    }
}
