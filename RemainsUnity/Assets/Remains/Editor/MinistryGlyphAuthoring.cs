using System;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class MinistryGlyphAuthoring
    {
        // visualMagSymbol 2874 at 2x. All frames have the same Flash origin (244.9,224.5) from top left.
        public static void Generate()
        {
            const string output="Assets/Remains/Resources/"+MinistryGlyphView.Asset+".prefab";
            var obj=new GameObject("MinistryGlyph");
            try
            {
                var view=obj.AddComponent<MinistryGlyphView>();
                view.image=obj.AddComponent<SpriteRenderer>();
                view.image.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Remains/Art/CampaignCast/Cast.mat");
                view.frames=new Sprite[MinistryGlyphs.Frames];
                for(int i=0;i<view.frames.Length;i++)
                {
                    string path=$"Assets/Remains/Art/MinistryGlyph/{i+1}.png";
                    var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                    if(!importer)throw new InvalidOperationException("Не найден кадр знака "+path);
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
                    settings.spritePivot=new Vector2(244.9f/480,1-224.5f/468);
                    importer.SetTextureSettings(settings);
                    importer.SaveAndReimport();
                    view.frames[i]=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                }
                view.image.sprite=view.frames[0];
                view.Validate();
                if(!PrefabUtility.SaveAsPrefabAsset(obj,output))
                    throw new InvalidOperationException("Не удалось создать префаб "+output);
                AssetDatabase.SaveAssets();
                Debug.Log("MinistryGlyph generated "+view.frames.Length);
            }
            finally {UnityEngine.Object.DestroyImmediate(obj);}
        }
    }
}
