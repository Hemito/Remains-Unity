using System;
using System.Linq;

namespace Remains.RoomFormat
{
    // Location.load multiplies the empty sky limits, leaving the other rooms at native scale.
    // Allocate the arena to the right of the deck. Room IDs and deck world positions stay unchanged.
    public static class SkyGrid
    {
        public static void Expand(FactoryGrid grid,string border)
        {
            var sky=grid.Rooms.Single(p=>p.Template.Options.ContainsKey("sky"));
            var old=sky.Template;
            var outside=grid.Rooms.First(p=>p.Template.Template.EndsWith(":outside",StringComparison.Ordinal));
            var level=grid.Level;
            if(!old.Options.TryGetValue("zoom",out string text) || text!="3" || sky.Cell.Mirror ||
                sky.Row!=0 || sky.Column!=0 || grid.Passages.Count!=0 || old.Decor.Count!=0 || old.Layers.Count!=0 ||
                old.Objects.Any(o=>o.Type!="remains:obj:player" && o.Type!="remains:obj:thunderhead"))
                throw new FormatException($"Неизвестная разметка воздушной арены {old.Template}, увеличение {text}.");
            int width=old.Width*3,height=old.Height*3;
            int extra=height-level.Height;
            if(extra<0)throw new FormatException($"Высота палуб превышает небо {old.Template}.");
            char edge=level.Palettes[RoomLayers.Solid].Single(p=>p.Value==border).Key;
            int start=level.Width;
            var bounds=new bool[start+width,height];
            for(int y=0;y<height;y++)
            {
                for(int x=0;x<start;x++)
                    bounds[x,y]=y<extra || x<grid.StepX && y<grid.StepY+extra || grid.Border[x,y-extra];
            }
            foreach(string layer in level.Layers.Keys.ToArray())
            {
                var before=level.Layers[layer];
                var after=new string[height];
                char fill=layer==RoomLayers.Solid?edge:RoomFile.Empty;
                string blank=new string(RoomFile.Empty,width);
                for(int y=0;y<height;y++)
                {
                    var row=y<extra?new string(fill,start):before[y-extra];
                    if(y<extra+grid.StepY)row=new string(fill,grid.StepX)+row.Substring(grid.StepX);
                    after[y]=row+blank;
                }
                level.Layers[layer]=after;
            }
            var arena=new RoomFile{Template=old.Template,Cell=old.Cell,Width=width,Height=height,Source=old.Source};
            foreach(var pair in old.Options)arena.Options.Add(pair.Key,pair.Value);
            arena.Objects.AddRange(old.Objects);
            foreach(string layer in old.Layers.Keys)
                arena.Layers.Add(layer,Enumerable.Repeat(new string(RoomFile.Empty,width),height).ToArray());
            foreach(var room in grid.Rooms)room.Row+=extra;
            sky.Column=start;sky.Row=0;sky.Template=arena;
            grid.Border=bounds;level.Width=start+width;level.Height=height;
            grid.Arena=sky;grid.Padding=outside;grid.PaddingRows=extra;
        }
    }
}
