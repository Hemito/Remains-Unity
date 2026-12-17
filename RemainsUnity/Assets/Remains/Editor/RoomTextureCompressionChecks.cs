using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class RoomTextureCompressionChecks
    {
        public static void CheckImport()
        {
            foreach(string relative in new[]{"decor/arc-f1.png","objects/aaa-f1.png","textures/fonCanter.png"})
            {
                string path=RoomTileArtPostprocessor.Root+relative;
                var before=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                int width=before.width,height=before.height,mips=before.mipmapCount;
                var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                var pivot=sprite?.pivot;var rect=sprite?.rect;
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                var after=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Debug.Log($"Импорт BC7 {relative}: {after.width}×{after.height}, {after.mipmapCount} уровней, {after.format}.");
                if(after.format!=TextureFormat.BC7 || after.width!=width || after.height!=height ||
                    after.mipmapCount!=mips || sprite?.pivot!=pivot || sprite?.rect!=rect)
                    throw new InvalidDataException("Проверка импорта BC7 не прошла для "+path);
            }
        }

        public static void CheckRoomMips()
        {
            CheckImport();
            CheckPixels();
        }

        public static void CheckPixels()
        {
            foreach(string relative in new[]{"decor/arc-f1.png","objects/aaa-f1.png","textures/fonCanter.png"})
            {
                string path=RoomTileArtPostprocessor.Root+relative;
                var source=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if(source.format!=TextureFormat.BC7)throw new InvalidDataException("Нет BC7 у "+path);
                var original=new Texture2D(2,2,TextureFormat.RGBA32,true);
                var previous=RenderTexture.active;
                try
                {
                    if(!original.LoadImage(File.ReadAllBytes(path)) || original.mipmapCount!=source.mipmapCount)
                        throw new InvalidDataException("Не совпадают уровни "+path);
                    double worst=0;
                    for(int i=0;i<source.mipmapCount;i++)
                    {
                        int w=Math.Max(1,source.width>>i),h=Math.Max(1,source.height>>i);
                        var target=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                        var image=new Texture2D(w,h,TextureFormat.RGBA32,false);
                        try
                        {
                            Graphics.Blit(source,target);RenderTexture.active=target;
                            image.ReadPixels(new Rect(0,0,w,h),0,0);
                            var expected=original.GetPixels32(i);var actual=image.GetPixels32();
                            double delta=0,weight=0;
                            for(int p=0;p<actual.Length;p++)
                            {
                                var a=actual[p];var b=expected[p];
                                double opacity=b.a/255.0;
                                delta+=Math.Abs(a.a-b.a)+opacity*(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b));
                                weight+=1+3*opacity;
                            }
                            double mean=delta/weight;
                            worst=Math.Max(worst,mean);
                            // Very small mips differ with Unity's alpha dilation and mip filtering.
                            int maxError=w*h>=256?12:w*h>=64?18:40;
                            if(mean>maxError)throw new InvalidDataException($"Различие {relative} {w}×{h}: {mean:F2}/255.");
                            if(relative=="decor/arc-f1.png" && i==3 && actual[actual.Length/2].a<230)
                                throw new InvalidDataException("Пропали непрозрачные пиксели арки 30×20.");
                            Debug.Log($"Срез {relative} {w}x{h}: {mean:F2}.");
                        }
                        finally
                        {
                            RenderTexture.active=previous;
                            RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(image);
                        }
                    }
                    Debug.Log($"BC7 GPU {relative}: уровней {source.mipmapCount}, максимальная средняя ошибка {worst:F2}/255.");
                }
                finally{UnityEngine.Object.DestroyImmediate(original);}
            }
        }

        public static void RefreshAlignedTiles()
        {
            int count=0;
            foreach(var entry in TextureSizingPolicy.Entries())
            {
                if(!entry.path.StartsWith(RoomTileArtPostprocessor.Root,StringComparison.Ordinal) ||
                    entry.decision!="compressed-only" || !entry.mipmaps || entry.sourceWidth%4!=0 || entry.sourceHeight%4!=0 ||
                    Mathf.IsPowerOfTwo(entry.sourceWidth) && Mathf.IsPowerOfTwo(entry.sourceHeight))continue;
                AssetDatabase.ImportAsset(entry.path,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(entry.path);
                if(texture==null || texture.format!=TextureFormat.BC7 || texture.width!=entry.sourceWidth ||
                    texture.height!=entry.sourceHeight || texture.mipmapCount<2)
                    throw new InvalidDataException("Не применилось сжатие комнаты "+entry.path);
                count++;
            }
            if(count==0)throw new InvalidDataException("Нет текстур для проверки BC7.");
            CheckPixels();
            Debug.Log($"BC7 импорт PASS: {count} текстур комнат.");
        }

        public static void CheckEncoder()
        {
            foreach(string relative in new[]{"decor/arc-f1.png","objects/aaa-f1.png","textures/fonCanter.png"})
            {
                string path=RoomTileArtPostprocessor.Root+relative;
                var source=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var texture=new Texture2D(2,2,TextureFormat.RGBA32,true);
                try
                {
                    if(!texture.LoadImage(File.ReadAllBytes(path)))throw new InvalidDataException(path);
                    TextureSizingPolicy.CompressRoomMips(texture);
                    Debug.Log($"Проверка BC7 {relative}: {texture.width}×{texture.height}, {texture.mipmapCount} уровней, {texture.format}.");
                    if(texture.format!=TextureFormat.BC7 || texture.width!=source.width || texture.height!=source.height ||
                        texture.mipmapCount!=source.mipmapCount)
                        throw new InvalidDataException($"Формат или геометрия {path}, исходный размер {source.width}×{source.height}, уровней {source.mipmapCount}.");
                }
                finally{UnityEngine.Object.DestroyImmediate(texture);}
            }
        }
    }
}
