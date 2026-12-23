using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PhoenixAuthoring
    {
        public static void Generate()
        {
            const string asset="Assets/Remains/Art/Phoenix.png";
            const string prefab="Assets/Remains/Resources/"+CampaignCast.Folder+"Phoenix.prefab";
            string source=Path.Combine(ContentPackage.Directory,"images","sprite","29","29_sprPhoenix.png");
            File.Copy(source,asset,true);
            AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceUpdate);
            var importer=(TextureImporter)AssetImporter.GetAtPath(asset);
            importer.GetSourceTextureWidthAndHeight(out int width,out int height);
            if(width!=121*11 || height!=121)throw new InvalidDataException($"Лист sprPhoenix {width}×{height}, ожидалось 11 кадров 121×121.");
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit=50;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.filterMode=FilterMode.Bilinear;
            importer.mipmapEnabled=false;
            importer.alphaIsTransparency=true;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
#pragma warning disable 618
            importer.spritesheet=Enumerable.Range(0,11).Select(i=>new SpriteMetaData {
                name="phoenix_"+i.ToString("00"),rect=new Rect(i*121,0,121,121),
                alignment=(int)SpriteAlignment.Custom,pivot=new Vector2(76f/121,49f/121)}).ToArray();
#pragma warning restore 618
            importer.SaveAndReimport();
            var frames=AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Sprite>().OrderBy(f=>f.name,StringComparer.Ordinal).ToArray();
            if(frames.Length!=11)throw new InvalidDataException("Нет полного набора кадров sprPhoenix.");
            var model=new GameObject("Phoenix");
            try
            {
                model.layer=ExplorationMemory.ActorLayer;
                var sprite=model.AddComponent<SpriteRenderer>();
                sprite.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Remains/Art/CampaignCast/Cast.mat");
                sprite.sortingOrder=RoomTerrainView.FrontSpriteOrder+1;
                sprite.sprite=frames[0];
                model.AddComponent<PhoenixView>().Configure(sprite,frames.Skip(1).ToArray());
                if(!sprite.sharedMaterial || !PrefabUtility.SaveAsPrefabAsset(model,prefab))
                    throw new InvalidOperationException("Не сохранён жар-феникс "+prefab);
                Debug.Log($"PhoenixAuthoring PASS: {frames.Length} кадров, опора {frames[0].pivot}.");
            }
            finally{UnityEngine.Object.DestroyImmediate(model);}
        }
    }
}
