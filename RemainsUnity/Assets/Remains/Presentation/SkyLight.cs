using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Presentation
{
    // Outdoor rooms receive diffuse daylight in the same grid as lamps. Only
    // exposed cells emit. Interior rooms can receive it through openings.
    internal static class SkyLight
    {
        public static readonly string[] Horizons={"fonClear","fonFire","fonFinalb","fonWay","fonRuins","fonCanter","fonDarkClouds"};
        internal static string Horizon(RoomFile room,RoomLandCatalog lands,List<string> issues)
        {
            if(room.Template.EndsWith(":outside",StringComparison.Ordinal) ||
                lands.Option(room,"backwall",issues)!="sky")return null;
            var id=lands.Option(room,"fon",issues);
            if(id==null)return null;
            if(Array.IndexOf(Horizons,id)>=0)return id;
            issues.Add($"Комната {room.Template}, не подключён горизонт {id}.");
            return null;
        }
        public static void Install(ITemplateLevel root,LevelGridFill fill,RoomLightingTable table,double[] tint)
        {
            var issues=new List<string>();
            foreach(var room in root.Rooms)
            {
                var file=room.Template;
                if(Horizon(file,root.Lands,issues)==null)continue;
                if(!LightRules.TryWindowEmission(table,root.Lands,file,tint,out var light,out var id))
                {
                    issues.Add($"Комната {file.Template}, нет света открытого неба {id}.");
                    continue;
                }
                var bounds=new Rect(fill.WorldRect.position+room.Offset,new Vector2(file.Width,file.Height)*(float)file.Cell);
                fill.AddSky(fill.CoarseScene.Texels(bounds),light);
            }
            foreach(string issue in issues)Debug.LogWarning(issue);
        }

        // Fixed world lattice, also used when only the support of a moved door is rebuilt.
        internal static void Emit(RectInt sky,RectInt area,Color light,int width,float[] absorption,List<GridLightSeed> seeds)
        {
            int left=Math.Max(area.xMin,sky.xMin),bottom=Math.Max(area.yMin,sky.yMin);
            int right=Math.Min(area.xMax,sky.xMax),top=Math.Min(area.yMax,sky.yMax);
            for(int y=bottom+(bottom&1);y<top;y+=2)
                for(int x=left+(left&1);x<right;x+=2)
                {
                    int i=y*width+x;
                    if(absorption[i]<GridLightField.OpaqueThreshold)
                        seeds.Add(new GridLightSeed(i,light*(1-absorption[i])));
                }
        }
    }
}
