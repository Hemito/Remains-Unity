using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // One mapping per source frame. Crops on the stand are measured from the top left.
    internal readonly struct EnvironmentArtwork
    {
        public readonly string File;
        public readonly Rect UV;
        public readonly Vector4 Bounds;
        public readonly bool Transpose;

        public EnvironmentArtwork(string file,Rect region):this(file,region,new Rect(0,0,1,1),false,false,false) {}

        private EnvironmentArtwork(string file,Rect region,Rect target,bool flipX,bool flipY,bool transpose)
        {
            File=file;
            Transpose=transpose;
            Bounds=new Vector4(region.xMin,region.yMin,region.xMax,region.yMax);
            // The stand transposes in image coordinates, reversing both axes in Unity UVs.
            if(transpose)target=new Rect(target.y,target.x,target.height,target.width);
            Vector2 size=region.size/target.size;
            if(flipX || transpose)size.x=-size.x;
            if(flipY || transpose)size.y=-size.y;
            UV=new Rect(region.center-target.center*size,size);
        }

        public Vector4 Transform(Sprite sprite)
        {
            if(sprite==null)return new Vector4(UV.width,UV.height,UV.x,UV.y);
            Rect src=sprite.textureRect;
            Vector2 size=new(sprite.texture.width,sprite.texture.height);
            Vector2 origin=src.position;
            if(Transpose)
            {
                size=new Vector2(size.y,size.x);
                origin=new Vector2(origin.y,origin.x);
            }
            Vector2 scale=UV.size*size/(Transpose?new Vector2(src.height,src.width):src.size);
            Vector2 offset=UV.position-origin/size*scale;
            return new Vector4(scale.x,scale.y,offset.x,offset.y);
        }

        [Serializable] private sealed class Catalog {public Entry[] entries=null;}
        [Serializable] private sealed class Entry
        {
            public string key="",file="",version="";
            public string[] items=null;
            public float[] target=null,region=null;
            public bool flipX=false,flipY=false,transpose=false;
            public Rect Area(float[] values)
            {
                if(values==null || values.Length==0)return new Rect(0,0,1,1);
                if(values.Length!=4 || !(values[0]>=0 && values[0]<values[2] && values[2]<=1 &&
                    values[1]>=0 && values[1]<values[3] && values[3]<=1))
                    throw new InvalidOperationException($"Некорректная область рисунка {key} ({file}).");
                return Rect.MinMaxRect(values[0],1-values[3],values[2],1-values[1]);
            }
        }

        public static void ReadApproved(Dictionary<string,EnvironmentArtwork> frames,string catalogName,Dictionary<string,string> itemFrames=null)
        {
            string path="Presentation/StoreKit/"+catalogName;
            var asset=GameAssets.Load<TextAsset>(path);
            if(asset==null)throw new InvalidOperationException("Не найден каталог "+path);
            var catalog=JsonUtility.FromJson<Catalog>(asset.text);
            if(catalog?.entries==null || catalog.entries.Length==0)throw new InvalidOperationException("Пустой каталог "+path);
            foreach(var e in catalog.entries)
            {
                if(string.IsNullOrEmpty(e.key) || string.IsNullOrEmpty(e.file) || string.IsNullOrEmpty(e.version) ||
                   !frames.TryAdd(e.key,new EnvironmentArtwork(e.file,e.Area(e.region),e.Area(e.target),e.flipX,e.flipY,e.transpose)))
                    throw new InvalidOperationException($"Ошибка привязки {path}: {e.key}, файл «{e.file}», версия {e.version}.");
                if(e.items==null)continue;
                foreach(string id in e.items)
                {
                    if(itemFrames==null || !e.key.StartsWith("item:",StringComparison.Ordinal) ||
                        id==null || !id.StartsWith("item:",StringComparison.Ordinal) || id.Length<=5 ||
                        !itemFrames.TryAdd(id,e.key) || !itemFrames.TryAdd(id.Substring(5),e.key))
                        throw new InvalidOperationException($"Некорректная привязка предмета {id} к {e.key} в {path}.");
                }
            }
        }
    }
}
