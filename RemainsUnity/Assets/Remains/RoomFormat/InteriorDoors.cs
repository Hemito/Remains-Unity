using System;
using System.Collections.Generic;

namespace Remains.RoomFormat
{
    // Match before mirroring. Each instance must scope both IDs to its own world and cell.
    public static class InteriorDoors
    {
        private static bool IsDoor(RoomObject obj) =>
            obj.Type is "remains:obj:indoor1" or "remains:obj:indoor2" or "remains:obj:indoor3" or "remains:obj:indoor4";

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
            var other=Doors(back);
            var pairs=new List<(string,string)>();
            foreach(var entry in Doors(front))
            {
                if(!other.TryGetValue(entry.Key,out var exit))
                    throw new FormatException($"{front.Template}: у двери {entry.Value.Id} {entry.Key} нет пары в {back.Template}.");
                pairs.Add((entry.Value.Id,exit.Id));
                other.Remove(entry.Key);
            }
            if(pairs.Count==0 || other.Count!=0)
                throw new FormatException($"{front.Template} и {back.Template}: пар дверей {pairs.Count}, лишних выходов {other.Count}.");
            return pairs;
        }
    }
}
