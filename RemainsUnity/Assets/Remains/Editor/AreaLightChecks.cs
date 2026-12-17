using System;
using System.IO;
using Remains.Presentation;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Editor
{
    public static class AreaLightChecks
    {
        public static void Run()
        {
            int affected=0;
            foreach(string name in new[]{"plant/arkhiv","plant/arkhiv_1","plant/arsenal","plant/diagon","plant/logovo",
                "plant/medblok","plant/otdykh","plant/prokhody2","prob/doors","prob/lair"})
            {
                string path="Assets/Remains/Rooms/Original/"+name+".room.json";
                var file=RoomSerializer.Read(File.ReadAllText(path),path);
                var grid=new FactoryGrid {Level=file};
                grid.Rooms.Add(new FactoryRoomPlacement {Cell=new FactoryCell(),Template=file});
                var absorption=new float[file.Width*8,file.Height*8];
                AreaLightAbsorption.Apply(grid,10,absorption);
                for(int x=0;x<file.Width;x++)
                for(int y=0;y<file.Height;y++)
                {
                    if(absorption[x*8,y*8]==0) continue;
                    affected++;
                    CheckTransmission(absorption,x*8,y*8,8,name=="prob/lair"?.8:.75);
                }
            }
            if(affected!=271)throw new InvalidOperationException($"Области tileop: ожидалась 271 свободная клетка, получено {affected}.");
            var template=new RoomFile {Width=6,Height=4};
            var area=new RoomObject {Type="remains:obj:area",Id="mirror",X=0,Y=1};
            area.Params.Add("tileop","0.25");template.Objects.Add(area);
            var composed=new RoomFile {Width=10,Height=8};
            var placed=new FactoryGrid {Level=composed};
            placed.Rooms.Add(new FactoryRoomPlacement {Column=1,Row=1,Cell=new FactoryCell {Mirror=true},Template=template});
            foreach(int n in new[]{4,8,16})
            {
                var walls=new float[10*n,8*n];
                AreaLightAbsorption.Apply(placed,n*5/4,walls);
                for(int x=0;x<10;x++)
                for(int y=0;y<8;y++)
                    CheckTransmission(walls,x*n,y*n,n,x>=5 && x<=6 && y>=4 && y<=5?.75:1);
            }
            area.Params["tileop"]="NaN";
            try {AreaLightAbsorption.Apply(placed,10,new float[80,64]);}
            catch(FormatException)
            {
                Debug.Log("Области tileop: PASS — 10 шаблонов, 271 клетка, зеркальная комната, три разрешения и отклонение NaN.");
                return;
            }
            throw new InvalidOperationException("Принята неверная прозрачность области.");
        }
        private static void CheckTransmission(float[,] walls,int x,int y,int size,double expected)
        {
            double value=1;
            for(int j=0;j<size;j++)value*=1.0-walls[x,y+j];
            if(!(Math.Abs(value-expected)<1e-5))
                throw new InvalidOperationException($"Пропускание в {x},{y}: {value} вместо {expected}.");
        }
    }
}
