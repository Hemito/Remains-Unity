using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // Build the UI sheet from the labelled, native-size images produced by ContentExport.
    public static class PipStatusAtlas
    {
        private const int Size=2048, Padding=2, ThoughtSourceSize=1254, PoseSourceSize=200*8;
        private const string ImagePath="Assets/Remains/Presentation/PipStatusArt.png";
        private const string IndexPath="Assets/Remains/Editor/PipStatusArt.json";

        private static string Hash(byte[] bytes)
        {
            using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }

        public static void Install()
        {
            string root=Environment.GetEnvironmentVariable("REMAINS_PIP_STATUS");
            if(string.IsNullOrWhiteSpace(root))
                throw new InvalidOperationException("Укажите в REMAINS_PIP_STATUS каталог экспорта pip-status.");
            var manifest=JObject.Parse(File.ReadAllText(Path.Combine(root,"status.json")));
            var atlas=new Texture2D(Size,Size,TextureFormat.RGBA32,false);
            var tile=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                atlas.SetPixels32(new Color32[Size*Size]);
                var ids=new HashSet<string>(StringComparer.Ordinal);
                int x=Padding,y=Padding,line=0;
                foreach(JObject entry in manifest["entries"])
                {
                    string id=(string)entry["id"];
                    if(string.IsNullOrEmpty(id) || !ids.Add(id))
                        throw new InvalidDataException($"ПипБак: пустой или повторный ID кадра «{id}».");
                    byte[] data=File.ReadAllBytes(Path.Combine(root,(string)entry["file"]));
                    if(Hash(data)!=(string)entry["sha256"] || !tile.LoadImage(data))
                        throw new InvalidDataException($"ПипБак: неверная контрольная сумма или PNG для {id}.");
                    int width=tile.width,height=tile.height;
                    var pixels=tile.GetPixels32();
                    if(!pixels.Any(p=>p.a>0) || !pixels.Any(p=>p.a==0))
                        throw new InvalidDataException($"ПипБак: проверьте альфа-канал {id}.");
                    if(x+width+Padding>Size)
                    {
                        x=Padding;y+=line+2*Padding;line=0;
                    }
                    if(x+width+Padding>Size || y+height+Padding>Size)
                        throw new InvalidDataException($"ПипБак: {id} выходит за границы атласа {Size}.");
                    atlas.SetPixels32(x,y,width,height,pixels);
                    entry["x"]=x;entry["y"]=y;entry["width"]=width;entry["height"]=height;
                    x+=width+2*Padding;line=Math.Max(line,height);
                }
                CheckSkills(ids);
                byte[] png=atlas.EncodeToPNG();
                manifest["atlasSha256"]=Hash(png);
                File.WriteAllBytes(ImagePath,png);
                File.WriteAllText(IndexPath,manifest.ToString().Replace("\r\n","\n")+"\n");
                AssetDatabase.ImportAsset(ImagePath,ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(IndexPath,ImportAssetOptions.ForceSynchronousImport);
            }
            finally
            {
                Object.DestroyImmediate(tile);
                Object.DestroyImmediate(atlas);
            }
            PipDetailsAuthoring.Run();
        }

        private static void CheckSkills(HashSet<string> ids)
        {
            var missing=Content.ProgressionCatalog.Original.SkillIds.Where(id=>!ids.Contains(id)).ToArray();
            if(missing.Length!=0)
                throw new InvalidDataException("ПипБак: отсутствуют иллюстрации навыков "+string.Join(", ",missing));
        }

        private static Texture2D MemoryTexture(string id,string name,int sourceSize)
        {
            string path=$"Assets/Remains/Presentation/{name}.png";
            if(AssetImporter.GetAtPath(path) is not TextureImporter importer || !importer.DoesSourceTextureHaveAlpha())
                throw new InvalidDataException($"ПипБак: для {id} нужна иллюстрация с прозрачностью по пути {path}.");
            importer.GetSourceTextureWidthAndHeight(out int width,out int height);
            if(width!=sourceSize || height!=sourceSize)
                throw new InvalidDataException($"ПипБак: для {id} размер {width}×{height} не соответствует разметке иллюстрации {sourceSize}×{sourceSize}, путь {path}.");
            importer.textureType=TextureImporterType.Default;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.maxTextureSize=256;
            importer.alphaIsTransparency=true;
            importer.mipmapEnabled=false;
            importer.filterMode=FilterMode.Bilinear;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!texture || texture.width!=256 || texture.height!=256)
                throw new InvalidDataException($"ПипБак: ожидается текстура 256×256 для {id}, путь {path}.");
            return texture;
        }

        private static CharacterStatusView.SkillImage MemoryImage(string id,string name) => new()
        {
            id=id,
            texture=MemoryTexture(id,name+"Pose",PoseSourceSize),
            uv=new Rect(0,0,1,1),
            thought=MemoryTexture(id,name,ThoughtSourceSize)
        };

        // Two adjacent UV regions keep the sparkles but exclude the old figure below them.
        private static RawImage ThoughtPart(RawImage part,Transform parent,string name,int top,int width,int height)
        {
            if(!part)part=PipDetailsAuthoring.Child<RawImage>(parent,name);
            const float source=ThoughtSourceSize,scale=.136f;
            part.uvRect=new Rect(0,1-(top+height)/source,width/source,height/source);
            HudElements.Rect(part.rectTransform,new Vector2(-72,6-top*scale),new Vector2(width*scale,height*scale));
            part.color=new Color(1,1,1,.85f);
            part.gameObject.SetActive(false);
            return part;
        }

        internal static void Bind(CharacterStatusView status)
        {
            var manifest=JObject.Parse(File.ReadAllText(IndexPath));
            if(Hash(File.ReadAllBytes(ImagePath))!=(string)manifest["atlasSha256"])
                throw new InvalidDataException("ПипБак: атлас и индекс кадров не совпадают.");
            var texture=PipDetailsAuthoring.Source("PipStatusArt",Size,Size);
            var entries=manifest["entries"].Select(e=>new CharacterStatusView.SkillImage
            {
                id=(string)e["id"],texture=texture,
                uv=new Rect((float)e["x"]/Size,(float)e["y"]/Size,(float)e["width"]/Size,(float)e["height"]/Size)
            }).ToArray();
            CheckSkills(new HashSet<string>(entries.Select(e=>e.id),StringComparer.Ordinal));
            var parent=status.Illustration.transform;
            status.ThoughtTop=ThoughtPart(status.ThoughtTop,parent,"Воспоминание сверху",0,860,414);
            status.ThoughtBottom=ThoughtPart(status.ThoughtBottom,parent,"Воспоминание снизу",414,684,236);
            status.Artwork=entries
                .Append(MemoryImage(ProgressionCatalog.VagueMemory,"PipGoodMemory"))
                .Append(MemoryImage(ProgressionCatalog.GoodMemory,"PipGoodMemory"))
                .Append(MemoryImage(ProgressionCatalog.PerfectMemory,"PipPerfectMemory"))
                .ToArray();
            status.Illustration.texture=texture;
            status.Illustration.uvRect=entries[0].uv;
            Debug.Log($"ПипБак: {status.Artwork.Length} иллюстраций статуса, из них {entries.Length} в клипе {manifest["clip"]}, атлас {Size}×{Size}.");
        }
    }
}
