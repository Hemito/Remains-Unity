using System;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // visualSpectre, 4342. Shape 4340 starts at (-132.75,-110.6), osn is at (-4.15,-52.45).
    public static class SpectreAuthoring
    {
        public static void Generate()
        {
            const string path="Assets/Remains/Art/CampaignCast/Spectre.png";
            const string output="Assets/Remains/Resources/Presentation/Effects/Spectre.prefab";
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Single;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.spritePixelsPerUnit=100;
            importer.alphaIsTransparency=true;
            importer.mipmapEnabled=false;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            var settings=new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType=SpriteMeshType.FullRect;
            settings.spriteAlignment=(int)SpriteAlignment.Custom;
            settings.spritePivot=new Vector2(273.8f/448,1-326.1f/504);
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            var obj=new GameObject("Spectre");
            try
            {
                var image=obj.AddComponent<SpriteRenderer>();
                image.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                image.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Remains/Art/CampaignCast/Cast.mat");
                if(!image.sprite || !image.sharedMaterial || image.sprite.rect.size!=new Vector2(448,504) ||
                    !PrefabUtility.SaveAsPrefabAsset(obj,output))
                    throw new InvalidOperationException("Не удалось создать префаб призрака "+output);
                Debug.Log("Spectre prefab PASS");
            }
            finally {UnityEngine.Object.DestroyImmediate(obj);}
        }
    }
}
