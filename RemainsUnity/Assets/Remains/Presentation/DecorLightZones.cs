using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Presentation
{
    // texture1, back_lcolor_l (642), frames 1..10. The alpha mask falls off linearly
    // from the centre of the ellipse. Placement supplies its size and opacity.
    internal static class DecorLightZones
    {
        static readonly Color32[] palette={
            new(255,255,255,255),new(255,0,0,255),new(255,140,0,255),new(255,255,0,255),
            new(196,255,0,255),new(0,255,51,255),new(0,255,233,255),new(0,149,255,255),
            new(201,0,255,255),new(255,123,239,255)
        };

        internal static void Install(ITemplateLevel root,LevelGridFill fill)
        {
            var scene=fill.CoarseScene;
            var zones=Build(root.Rooms,root.Definitions,scene.Texel,scene.Width,scene.Height);
            if(zones.Count>0)fill.SetZones(zones);
        }

        internal static Dictionary<string,GridLightSeed[]> Build(IReadOnlyList<TemplateLevelRoom> rooms,
            RoomDefinitionCatalog definitions,float texel,int columns,int rows)
        {
            var zones=new Dictionary<string,GridLightSeed[]>(StringComparer.Ordinal);
            foreach(var room in rooms)
            {
                var file=room.Template;
                for(int i=0;i<file.Decor.Count;i++)
                {
                    var item=file.Decor[i];
                    var definition=definitions.Require(item.Type,file.Template);
                    if(definition.Art is not ("lcolor" or "exit_light"))continue;
                    var seeds=Raster(room,item,definition,texel,columns,rows);
                    if(seeds.Length>0)zones.Add($"{room.X},{room.Y}:{i}",seeds);
                }
            }
            return zones;
        }

        internal static GridLightSeed[] Raster(TemplateLevelRoom room,RoomDecor item,RoomDefinition definition,
            float texel,int columns,int rows)
        {
            var file=room.Template;
            float Param(string key,double original)=>(float)(RoomSpriteLayout.DecorParameter(item.Params,key)??original);
            bool exit=definition.Art=="exit_light";
            float width=Param("w",1),height=Param("h",1),opacity=Param("a",definition.Alpha);
            float frame=Param("fr",exit?1:definition.DecorFrame);
            if(exit)
            {
                if(definition.DecorWidth!=10 || definition.DecorHeight!=7 || definition.Mirror!=0 || frame!=1)
                    throw new FormatException($"Изменилась маска выхода {file.Template}/{item.Id}, размер {definition.DecorWidth}×{definition.DecorHeight}, кадр {frame}.");
                width*=definition.DecorWidth;
                height*=definition.DecorHeight;
            }
            if(!(width>0 && height>0 && opacity>=0 && opacity<=1 && frame>=1 && frame<=palette.Length && frame==(int)frame))
                throw new FormatException($"Световая зона {file.Template}/{item.Id} ({item.Type}), размер {width}×{height}, кадр {frame}, яркость {opacity}.");
            if(opacity==0)return Array.Empty<GridLightSeed>();
            float left=room.Mirror?file.Width-item.X-width:item.X;
            var radius=new Vector2(width,height)*(.5f*(float)file.Cell/texel);
            var centre=(room.Offset+new Vector2(left+width*.5f,item.Y+1-height*.5f)*(float)file.Cell)/texel;
            Color color=palette[(int)frame-1];
            // BackObj: при mirr=0 смещается весь прямоугольник, градиент не разворачивается.
            var corner=centre-new Vector2(radius.x,-radius.y);
            var seeds=new List<GridLightSeed>();
            int x0=Mathf.Max(0,Mathf.FloorToInt(centre.x-radius.x)),x1=Mathf.Min(columns,Mathf.CeilToInt(centre.x+radius.x));
            int y0=Mathf.Max(0,Mathf.FloorToInt(centre.y-radius.y)),y1=Mathf.Min(rows,Mathf.CeilToInt(centre.y+radius.y));
            for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++)
            {
                float dx=(x+.5f-centre.x)/radius.x,dy=(y+.5f-centre.y)/radius.y;
                float weight=exit?ExitOpacity((x+.5f-corner.x)/(2*radius.x),(corner.y-y-.5f)/(2*radius.y)):
                    1-Mathf.Sqrt(dx*dx+dy*dy);
                if(weight>0)seeds.Add(new GridLightSeed(y*columns+x,color*(opacity*weight)));
            }
            if(seeds.Count==0)Debug.LogWarning($"Световая зона {file.Template}/{item.Id} ({item.Type}) не покрывает ячеек сетки {columns}×{rows}, центр {centre}, полуоси {radius}.");
            return seeds.ToArray();
        }

        // texture1, back_exit_light_l (623), фигура 622. Прямоугольник в твипах,
        // матрица радиального градиента Flash с исходным радиусом 16384.
        static float ExitOpacity(float u,float v)
        {
            if(u<0 || u>=1 || v<0 || v>=1)return 0;
            float dx=(8000*u-7979)/(16384*.47801208f);
            float dy=(5600*v-1100)/(16384*.6100464f);
            float ratio=255*Mathf.Sqrt(dx*dx+dy*dy);
            return (ratio<85?Mathf.Lerp(204,94,(ratio-2)/83):Mathf.Lerp(94,0,(ratio-85)/170))/255;
        }
    }
}
