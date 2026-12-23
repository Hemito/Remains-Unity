using System;
using System.Collections.Generic;

namespace Remains.RoomFormat
{
    // Match before mirroring. Each instance must scope both IDs to its own world and cell.
    public static class InteriorDoors
    {
        // Interact.comein retains X/Y when changing layers. These two doors have no return object.
        public static RoomObject OneWay(RoomFile front,RoomFile back)
        {
            var key=(front.Template,back.Template) switch
            {
                ("remains:pi:konets","remains:pi:konets2")=>(40,9,"remains:obj:instdoor"),
                ("remains:thunder:room_2_2","remains:thunder:room_2_2_1")=>(39,9,"remains:obj:inencldoor"),
                _=>default
            };
            if(key.Item3==null)return null;
            var doors=Doors(front);
            if(doors.Count!=1 || !doors.TryGetValue(key,out var door) || Doors(back).Count!=0)
                throw new FormatException($"Изменился односторонний переход {front.Template} → {back.Template}.");
            return door;
        }

        private static bool IsDoor(RoomObject obj) =>
            obj.Type is "remains:obj:inencldoor" or "remains:obj:inbasedoor" or "remains:obj:instdoor" or "remains:obj:indoor1" or "remains:obj:indoor2" or "remains:obj:indoor3" or "remains:obj:indoor4";

        private static Dictionary<(int x,int y,string type),RoomObject> Doors(RoomFile room)
        {
            var result=new Dictionary<(int,int,string),RoomObject>();
            foreach(var obj in room.Objects)
            {
                if(!IsDoor(obj)) continue;
                if(string.IsNullOrWhiteSpace(obj.Id) || !result.TryAdd((obj.X,obj.Y,obj.Type),obj))
                    throw new FormatException($"{room.Template}: дверь без ID или повтор {obj.Type} ({obj.X},{obj.Y}), id={obj.Id}.");
            }
            return result;
        }

        public static IReadOnlyList<(string front,string back)> Pair(RoomFile front,RoomFile back)
        {
            if(!front.Options.TryGetValue("back",out var target) || string.IsNullOrWhiteSpace(target) ||
                target!=back.Source?.Room || front.Source?.File!=back.Source.File || front.Template==back.Template)
                throw new FormatException($"{front.Template}: ожидалась внутренняя комната «{target}», получена {back.Template}.");
            return Match(front,back,false,null);
        }

        public static IReadOnlyList<(string front,string back)> PairLayer(RoomFile front,RoomFile back,List<RoomObject> rearExits)
        {
            if(front.Source==null || back.Source==null || front.Source.File!=back.Source.File ||
                front.Source.MapX!=back.Source.MapX || front.Source.MapY!=back.Source.MapY)
                throw new FormatException($"Разные координаты слоёв {front.Template} и {back.Template}.");
            return Match(front,back,true,rearExits);
        }

        private static IReadOnlyList<(string front,string back)> Match(RoomFile front,RoomFile back,bool layer,List<RoomObject> rearExits)
        {
            if(OneWay(front,back)!=null)return Array.Empty<(string,string)>();
            var other=Doors(back);
            var pairs=new List<(string,string)>();
            var doors=Doors(front);
            if(layer && front.Template.StartsWith("remains:workshop:",StringComparison.Ordinal))
            {
                // Both doors share the same cell in the source but use different leaf artwork.
                if(front.Source.Room=="room_0_1" && doors.Remove((41,4,"remains:obj:indoor3"),out var vent))
                    doors.Add((41,4,"remains:obj:indoor2"),vent);
                // Land.gotoLoc(5) changes the layer in place. A vent can lead out without
                // any matching object on the front layer. Never synthesize a return door.
                foreach(var entry in other)
                    if(entry.Value.Type=="remains:obj:indoor3" && !doors.ContainsKey(entry.Key))
                        rearExits.Add(entry.Value);
                foreach(var exit in rearExits)other.Remove((exit.X,exit.Y,exit.Type));
            }
            if(layer && back.Source.Room=="bossnecr1")
            {
                // In the Ministry the upper indoor4 spans two tiles and its return is one tile to the left.
                var frontKey=(5,9,"remains:obj:indoor4");
                var backKey=(4,9,"remains:obj:indoor1");
                if(!doors.Remove(frontKey,out var upper) || !other.Remove(backKey,out var exitDoor))
                    throw new FormatException($"Нет верхнего перехода {front.Template} и {back.Template}.");
                pairs.Add((upper.Id,exitDoor.Id));
            }
            if(layer)
                foreach(var obj in front.Objects)
                    if(obj.Type=="remains:obj:doorboss" && obj.Params.TryGetValue("name",out var target) && target=="bossroom")
                        {
                            var targetType=back.Source.Room switch {"bossalicorn"=>"remains:obj:indoor2","bossnecr1"=>"remains:obj:indoor1",_=>"remains:obj:indoor4"};
                            doors.Add((obj.X,obj.Y,targetType),obj);
                        }
            foreach(var entry in doors)
            {
                if(!other.TryGetValue(entry.Key,out var exit))
                    throw new FormatException($"{front.Template}: у двери {entry.Value.Id} {entry.Key} нет пары в {back.Template}.");
                pairs.Add((entry.Value.Id,exit.Id));
                other.Remove(entry.Key);
            }
            if((!layer && pairs.Count==0) || other.Count!=0)
                throw new FormatException($"{front.Template} и {back.Template}: пар дверей {pairs.Count}, лишних выходов {other.Count}.");
            return pairs;
        }
    }
}
