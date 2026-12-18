using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    // One entry per approved sheet. A mirrored ladder reuses its opposite edge.
    public static class EnvironmentTerrain
    {
        public readonly struct Tile
        {
            public readonly string File;
            public readonly float WorldWidth,WorldTop;
            public readonly int Cycles,CyclesY;
            public readonly Vector4 Strip;
            public readonly bool Glass;

            // Stand strips are measured from the top of an unscaled sheet, before Unity import.
            public Tile(string file,float worldWidth=0,float worldTop=0,int top=0,int height=0,int sheet=1,int cycles=1,bool glass=false,
                int cyclesY=1,int left=0,int width=0)
            {
                File=file;
                WorldWidth=worldWidth;
                WorldTop=worldTop;
                CyclesY=cyclesY;
                Strip=new Vector4(1f-(float)top/sheet,(float)height/sheet,(float)left/sheet,width>0?(float)width/sheet:1);
                Cycles=cycles;
                Glass=glass;
            }
        }

        public static readonly IReadOnlyDictionary<string,Tile> Tiles=new Dictionary<string,Tile>(StringComparer.Ordinal)
        {
            ["texture:tMetalRust"]=new("wall",5.6f,9.6f),
            ["texture:tKlep"]=new("floor",.8f),
            ["texture:tShelf"]=new("beam",3.2f),
            ["texture:tEncl3"]=new("Terrain/tEncl3"),
            ["texture:tRivets"]=new("Terrain/tRivets"),
            ["texture:tMetalPlates2"]=new("Terrain/tMetalPlates2"),
            ["texture:tStConcrete"]=new("Terrain/tStConcrete"),
            ["texture:tTiles"]=new("Terrain/tTiles"),
            ["texture:tDirt"]=new("Terrain/tDirt"),
            ["texture:tMarble"]=new("Terrain/tMarble"),
            ["texture:tBackWall"]=new("Terrain/tBackWall"),
            ["texture:tCave"]=new("Terrain/tCave"),
            ["texture:tConcreteDirt"]=new("Terrain/tConcreteDirt"),
            ["texture:tMossy"]=new("Terrain/tMossy"),
            ["texture:tLeaking"]=new("Terrain/tLeaking"),
            ["texture:tSteklo"]=new("Terrain/tSteklo",glass:true),
            ["texture:tVent"]=new("Terrain/tVent"),
            ["texture:tShtuk"]=new("Terrain/tShtuk"),
            ["texture:tDirt2"]=new("Terrain/tDirt2"),
            ["texture:tMbase"]=new("Terrain/tMbase"),
            ["texture:tSetka"]=new("Terrain/tSetka",top:58,height:706,sheet:1254,cycles:2,cyclesY:2,left:314,width:627),
            ["texture:tOrn"]=new("Terrain/tOrn"),
            ["texture:tWindows"]=new("Terrain/tWindows",glass:true),
            ["texture:tCloud"]=new("Terrain/tCloud"),
            ["texture:tWoodBeam"]=new("Terrain/tWoodBeam",top:486,height:124,sheet:1060),
            ["texture:tCanBeam"]=new("Terrain/tCanBeam",top:318,height:124,sheet:724),
            ["texture:tKlep3"]=new("Terrain/tKlep3"),
            ["texture:tFloorMetal"]=new("Terrain/tFloorMetal",cycles:8),
            ["texture:tFloor"]=new("Terrain/tFloor",top:351,height:66,sheet:724,cycles:4),
            ["texture:tRoofFloor"]=new("Terrain/tRoofFloor",top:272,height:180,sheet:724),
            ["texture:tBorder"]=new("Terrain/tBorder"),
            ["texture:tMWall2"]=new("Terrain/tMWall2",top:186,height:358,sheet:724),
            ["texture:tMetal"]=new("Terrain/tMetal"),
            ["texture:tBaseMetal"]=new("Terrain/tBaseMetal"),
            ["texture:tRust"]=new("Terrain/tRust"),
            ["texture:tSuperCon"]=new("Terrain/tSuperCon"),
            ["texture:tConcrete"]=new("Terrain/tConcrete"),
            ["texture:tConcreteD"]=new("Terrain/tConcreteD"),
            ["texture:tCracked"]=new("Terrain/tCracked"),
            ["texture:tConcreteMoss"]=new("Terrain/tConcreteMoss"),
            ["texture:tConRough"]=new("Terrain/tConRough"),
            ["texture:tStones"]=new("Terrain/tStones"),
            ["texture:tRock"]=new("Terrain/tRock"),
            ["texture:tBuild"]=new("Terrain/tBuild"),
            ["texture:tRoof"]=new("Terrain/tRoof"),
            ["texture:tCanBrick"]=new("Terrain/tCanBrick"),
            ["texture:tBrick2"]=new("Terrain/tBrick2"),
            ["texture:tWood"]=new("Terrain/tWood"),
            ["texture:tKaf"]=new("Terrain/tKaf"),
            ["texture:tConPlates"]=new("Terrain/tConPlates"),
            ["texture:tBrick"]=new("Terrain/tBrick"),
            ["texture:tMetalPlates"]=new("Terrain/tMetalPlates"),
            ["texture:tWoodPlanks"]=new("Terrain/tWoodPlanks"),
            ["texture:tRustPlates"]=new("Terrain/tRustPlates"),
            ["texture:tBase"]=new("Terrain/tBase"),
            ["texture:tBlocks"]=new("Terrain/tBlocks"),
            ["texture:tCanTiles"]=new("Terrain/tCanTiles"),
            ["texture:tCloudBeam"]=new("Terrain/tCloudBeam"),
            ["texture:tConBeam"]=new("Terrain/tConBeam",top:461,height:112,sheet:992),
            ["texture:tDarkMetal"]=new("Terrain/tDarkMetal"),
            ["texture:tDarkPlates"]=new("Terrain/tDarkPlates"),
            ["texture:tDarkRivets"]=new("Terrain/tDarkRivets"),
            ["texture:tEncl1"]=new("Terrain/tEncl1"),
            ["texture:tKlep2"]=new("Terrain/tKlep2"),
            ["texture:tLightPlate"]=new("Terrain/tLightPlate"),
            ["texture:tMetalVert"]=new("Terrain/tMetalVert"),
            ["texture:tMoss"]=new("Terrain/tMoss"),
            ["texture:tPipes"]=new("Terrain/tPipes"),
            ["texture:tPlates2"]=new("Terrain/tPlates2"),
            ["texture:tSkol"]=new("Terrain/tSkol"),
            ["texture:tStPlates"]=new("Terrain/tStPlates"),
            ["texture:tStShelf"]=new("Terrain/tStShelf"),
            ["texture:tTower"]=new("Terrain/tTower",glass:true),
            ["front:1"]=new("Terrain/front1"),
            ["front:2"]=new("Terrain/front2"),
        };

        internal static string FrontSource(string id)=>id switch
        {
            "front:3"=>"front:1",
            "front:4"=>"front:2",
            _=>id
        };
    }
}
