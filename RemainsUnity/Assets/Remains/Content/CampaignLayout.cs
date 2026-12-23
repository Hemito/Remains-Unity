using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;

namespace Remains.Content
{
    // Fixed maps are sparse. A missing coordinate is solid terrain outside the map.
    // Unknown template IDs inside a saved map must still fail validation.
    internal static class CampaignLayout
    {

        public static FactoryLayout Create(FactoryCatalogAsset catalog,ulong seed,string level=null)
        {
            // The authored hub already owns room_0_0 and room_1_0. Keep its saved world
            // coordinates and load only the two adjoining rooms as separate destinations.
            if(CampRooms.IsAnnex(level) || CampArena.IsLevel(level))
            {
                string template=CampArena.IsLevel(level)?CampArena.Trial(level).template:CampRooms.Template(level);
                if(catalog.Land!=WorldFactories.Land(level) || !catalog.Templates.ContainsKey(template))
                    throw new FormatException("Нет комнаты лагеря "+template);
                var annex=new FactoryLayout {Land=level,Seed=seed,Width=1,Depth=1,
                    GeneratorVersion=FactoryLayoutGenerator.GeneratorVersion};
                annex.Cells.Add(new FactoryCell{X=0,Y=0,Start=true,Template=template});
                return annex;
            }
            string land=catalog.Land;
            string outside="remains:"+land+":outside";
            var rooms=new Dictionary<(int x,int y),RoomFile>();
            var backs=new Dictionary<(int x,int y),RoomFile>();
            foreach(var room in catalog.Templates.Values)
            {
                if(room.Template==outside)continue;
                var source=room.Source??throw new FormatException("Нет координат карты "+room.Template);
                var key=(source.MapX,source.MapY);
                string name=FormattableString.Invariant($"room_{key.MapX}_{key.MapY}");
                if(source.Room==name+"_1" || (land,source.Room) is ("nio","bossraider") or ("core","bossultra") or ("mtn","bossalicorn") or ("minst","bossnecr1"))
                {
                    if(!backs.TryAdd(key,room))throw new FormatException($"Повтор второго слоя {land} {key}.");
                    continue;
                }
                if(source.Room!=name && (land,source.Room,key.MapX,key.MapY)!=("garages","room_2_0",1,0))throw new FormatException($"Для {room.Template} не определён слой карты {land}.");
                if(!rooms.TryAdd(key,room))throw new FormatException($"Повтор координат {land} {key}.");
            }
            var coordinates=rooms.Keys.Concat(backs.Keys).ToArray();
            int left=coordinates.Min(p=>p.x),top=coordinates.Min(p=>p.y);
            // locx and locy of the source land refer to the unshifted grid.
            var start=land switch
            {
                ZebraEncounter.Road or "begin" or "garages" or "minst" or "src" or "workshop" or "hql" or "post" or "comm" or "art" or "thunder" or "grave"=>(0,0),"surf" or "raiders"=>(0,1),"nio" or "covert"=>(-1,0),"core"=>(5,0),"pis"=>(1,7),"mtn"=>(0,8),
                _=>throw new FormatException("Не задана точка входа "+land)
            };
            if(!rooms.ContainsKey(start))throw new FormatException($"Для {land} нет входной комнаты {start}.");
            var layout=new FactoryLayout {Land=land,Seed=seed,GeneratorVersion=FactoryLayoutGenerator.GeneratorVersion,
                Width=coordinates.Max(p=>p.x)-left+1,Depth=coordinates.Max(p=>p.y)-top+1};
            if((layout.Width,layout.Depth)!=WorldFactories.Dimensions(land))
                throw new FormatException($"Изменился размер карты {land} {layout.Width}×{layout.Depth}.");
            for(int x=0;x<layout.Width;x++)
                for(int y=0;y<layout.Depth;y++)
                {
                    bool exists=rooms.TryGetValue((x+left,y+top),out var room);
                    backs.Remove((x+left,y+top),out var back);
                    layout.Cells.Add(new FactoryCell {X=x,Y=y,Template=exists?room.Template:outside,
                        Back=back?.Template,Start=(x+left,y+top)==start});
                }
            if(backs.Count!=0)throw new FormatException("Второй слой выходит за пределы карты "+land);
            return layout;
        }
    }
}
