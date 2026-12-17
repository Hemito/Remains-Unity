using System;
using System.Collections.Generic;

namespace Remains.RoomFormat
{
    // One instance per parent cell. The world owns the parent layout, including its mirror flag.
    public sealed class FactoryInterior
    {
        public string Level { get; }
        public string ParentLevel { get; }
        public FactoryCell Entrance { get; }
        public IReadOnlyList<(string front,string back)> Doors { get; }

        internal FactoryInterior(string parent,FactoryCell cell,RoomFile front,RoomFile back)
        {
            ParentLevel=parent;
            Entrance=cell;
            Level=FormattableString.Invariant($"{parent}:back:{cell.X},{cell.Y}");
            Doors=InteriorDoors.Pair(front,back);
        }

        public FactoryLayout Layout(FactoryLayout parent)
        {
            return SingleRoom(parent,Entrance,Entrance.Back,Entrance.Mirror);
        }

        public static FactoryLayout SingleRoom(FactoryLayout parent,FactoryCell entrance,string template,bool mirror)
        {
            if(parent.Cell(entrance.X,entrance.Y)!=entrance)
                throw new ArgumentException($"Комната {template} не принадлежит переданной раскладке.");
            var layout=new FactoryLayout
            {
                Land=parent.Land,Index=parent.Index,Seed=parent.Seed,GeneratorVersion=parent.GeneratorVersion,
                Width=1,Depth=1
            };
            layout.Cells.Add(new FactoryCell
            {
                Template=template,Mirror=mirror,Level=entrance.Level,Entrance=entrance,
                MaxLevel=entrance.MaxLevel,Band=entrance.Band
            });
            return layout;
        }
    }

    public sealed class FactoryInteriors
    {
        private readonly Dictionary<string,FactoryInterior> rooms=new(StringComparer.Ordinal);
        private readonly Dictionary<string,string> destinations=new(StringComparer.Ordinal);
        private readonly Dictionary<string,string> levels=new(StringComparer.Ordinal);
        public string DestinationLevel(string door)=>levels[door];
        public IEnumerable<FactoryInterior> Rooms=>rooms.Values;
        public bool TryRoom(string level,out FactoryInterior room)=>rooms.TryGetValue(level,out room);
        public bool TryDestination(string door,out string destination)=>destinations.TryGetValue(door,out destination);

        public static string ObjectId(string level,FactoryCell cell,string local)=>
            FormattableString.Invariant($"{level}:{cell.X},{cell.Y}:{local}");

        public FactoryInteriors(string level,FactoryLayout layout,IReadOnlyDictionary<string,RoomFile> templates)
        {
            foreach(var cell in layout.Cells)
            {
                if(cell.Back==null) continue;
                if(!templates.TryGetValue(cell.Template,out var front) || !templates.TryGetValue(cell.Back,out var back))
                    throw new FormatException($"{level} ({cell.X},{cell.Y}): отсутствует шаблон {cell.Template} или {cell.Back}.");
                var room=new FactoryInterior(level,cell,front,back);
                rooms.Add(room.Level,room);
                var inner=room.Layout(layout).Cell(0,0);
                foreach(var pair in room.Doors)
                {
                    string a=ObjectId(level,cell,pair.front), b=ObjectId(room.Level,inner,pair.back);
                    levels.Add(a,room.Level);
                    levels.Add(b,level);
                    if(!destinations.TryAdd(a,b) || !destinations.TryAdd(b,a))
                        throw new FormatException($"Повтор двери перехода {a} ↔ {b}.");
                }
            }
        }
    }
}
