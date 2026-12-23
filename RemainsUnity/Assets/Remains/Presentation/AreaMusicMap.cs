using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.RoomFormat;

namespace Remains.Presentation
{
    // LandAct.options.music, then Location.options.music, including an explicit empty option.
    internal sealed class AreaMusicMap
    {
        readonly Dictionary<string,string> rooms=new(StringComparer.Ordinal);
        readonly List<(string prefix,string id)> lands=new();
        readonly string menu;

        internal AreaMusicMap(MusicTrackDefinition[] tracks)
        {
            foreach(var track in tracks)
            {
                rooms.Add(track.Key,track.id);
                if(track.RoomOnly)continue;
                if(string.IsNullOrEmpty(track.levelPrefix))menu=track.id;
                else lands.Add((track.levelPrefix,track.id));
                foreach(var other in track.additionalLevels)lands.Add((other,track.id));
            }
            lands.Sort((a,b)=>b.prefix.Length.CompareTo(a.prefix.Length));
        }

        public string Select(string level,RoomFile room,out string unknown)
        {
            unknown=null;
            if(level==null)return menu;
            if(room!=null && room.Options.TryGetValue("music",out var key))
            {
                if(string.IsNullOrEmpty(key))return null;
                if(rooms.TryGetValue(key,out var id))return id;
                unknown=$"{level}, комната {room.Template}, music={key}";
                return null;
            }
            foreach(var item in lands)
                if(level.StartsWith(item.prefix,StringComparison.Ordinal))return item.id;
            unknown=level;
            return null;
        }
    }
}
