using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class CaptiveAuthoring
    {
        public static void Generate()
        {
            const string input="Assets/Remains/Art/Captives";
            const string output="Assets/Remains/Resources/"+CaptiveView.Folder;
            if(!AssetDatabase.IsValidFolder(output.TrimEnd('/')))
                AssetDatabase.CreateFolder("Assets/Remains/Resources/Presentation","Captives");
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Remains/Art/CampaignCast/Cast.mat");
            if(material==null)throw new InvalidOperationException("Нет материала для пленников.");
            var variants=Directory.GetFiles(input,"*-0.png").Select(p=>Path.GetFileNameWithoutExtension(p)[..^2]).ToArray();
            if(variants.Length!=12)throw new InvalidOperationException("Ожидалось 12 клеток, получено "+variants.Length);
            foreach(string variant in variants)
            {
                var frames=new Sprite[8];
                for(int i=0;i<frames.Length;i++)
                {
                    string path=$"{input}/{variant}-{i*5}.png";
                    var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                    importer.textureType=TextureImporterType.Sprite;
                    importer.spriteImportMode=SpriteImportMode.Single;
                    importer.npotScale=TextureImporterNPOTScale.None;
                    importer.spritePixelsPerUnit=150;
                    importer.alphaIsTransparency=true;
                    importer.mipmapEnabled=false;
                    importer.textureCompression=TextureImporterCompression.Uncompressed;
                    var settings=new TextureImporterSettings();
                    importer.ReadTextureSettings(settings);
                    settings.spriteAlignment=(int)SpriteAlignment.Custom;
                    // visualCaptive.osn at (-3,-37) relative to the unit's feet.
                    settings.spritePivot=new Vector2(87f/168,23f/210);
                    importer.SetTextureSettings(settings);
                    importer.SaveAndReimport();
                    frames[i]=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if(frames[i]==null || frames[i].rect.size!=new Vector2(504,630))throw new InvalidOperationException(path);
                }
                var obj=new GameObject(variant);
                try
                {
                    obj.layer=ExplorationMemory.DetailLayer;
                    var renderer=obj.AddComponent<SpriteRenderer>();
                    renderer.sprite=frames[0];
                    renderer.sharedMaterial=material;
                    renderer.sortingOrder=RoomTerrainView.ObjectOrder;
                    obj.AddComponent<CaptiveView>().Bind(renderer,frames);
                    if(PrefabUtility.SaveAsPrefabAsset(obj,output+variant+".prefab")==null)
                        throw new InvalidOperationException("Не сохранена клетка "+variant);
                }
                finally{UnityEngine.Object.DestroyImmediate(obj);}
            }
            Debug.Log("CaptiveAuthoring PASS 12 клеток по 8 кадров.");
        }
    }
}
