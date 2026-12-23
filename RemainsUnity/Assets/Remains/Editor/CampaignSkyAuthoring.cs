using System;
using UnityEditor;
using UnityEngine;
using Remains.Presentation;

namespace Remains.Editor
{
    // Remains 1.04 Graphic Update, DLC/texture.swf, JPEG ids 81, 84, 87, 90, 93, 101, 104.
    public static class CampaignSkyAuthoring
    {
        public static void Generate()
        {
            foreach(var id in SkyLight.Horizons)
            {
                string path="Assets/Remains/Resources/Presentation/CampaignSkies/"+id;
                var importer=AssetImporter.GetAtPath(path+".jpg") as TextureImporter;
                if(importer==null)throw new InvalidOperationException("Нет изображения "+path);
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Single;
                importer.npotScale=TextureImporterNPOTScale.None;
                importer.mipmapEnabled=false;
                importer.wrapMode=TextureWrapMode.Clamp;
                importer.maxTextureSize=2048;
                importer.SaveAndReimport();
                var obj=new GameObject(id);
                try
                {
                    var renderer=obj.AddComponent<SpriteRenderer>();
                    renderer.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path+".jpg");
                    renderer.sortingOrder=RoomTerrainView.BackdropOrder-1;
                    renderer.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(
                        "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");
                    if(renderer.sprite==null || renderer.sharedMaterial==null ||
                        PrefabUtility.SaveAsPrefabAsset(obj,path+".prefab")==null)
                        throw new InvalidOperationException("Ошибка подготовки фона "+path);
                }
                finally{UnityEngine.Object.DestroyImmediate(obj);}
            }
            Debug.Log("CampaignSkies PASS");
        }
    }
}
