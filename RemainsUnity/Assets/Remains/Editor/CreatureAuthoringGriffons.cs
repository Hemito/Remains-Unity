using System;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static partial class CreatureAuthoring
    {
        // visualGrifArm1..5, bounds and named child emit in twips. Sheet images exported at 2x.
        static (Vector2 pivot,Vector2 emit) ArmGeometry(string id)
        {
            (int left,int top,int x,int y)=id switch
            {
                "merc1"=>(207,132,326,299),
                "merc2"=>(216,197,346,219),
                "merc3"=>(207,200,359,204),
                "merc4" or "merc5"=>(207,147,359,204),
                _=>throw new ArgumentException("Нет крепления оружия грифона "+id)
            };
            return (new Vector2(left,top)/10f,new Vector2(x,-y)/(20*PixelsPerMetre));
        }

        static void AttachArm(string id,string folder,AtlasActorVisual visual,SpriteRenderer body)
        {
            string path=folder+"/arm.png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            if(importer==null)throw new InvalidOperationException("Нет изображения лапы грифона "+path);
            importer.GetSourceTextureWidthAndHeight(out int w,out int h);
            var pivot=ArmGeometry(id).pivot;
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Single;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.spritePixelsPerUnit=2*PixelsPerMetre;
            importer.alphaIsTransparency=true;
            importer.mipmapEnabled=false;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            var settings=new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType=SpriteMeshType.FullRect;
            settings.spriteAlignment=(int)SpriteAlignment.Custom;
            settings.spritePivot=new Vector2(pivot.x/w,1-pivot.y/h);
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if(!sprite)throw new InvalidOperationException("Ошибка импорта "+path);
            var arm=new GameObject("Лапа").AddComponent<SpriteRenderer>();
            arm.transform.SetParent(visual.transform,false);
            arm.sprite=sprite;
            arm.sortingOrder=body.sortingOrder+1;
            var materialPath=PrefabFolder+"/"+id+"-arm.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(!material)
            {
                material=WorldArtworkMaterial.Create(sprite.texture);
                AssetDatabase.CreateAsset(material,materialPath);
            }
            arm.sharedMaterial=material;
            visual.SetArm(arm);
        }
    }
}
