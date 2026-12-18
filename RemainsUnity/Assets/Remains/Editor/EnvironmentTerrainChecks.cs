using System;
using System.Collections.Generic;
using System.IO;
using Remains.Content;
using Remains.Presentation;
using Remains.RoomFormat;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class EnvironmentTerrainChecks
    {
        private const string Root="Assets/Remains/Rooms/Original/";

        public static void Run()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Проверка тайлов предназначена для Edit Mode.");
            bool updated=EnvironmentGraphics.Updated,quick=EnvironmentGraphics.Quick;
            var parent=new GameObject("Проверка тайлов");
            try
            {
                var art=AssetDatabase.LoadAssetAtPath<RoomTileArtAsset>(RoomTileArtAuthoring.AssetPath);
                var definitions=RoomDefinitionCatalog.Read(File.ReadAllText(Root+"definitions.json"),"definitions.json");
                var lands=RoomLandCatalog.Read(File.ReadAllText(Root+"lands.json"),"lands.json");
                const string path=Root+"plant/biblioteka.room.json";
                var room=RoomSerializer.Read(File.ReadAllText(path),path);
                // Include all approved fills even if this particular template does not use them.
                var samples=new List<(RoomFile,Vector2)>();
                foreach(string id in EnvironmentTerrain.Tiles.Keys)
                {
                    if(!id.StartsWith("texture:",StringComparison.Ordinal))continue;
                    var sample=new RoomFile {Template=room.Template,Width=1,Height=1};
                    sample.Options["backwall"]=id.Substring("texture:".Length);
                    samples.Add((sample,Vector2.right*samples.Count));
                }
                Require(samples.Count==73 && EnvironmentTerrain.Tiles.Count==75,"неполный набор текстур и лестниц");
                EnvironmentGraphics.Set(false,true,false);
                var view=RoomTerrainView.Build(room,definitions,lands,art,Vector2.zero,0,parent.transform,samples);
                var materials=view.GetComponent<RoomMeshLifetime>().Materials;
                Check(materials,art,false);
                Require(EnvironmentGraphics.Toggle(),"не удалось включить обновлённые текстуры");
                Check(materials,art,true);
                view.SetActive(false);
                Check(materials,art,false);
                view.SetActive(true);
                Check(materials,art,true);
                EnvironmentGraphics.Set(false,false,false);
                Check(materials,art,false);
                Debug.Log("Тайлы: PASS — 73 материала, лестницы с выходом слева и справа, смена оформления и возврат в комнату.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
                EnvironmentGraphics.Set(updated,quick,false);
            }
        }

        private static void Check(Dictionary<string,Material> materials,RoomTileArtAsset art,bool updated)
        {
            foreach(var pair in EnvironmentTerrain.Tiles)
            {
                string id=pair.Key;
                var style=pair.Value;
                if(!id.StartsWith("texture:",StringComparison.Ordinal))continue;
                var m=materials[id+"|фон"];
                var texture=m.GetTexture("_MaterialTex");
                Require(texture==(updated?EnvironmentGraphics.Texture(style.File):art.Texture(id)),id+" — привязка");
                var wrap=id=="texture:tMetalRust" || id=="texture:tShelf"?TextureWrapMode.Mirror:TextureWrapMode.Repeat;
                if(updated)Require(texture.wrapModeU==wrap && texture.wrapModeV==(id=="texture:tOrn"?TextureWrapMode.Mirror:wrap),id+" — повтор");
                Require(m.IsKeywordEnabled("REMAINS_BEAM")== (updated && id=="texture:tShelf"),id+" — балка");
                Require(m.IsKeywordEnabled("REMAINS_STRIP")== (updated && style.Strip.y>0),id+" — полоса");
                Require(m.IsKeywordEnabled("REMAINS_GLASS")== (updated && id is "texture:tWindows" or "texture:tSteklo" or "texture:tTower"),id+" — окна");
                Require(m.IsKeywordEnabled("REMAINS_TILE")== (updated && style.WorldWidth==0 && style.Strip.y==0 && !style.Glass),id+" — заливка");
                if(!updated || style.WorldWidth>0)continue;
                var source=art.Manifest.Art[id];
                var mapping=m.GetVector("_MaterialOrigin");
                Require(Mathf.Approximately(mapping.z*source.Width,50*(id switch {"texture:tFloor"=>4,"texture:tFloorMetal"=>8,"texture:tSetka"=>2,_=>1})) &&
                    Mathf.Approximately(mapping.w*source.Height,id=="texture:tSetka"?100:50),id+" — масштаб");
                if(id=="texture:tSetka")
                    Require(m.GetVector("_MaterialStrip")==new Vector4(1196,706,314,627)/1254f,id+" — границы звена");
                if(style.Glass)Require(m.GetTexture("_GlassMask")==art.Texture(id),id+" — маска проёмов");
            }
            for(int i=1;i<=4;i++)
            {
                string key="front:"+i;
                var m=materials[key];
                var tile=EnvironmentTerrain.Tiles["front:"+((i-1)%2+1)];
                Require(m.IsKeywordEnabled("REMAINS_UPDATED")==updated &&
                    m.GetTexture("_UpdatedTex")== (updated?EnvironmentGraphics.Texture(tile.File):null),key+" — секция лестницы");
                Require((m.GetVector("_UpdatedUV").x<0)==(i>2),key+" — направление ступеней");
            }
        }

        private static void Require(bool condition,string context)
        {
            if(!condition)throw new InvalidOperationException("Ошибка проверки оформления тайлов: "+context);
        }
    }
}
