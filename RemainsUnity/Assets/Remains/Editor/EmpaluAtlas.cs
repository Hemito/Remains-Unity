using System;
using System.IO;
using System.Linq;
using Remains.Content;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Keep source cells and animation metadata intact. Packed rects are visual only.
    [Serializable]
    internal sealed class EmpaluAtlas
    {
        internal const string Folder="Assets/Remains/Art/Empalu/";
        [Serializable] public sealed class Frame
        {
            public string name;
            public int x,y,width,height,px,py;
            public Rect Rect=>new Rect(x,y,width,height);
            public Vector2 Pivot=>new Vector2((float)px/width,(float)py/height);
        }

        public string id,model;
        public int size,scale,width,height;
        public Frame[] frames;
        [NonSerialized] public Texture2D Texture;

        public static EmpaluAtlas Find(AtlasActorArtwork data)
        {
            const string creatures="Original/Creatures/";
            string key=data.resource;
            string unit=key=="Original/Raider/raider5"?"raider5":
                key.StartsWith(creatures,StringComparison.Ordinal) && key.EndsWith("/sheet",StringComparison.Ordinal)
                ?key.Substring(creatures.Length,key.Length-creatures.Length-6):null;
            if(unit==null)return null;
            var path=Folder+unit;
            if(!File.Exists(path+".json") && !File.Exists(path+".png"))return null;
            var bank=JsonUtility.FromJson<EmpaluAtlas>(File.ReadAllText(path+".json"));
            bank.Texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path+".png");
            if(bank.id!=unit || bank.scale!=4 || bank.size!=data.cellWidth || bank.size!=data.cellHeight ||
               bank.Texture==null || bank.Texture.width!=bank.width || bank.Texture.height!=bank.height ||
               !Mathf.Approximately(data.pivotX,.5f) || !Mathf.Approximately(data.pivotY*bank.size,10) ||
               bank.frames.Length!=data.clips.Sum(c=>c.count))
                throw new InvalidDataException("Проверьте размер и привязки атласа "+path);
            int index=0;
            foreach(var clip in data.clips)
            for(int i=0;i<clip.count;i++)
            {
                var f=bank.frames[index++];
                if(f.name!=clip.pose+":"+i || f.x<0 || f.y<0 || f.Rect.xMax>bank.width || f.Rect.yMax>bank.height ||
                   f.px<=0 || f.py<=0 || f.px>=f.width || f.py>=f.height)
                    throw new InvalidDataException($"Ошибочная область {path}, {clip.pose}:{i}.");
            }
            return bank;
        }

        public void Verify(AtlasSpriteAsset asset)
        {
            int index=0;
            var data=asset.CreateDefinition();
            foreach(var clip in data.clips)
            {
                var sprites=asset.Frames(clip.pose);
                var bounds=asset.OpaqueVerticalBounds(clip.pose);
                for(int i=0;i<sprites.Length;i++)
                {
                    var sprite=sprites[i];var f=frames[index++];
                    if(!AssetDatabase.Contains(sprite) || sprite.texture!=Texture || sprite.rect!=f.Rect ||
                       sprite.pixelsPerUnit!=data.pixelsPerUnit*scale || bounds[i].x>=bounds[i].y ||
                       (sprite.pivot-new Vector2(f.px,f.py)).sqrMagnitude>.0001f)
                        throw new InvalidDataException($"Неверная привязка Empalu {id}, {clip.pose}:{i}.");
                }
            }
        }

        public static void Bake()
        {
            var paths=Directory.GetFiles(Folder,"*.json").OrderBy(p=>p).ToArray();
            if(paths.Length!=24)throw new InvalidDataException($"Ожидалось 24 атласа Empalu, найдено {paths.Length}.");
            int total=0;
            foreach(var path in paths)
            {
                string unit=Path.GetFileNameWithoutExtension(path);
                total+=Build("Creatures/"+unit);
            }
            Build("Raider");
            Debug.Log($"Empalu PASS — моделей {paths.Length}, уникальных кадров {total}, проверен дополнительный атлас рейдера.");
            AtlasAssetChecks.Run();
            CreatureChecks.Run();
        }

        private static int Build(string relative)
        {
            var asset=AssetDatabase.LoadAssetAtPath<AtlasSpriteAsset>("Assets/Remains/Resources/Original/"+relative+"/artwork.asset");
            var bank=Find(asset.CreateDefinition())??throw new InvalidDataException("Нет атласа "+relative);
            var ids=asset.CreateDefinition().clips.SelectMany(c=>asset.Frames(c.pose)).Select(LocalId).ToArray();
            AtlasSpriteAssetEditor.Rebuild(asset);
            bank.Verify(asset);
            if(!ids.SequenceEqual(asset.CreateDefinition().clips.SelectMany(c=>asset.Frames(c.pose)).Select(LocalId)))
                throw new InvalidDataException("Изменились ссылки на кадры "+relative);
            return bank.frames.Length;
        }

        private static long LocalId(Sprite sprite)
        {
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string _,out long id))
                throw new InvalidDataException("Нет ID у спрайта "+sprite.name);
            return id;
        }
    }

    internal sealed class EmpaluTextureImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith(EmpaluAtlas.Folder,StringComparison.Ordinal))return;
            var importer=(TextureImporter)assetImporter;
            importer.textureType=TextureImporterType.Default;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.maxTextureSize=4096;
            importer.textureCompression=TextureImporterCompression.Compressed;
            importer.filterMode=FilterMode.Bilinear;
            importer.mipmapEnabled=false;
            importer.alphaIsTransparency=true;
            importer.wrapMode=TextureWrapMode.Clamp;
        }
    }
}
