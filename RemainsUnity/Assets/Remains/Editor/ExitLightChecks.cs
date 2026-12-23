using System;
using System.Linq;
using Remains.Content;
using Remains.Presentation;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ExitLightChecks
    {
        public static void Run()
        {
            Check("begin","room_3_2","UTfoZOKHmFsFGqpG",20);
            Check("thunder","room_3_2_1","fPyT1GVz5xu0T5oJ",36);
        }

        public static void CheckLevel(FactoryLevelRoot root)
        {
            var level=new FactoryTemplateLevel(root);
            var room=level.Rooms.Single(r=>r.Template.Decor.Any(d=>d.Type=="remains:decor:exit_light"));
            var item=room.Template.Decor.Single(d=>d.Type=="remains:decor:exit_light");
            var rules=RoomLightingTable.Read(level.Lighting.text,level.Lighting.name);
            var absorption=RoomLightScene.Absorption(level.Grid,RoomGeometryBuilder.Build(level.Grid,level.Definitions),
                5,rules.BeamTransmittance,LightRules.MaxObjectTexelAbsorption,rules.BeamHeight);
            int w=absorption.GetLength(0),h=absorption.GetLength(1);
            var seeds=DecorLightZones.Raster(room,item,level.Definitions.Require(item.Type,item.Id),.2f,w,h);
            var open=seeds.Where(p=>absorption[p.Index%w,p.Index/w]<GridLightField.OpaqueThreshold).ToArray();
            float peak=open.Max(p=>p.Radiance.g);
            var brightest=seeds.OrderByDescending(p=>p.Radiance.g).First();
            float wall=absorption[brightest.Index%w,brightest.Index/w];
            Debug.Log($"ExitLight grid {room.Template.Template}, точек {open.Length}/{seeds.Length}, пик {peak}, поглощение справа {wall}.");
            if(peak<.5f || open.Length<seeds.Length/2)
                throw new InvalidOperationException("Свет маски перекрыт в "+room.Template.Template);
        }

        static void Check(string land,string name,string placement,int bottom)
        {
            var catalog=FactoryCatalogAsset.ForLand(land);
            var file=catalog.Templates[$"remains:{land}:{name}"];
            var light=RoomLightingTable.Read(catalog.Lighting.text,catalog.Lighting.name);
            var decor=file.Decor.Single(d=>d.Id==placement);
            if(light.Lamps.ContainsKey(decor.Type) || light.RadianceResolution!=10)
                throw new InvalidOperationException($"Выход {file.Template}: лишняя лампа или изменена плотность сетки.");
            const int w=216,h=120;
            foreach(bool mirror in new[]{false,true})
            {
                var room=new TemplateLevelRoom(3,2,file,default,new Vector2(2,2),mirror);
                var zones=DecorLightZones.Build(new[]{room},catalog.Definitions,.2f,w,h);
                var seeds=zones[$"3,2:{Array.IndexOf(file.Decor.ToArray(),decor)}"];
                // 40 × 28 точек с отступом 10. У BackObj с mirr=0 светлый край остаётся справа.
                int left=mirror?10:162;
                int Index(int x,int y)=>(bottom+10+y)*w+left+x;
                float At(int x,int y)=>seeds.Single(s=>s.Index==Index(x,y)).Radiance.r;
                if(seeds.Any(s=>s.Index%w<left || s.Index%w>=left+40 || s.Index/w<bottom+10 ||
                    s.Index/w>=bottom+38 || s.Radiance.r!=s.Radiance.g || s.Radiance.b!=s.Radiance.g) ||
                    Mathf.Abs(At(39,22)-.79703f)>.0001f || Mathf.Abs(At(26,22)-.36380f)>.0001f ||
                    Mathf.Abs(At(20,13)-.26153f)>.0001f || Mathf.Abs(At(39,0)-.30946f)>.0001f)
                    throw new InvalidOperationException($"Маска 622 в {file.Template}, отражение {mirror}.");
                var field=new GridLightField(w,h,.2f,new float[w*h]);
                field.Solve(seeds);
                float peak=field.Pixels[Index(39,22)].r;
                if(peak<.77f || peak>.81f || field.Pixels[Index(5,22)].r>=peak*.5f)
                    throw new InvalidOperationException($"Свет у выхода {file.Template}, отражение {mirror}, пик {peak}.");
                Debug.Log($"ExitLight PASS {file.Template}, отражение {mirror}, точек {seeds.Length}, пик {peak}.");
            }
        }
    }
}
