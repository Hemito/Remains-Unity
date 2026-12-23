using System;
using System.IO;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Inputs are the first frames of the supplied DLC/pfeUI.swf sprites, FFDec at 3x.
    public static class CampaignCastAuthoring
    {
        public static void Generate()=>Generate(false);
        public static void GenerateZebras()=>Generate(true);
        private static void Generate(bool zebrasOnly)
        {
            const string input="Assets/Remains/Art/CampaignCast";
            const string output="Assets/Remains/Resources/"+CampaignCast.Folder;
            if(!AssetDatabase.IsValidFolder(output.TrimEnd('/')))
                AssetDatabase.CreateFolder("Assets/Remains/Resources/Presentation","CampaignCast");
            const string materialPath="Assets/Remains/Art/CampaignCast/Cast.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null)
            {
                material=WorldArtworkMaterial.CreateForSpriteRenderer();
                AssetDatabase.CreateAsset(material,materialPath);
            }
            int count=0;
            foreach(string path in Directory.GetFiles(input,"*.png"))
            {
                string key=Path.GetFileNameWithoutExtension(path);
                // These two images have their own effect prefabs, scales and anchors.
                if(key is "Fetter" or "Spectre")continue;
                bool zebra=key.StartsWith("ZebraResident",StringComparison.Ordinal);
                if(zebrasOnly && !zebra)continue;
                string source=path.Replace('\\','/');
                var importer=(TextureImporter)AssetImporter.GetAtPath(source);
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Single;
                importer.npotScale=TextureImporterNPOTScale.None;
                // visualZebPon.osn.pon, sprite 3478 at 2x, same parent scale as visualStabPon.
                importer.spritePixelsPerUnit=zebra?100f/.54663086f:150;
                importer.maxTextureSize=4096;
                importer.alphaIsTransparency=true;
                importer.mipmapEnabled=false;
                importer.textureCompression=TextureImporterCompression.Uncompressed;
                var settings=new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment=(int)SpriteAlignment.Custom;
                settings.spritePivot=new Vector2(.5f,key switch
                {
                    "Calam"=>67f/455,"CalamEncl"=>28f/375,
                    "Doctor" or "VendorExpl"=>3f/301,"VendorWeapon"=>3f/319,"VendorArmor"=>3f/320,
                    _=>0
                });
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
                var obj=new GameObject(key);
                try
                {
                    bool fixture=key is "Mainframe" or "Comm" or "Autodoc";
                    obj.layer=fixture?ExplorationMemory.DetailLayer:ExplorationMemory.ActorLayer;
                    var image=obj.AddComponent<SpriteRenderer>();
                    image.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(source);
                    image.sharedMaterial=material;
                    image.sortingOrder=fixture?RoomTerrainView.ObjectOrder:RoomTerrainView.FrontSpriteOrder+1;
                    if(image.sprite==null || image.sprite.bounds.size.y<.5f || image.sharedMaterial==null ||
                        PrefabUtility.SaveAsPrefabAsset(obj,output+key+".prefab")==null)
                        throw new InvalidOperationException("Не удалось создать собеседника "+source);
                    count++;
                }
                finally{UnityEngine.Object.DestroyImmediate(obj);}
            }
            int expected=zebrasOnly?7:38;
            if(count!=expected)throw new InvalidOperationException($"Ожидалось {expected} изображений собеседников, найдено {count}");
            Debug.Log("CampaignCast PASS "+count);
        }
    }
}
