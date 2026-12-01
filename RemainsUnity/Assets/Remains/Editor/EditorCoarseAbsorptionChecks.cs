using System;
using System.Collections.Generic;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class EditorCoarseAbsorptionChecks
    {
        public static void RunBatch()
        {
            try{Run();EditorApplication.Exit(0);}
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            OddSizeAndDoors();Locality();
            Debug.Log("CPU-поглощение coarse: PASS — точное GPU-совпадение RHalf, нечётная сетка, частичная непрозрачность, пересечения, открытие/закрытие, перемещение/удаление и локальный индекс.");
        }
        private static void OddSizeAndDoors()
        {
            var walls=new float[9,7];
            for(int y=0;y<7;y++)for(int x=0;x<9;x++)walls[x,y]=((x+3*y)%6) switch
            {0=>0,1=>.013f,2=>.4f,3=>.98499f,4=>.991f,_=>1};
            var origin=new Vector2(-.13f,-.17f);
            using var fine=new LevelLightScene(walls,origin,20,Array.Empty<LevelLightScene.ObjectSprite>());
            var all=new RectInt(0,0,5,4);var input=GridLightTexture.ReadAbsorption(fine,2,all,true);
            var coarseWalls=new float[5,4];
            for(int y=0;y<4;y++)for(int x=0;x<5;x++)coarseWalls[x,y]=input[y*5+x];
            using var scene=new LevelLightScene(coarseWalls,origin,10,Array.Empty<LevelLightScene.ObjectSprite>());
            using var map=new CoarseAbsorptionMap(scene,input);
            var cpu=new float[20];map.Patch(cpu,all);Equal(scene,cpu,"база нечётного fine");
            Rect At(float x,float y,float w,float h)=>new Rect(origin.x+x*.1f,origin.y+y*.1f,w*.1f,h*.1f);
            LevelLightScene.Door Door(string id,Rect rect,double opacity,bool blocks=true)=>new(id,rect,opacity,blocks);
            var a=At(.31f,.22f,2.1f,3.1f);var b=At(1.71f,.61f,2.7f,1.8f);var edge=At(4.4f,3.4f,1.2f,1.3f);
            Apply(new[]{Door("a",a,.01)},"частичная .01");
            int revisions=map.IndexRebuilds;
            Apply(new[]{Door("a",a,.4)},"частичная .4");
            Apply(new[]{Door("a",a,.99)},"частичная .99");
            Apply(new[]{Door("a",a,1)},"стена");
            Apply(new[]{Door("a",a,.4,false)},"открытие");
            Apply(new[]{Door("a",a,.4)},"закрытие");
            Require(map.IndexRebuilds==revisions,"Изменение opacity/Blocks пересобрало индекс границ.");
            Apply(new[]{Door("a",a,.4),Door("b",b,.8),Door("edge",edge,.3)},"пересечение/край");
            Apply(new[]{Door("a",a,.4,false),Door("b",b,.8),Door("edge",edge,.3)},"открытие перекрытой двери");
            Apply(new[]{Door("a",At(-.4f,1.2f,1.8f,1.3f),.4),Door("b",b,.8),Door("edge",edge,.3)},"перемещение old/new");
            Require(map.IndexRebuilds==revisions,"Перемещение пересобрало полный индекс вместо локального обновления.");
            Apply(new[]{Door("edge",edge,.3)},"удаление перекрытий");
            Apply(Array.Empty<LevelLightScene.Door>(),"удаление всех");
            Apply(new[]{Door("outside",At(7,6,1,1),.4)},"добавление за сценой");
            Apply(new[]{Door("outside",At(.3f,.7f,1,1),.4)},"снаружи внутрь");
            Apply(new[]{Door("outside",At(7,6,1,1),.4)},"изнутри наружу");
            Apply(Array.Empty<LevelLightScene.Door>(),"удаление за сценой");
            Require(map.IndexRebuilds==revisions,"Переход границ сцены пересобрал полный индекс.");
            for(int i=0;i<cpu.Length;i++)Require(cpu[i]==GridLightTexture.TransformAbsorption(Mathf.HalfToFloat(Mathf.FloatToHalf(input[i])),1),
                "Удаление не восстановило неизменяемую базу: "+i);
            void Apply(LevelLightScene.Door[] doors,string label)
            {
                var before=(float[])cpu.Clone();var changedIds=new List<string>();var rectangleIds=new List<string>();var dirty=scene.SetDoors(doors,rectangleIds,changedIds);
                Require(rectangleIds.Count==dirty.Count,label+": нарушены пары ID/rectangle.");
                map.DoorsChanged(changedIds);
                var touched=new bool[cpu.Length];
                foreach(var rect in dirty)
                {
                    map.Patch(cpu,rect);
                    Require(map.LastPatchedTexels==rect.width*rect.height,"CPU-патч вышел за dirty rectangle.");
                    for(int y=rect.yMin;y<rect.yMax;y++)for(int x=rect.xMin;x<rect.xMax;x++)touched[y*scene.Width+x]=true;
                }
                for(int i=0;i<cpu.Length;i++)if(!touched[i])Require(cpu[i]==before[i],label+": изменён нетронутый тексель "+i);
                Equal(scene,cpu,label);
                var full=new float[cpu.Length];map.Patch(full,all);
                for(int i=0;i<cpu.Length;i++)Require(cpu[i]==full[i],label+": local != full, texel="+i);
            }
        }
        private static void Locality()
        {
            const int width=129,height=7;
            using var scene=new LevelLightScene(new float[width,height],Vector2.zero,10,Array.Empty<LevelLightScene.ObjectSprite>());
            var doors=new List<LevelLightScene.Door>{new("near",new Rect(.1f,.1f,.1f,.4f),.4,true)};
            for(int i=0;i<200;i++)doors.Add(new LevelLightScene.Door("far"+i,new Rect(10+i%20*.1f,.1f,.1f,.4f),.7,true));
            scene.SetDoors(doors,null);
            using var map=new CoarseAbsorptionMap(scene,new float[width*height]);
            var cpu=new float[width*height];map.Patch(cpu,new RectInt(0,0,width,height));
            int builds=map.IndexRebuilds;doors[0]=new LevelLightScene.Door("near",doors[0].Bounds,.2,false);
            var ids=new List<string>();var dirty=scene.SetDoors(doors,null,ids);map.DoorsChanged(ids);
            foreach(var rect in dirty)map.Patch(cpu,rect);
            Require(map.LastQueriedDoors==1,"Локальная дверь запросила дальние двери: "+map.LastQueriedDoors);
            Require(map.IndexRebuilds==builds,"Открытие пересобрало spatial index.");
            Equal(scene,cpu,"локальный индекс 201 двери");
            doors[0]=new LevelLightScene.Door("near",new Rect(1.1f,.1f,.1f,.4f),.4,true);
            dirty=scene.SetDoors(doors,null,ids);map.DoorsChanged(ids);
            foreach(var rect in dirty)map.Patch(cpu,rect);
            Require(map.IndexRebuilds==builds && map.LastQueriedDoors==1,"Перемещение не осталось локальным.");
            Equal(scene,cpu,"локальное перемещение 201 двери");
            doors.RemoveAt(0);dirty=scene.SetDoors(doors,null,ids);map.DoorsChanged(ids);
            foreach(var rect in dirty)map.Patch(cpu,rect);
            Require(map.IndexRebuilds==builds && map.LastQueriedDoors==0,"Удаление пересобрало индекс/оставило старый ID.");
            Equal(scene,cpu,"локальное удаление 201 двери");
            doors.Add(new LevelLightScene.Door("new",new Rect(.1f,.1f,.1f,.4f),.2,true));
            dirty=scene.SetDoors(doors,null,ids);
            bool missingRejected=false;
            try{map.Patch(cpu,dirty[0]);}catch(InvalidOperationException error){missingRejected=error.Message.Contains("DoorsChanged");}
            Require(missingRejected,"Пропущенное уведомление скрыто полной пересборкой индекса.");
            bool incompleteRejected=false;
            try{map.DoorsChanged(Array.Empty<string>());}catch(InvalidOperationException){incompleteRejected=true;}
            Require(incompleteRejected,"Неполное уведомление изменения bounds принято.");
            map.DoorsChanged(ids);foreach(var rect in dirty)map.Patch(cpu,rect);
            Require(map.IndexRebuilds==builds && map.LastQueriedDoors==1,"Добавление не осталось локальным.");
            Equal(scene,cpu,"локальное добавление после диагностированного пропуска");
            Require(map.CpuBytes>=width*height*2 && map.EstimatedIndexBytes>0,"Не учтена CPU-память базы/индекса.");
        }
        private static void Equal(LevelLightScene scene,float[] cpu,string label)
        {
            var gpu=GridLightTexture.ReadAbsorption(scene,1,new RectInt(0,0,scene.Width,scene.Height));
            for(int i=0;i<cpu.Length;i++)Require(BitConverter.SingleToInt32Bits(cpu[i])==BitConverter.SingleToInt32Bits(gpu[i]),
                $"{label}: CPU/GPU texel={i}, CPU={cpu[i]:R}, GPU={gpu[i]:R}.");
        }
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
