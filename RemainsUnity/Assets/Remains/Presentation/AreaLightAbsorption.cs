using System;
using System.Globalization;
using Remains.Content;
using Remains.RoomFormat;

namespace Remains.Presentation
{
    // Area.tileop applies to empty cells. Distribute its optical depth across one cell
    // so increasing the light resolution does not turn a translucent strip into a wall.
    public static class AreaLightAbsorption
    {
        public static void Apply(FactoryGrid grid,int resolution,float[,] walls)
        {
            var level=grid.Level;
            double scale=level.Cell*resolution;
            int Edge(int cell)=>(int)Math.Round(cell*scale);
            if(!(scale>=1) || walls.GetLength(0)!=Edge(level.Width) || walls.GetLength(1)!=Edge(level.Height))
                throw new ArgumentException($"Размер светового поля {level.Template} не соответствует сетке при разрешении {resolution}.");
            bool Occupied(string layer,int x,int row)=>level.Layers.TryGetValue(layer,out var rows) && rows[row][x]!=RoomFile.Empty;
            foreach(var room in grid.Rooms)
            foreach(var area in room.Template.Objects)
            {
                if(area.Type!="remains:obj:area" || !area.Params.TryGetValue("tileop",out var raw)) continue;
                var cells=FactoryMechanismAdapter.AreaCells(room,area);
                int left=room.Column+cells.xMin,bottom=level.Height-room.Row-room.Template.Height+cells.yMin;
                if(!double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out double opacity) ||
                    !(opacity>=0 && opacity<=1) || cells.width<=0 || cells.height<=0 ||
                    cells.xMin<0 || cells.yMin<0 || cells.xMax>room.Template.Width || cells.yMax>room.Template.Height ||
                    left<0 || bottom<0 || left+cells.width>level.Width || bottom+cells.height>level.Height)
                    throw new FormatException($"Некорректная область света {room.Template.Template}, id={area.Id}, tileop={raw}, границы={cells}.");
                float absorption=opacity==1?1:(float)LightRules.ObjectTexelAbsorption(opacity,scale);
                for(int y=bottom;y<bottom+cells.height;y++)
                for(int x=left;x<left+cells.width;x++)
                {
                    int row=level.Height-1-y;
                    if(Occupied(RoomLayers.Solid,x,row) || Occupied(RoomLayers.Platform,x,row) || Occupied(RoomLayers.Stairs,x,row)) continue;
                    int right=Edge(x+1),top=Edge(y+1);
                    for(int i=Edge(x);i<right;i++)
                    for(int j=Edge(y);j<top;j++) walls[i,j]=absorption;
                }
            }
        }
    }
}
