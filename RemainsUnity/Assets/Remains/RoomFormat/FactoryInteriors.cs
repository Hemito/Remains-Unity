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

        private readonly FactoryLayout linked;
        internal FactoryInterior(string parent,FactoryLayout layout,FactoryCell entrance,IReadOnlyList<(string front,string back)> doors)
        {
            ParentLevel=parent;Level=parent+":back:1";Entrance=entrance;Doors=doors;linked=layout;
        }

        internal FactoryInterior(string parent,FactoryCell cell,RoomFile front,RoomFile back)
        {
            ParentLevel=parent;
            Entrance=cell;
            Level=FormattableString.Invariant($"{parent}:back:{cell.X},{cell.Y}");
            Doors=InteriorDoors.Pair(front,back);
        }

        public FactoryLayout Layout(FactoryLayout parent)
        {
            return linked??SingleRoom(parent,Entrance,Entrance.Back,Entrance.Mirror);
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
        private readonly HashSet<string> rearExits=new(StringComparer.Ordinal);
        public bool IsRearExit(string door)=>rearExits.Contains(door);
        private readonly Dictionary<string,RoomObject> arrivals=new(StringComparer.Ordinal);
        public bool OneWayArrival(string level,out RoomObject obj)=>arrivals.TryGetValue(level,out obj);
        private void RegisterOneWay(string level,FactoryInterior room,RoomFile front,RoomFile back)
        {
            var obj=InteriorDoors.OneWay(front,back);
            if(obj==null)return;
            arrivals.Add(room.Level,obj);
            levels.Add(ObjectId(level,room.Entrance,obj.Id),room.Level);
        }
        public string DestinationLevel(string door)=>levels[door];
        public IEnumerable<FactoryInterior> Rooms=>rooms.Values;
        public bool TryRoom(string level,out FactoryInterior room)=>rooms.TryGetValue(level,out room);
        public bool TryDestination(string door,out string destination)=>destinations.TryGetValue(door,out destination);

        public static string ObjectId(string level,FactoryCell cell,string local)=>
            FormattableString.Invariant($"{level}:{cell.X},{cell.Y}:{local}");

        // Fixed maps can have passages across neighbouring cells on the back layer.
        private void RegisterLayer(string level,FactoryLayout layout,IReadOnlyDictionary<string,RoomFile> templates)
        {
            var linked=new FactoryLayout {Land=layout.Land,Seed=layout.Seed,GeneratorVersion=layout.GeneratorVersion,
                Width=layout.Width,Depth=layout.Depth,Index=layout.Index};
            var doors=new List<(string front,string back)>();
            FactoryCell entrance=null;
            foreach(var cell in layout.Cells)
            {
                var inner=new FactoryCell {X=cell.X,Y=cell.Y,Entrance=cell,Template=cell.Back??"remains:"+layout.Land+":outside"};
                linked.Cells.Add(inner);
                if(cell.Back==null)continue;
                if(InteriorDoors.OneWay(templates[cell.Template],templates[cell.Back])!=null)entrance=cell;
                if(cell.Template=="remains:"+layout.Land+":outside")continue;
                var exits=new List<RoomObject>();
                foreach(var pair in InteriorDoors.PairLayer(templates[cell.Template],templates[cell.Back],exits))
                {
                    entrance??=cell;
                    doors.Add((ObjectId(level,cell,pair.front),ObjectId(level+":back:1",inner,pair.back)));
                }
                foreach(var exit in exits)
                {
                    string id=ObjectId(level+":back:1",inner,exit.Id);
                    levels.Add(id,level);
                    destinations.Add(id,id+":landing");
                    rearExits.Add(id);
                }
            }
            if(entrance==null)throw new FormatException("На второй слой нет переходов "+level);
            var room=new FactoryInterior(level,linked,entrance,doors);
            rooms.Add(room.Level,room);
            RegisterOneWay(level,room,templates[entrance.Template],templates[entrance.Back]);
            foreach(var pair in doors)Link(level,room.Level,pair.front,pair.back);
        }
        private void Link(string level,string target,string a,string b)
        {
            levels.Add(a,target);
            levels.Add(b,level);
            if(!destinations.TryAdd(a,b) || !destinations.TryAdd(b,a))
                throw new FormatException($"Повтор двери перехода {a} ↔ {b}.");
        }

        public FactoryInteriors(string level,FactoryLayout layout,IReadOnlyDictionary<string,RoomFile> templates,bool linkedLayer=false)
        {
            if(linkedLayer && layout.Cells.Exists(cell=>cell.Back!=null))
            {
                RegisterLayer(level,layout,templates);
                return;
            }
            foreach(var cell in layout.Cells)
            {
                if(cell.Back==null) continue;
                if(!templates.TryGetValue(cell.Template,out var front) || !templates.TryGetValue(cell.Back,out var back))
                    throw new FormatException($"{level} ({cell.X},{cell.Y}): отсутствует шаблон {cell.Template} или {cell.Back}.");
                var room=new FactoryInterior(level,cell,front,back);
                rooms.Add(room.Level,room);
                RegisterOneWay(level,room,front,back);
                var inner=room.Layout(layout).Cell(0,0);
                foreach(var pair in room.Doors)
                {
                    string a=ObjectId(level,cell,pair.front), b=ObjectId(room.Level,inner,pair.back);
                    Link(level,room.Level,a,b);
                }
            }
        }
    }
}
