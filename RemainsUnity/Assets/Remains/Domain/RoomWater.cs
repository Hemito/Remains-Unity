using System;
using UnityEngine;

namespace Remains.Domain
{
    public enum WaterDepth { Dry, Shallow, Swimming }

    // Same top-down cell rows for physics and presentation. No per-actor saved water flags.
    public sealed class RoomWater
    {
        private readonly string[] rows;
        public readonly float Cell;
        public int Width=>rows[0].Length;
        public int Height=>rows.Length;

        private RoomWater(string[] source,float cell){rows=(string[])source.Clone();Cell=cell;}
        public static RoomWater Create(string[] source,float cell)
        {
            if(source==null || source.Length==0 || !float.IsFinite(cell) || cell<=0)
                throw new ArgumentException("Некорректная сетка воды.");
            bool wet=false;
            foreach(string row in source)
            {
                if(row==null || row.Length!=source[0].Length)throw new ArgumentException("Неверная ширина слоя воды.");
                wet|=row.Contains('~');
            }
            return wet?new RoomWater(source,cell):null;
        }

        public bool Wet(int x,int y)=>x>=0 && x<Width && y>=0 && y<Height && rows[Height-1-y][x]=='~';
        public bool AtSurface(Vector2 feet,float height)
        {
            int x=Mathf.FloorToInt(feet.x/Cell);
            return Wet(x,Mathf.FloorToInt((feet.y+height*.5f)/Cell)) &&
                !Wet(x,Mathf.FloorToInt((feet.y+height)/Cell));
        }

        public WaterDepth Sample(Vector2 feet,float height)
        {
            int x=Mathf.FloorToInt(feet.x/Cell);
            if(Wet(x,Mathf.FloorToInt((feet.y+height*.75f)/Cell)))return WaterDepth.Swimming;
            return height>Cell && Wet(x,Mathf.FloorToInt((feet.y+height*.25f)/Cell))?WaterDepth.Shallow:WaterDepth.Dry;
        }
    }
}
