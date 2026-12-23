using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // One approved sheet per equipped design. Source frames still drive poses and emission masks.
    internal sealed class WeaponArtworkSet
    {
        const string Folder="Presentation/WeaponArt/";
        [Serializable] private sealed class Manifest { public Entry[] entries; }
        [Serializable] private sealed class Entry
        {
            public string id,version,rest;
            public int width,height;
            public Frame[] frames;
            [NonSerialized] public WeaponArtworkSet loaded;
        }
        [Serializable] private sealed class Frame
        {
            public string key;
            public int x,y,w,h;
            public float px,py;
        }
        private static Dictionary<string,Entry> catalog;
        private readonly Dictionary<string,Sprite> frames=new(StringComparer.Ordinal);
        private readonly HashSet<string> reported=new(StringComparer.Ordinal);
        private readonly Entry entry;
        private readonly Texture2D sheet;
        private int users;

        internal static WeaponArtworkSet Prepare(string rest)
        {
            if(string.IsNullOrEmpty(rest) || !Application.isPlaying) return null;
            if(catalog==null)
            {
                var asset=GameAssets.Load<TextAsset>(Folder+"manifest");
                if(!asset) throw new InvalidOperationException("Нет списка проверенного оружия "+Folder+"manifest");
                var map=new Dictionary<string,Entry>(StringComparer.Ordinal);
                foreach(var e in JsonUtility.FromJson<Manifest>(asset.text).entries) map.Add(e.rest,e);
                catalog=map;
            }
            // An unapproved weapon only has its original design.
            if(!catalog.TryGetValue(rest,out var entry))return null;
            entry.loaded??=new WeaponArtworkSet(entry);
            entry.loaded.users++;
            return entry.loaded;
        }
        internal void Release()
        {
            if(--users>0)return;
            entry.loaded=null;
            foreach(var frame in frames.Values)UnityEngine.Object.Destroy(frame);
            Resources.UnloadAsset(sheet);
        }
        private WeaponArtworkSet(Entry entry)
        {
            this.entry=entry;
            var id=entry.id;
            sheet=GameAssets.Load<Texture2D>(Folder+"w"+id);
            if(!sheet || sheet.width!=entry.width || sheet.height!=entry.height)
                throw new InvalidOperationException($"Нет атласа оружия {id} версии {entry.version} размером {entry.width}×{entry.height}");
            foreach(var f in entry.frames)
            {
                var rect=new Rect(f.x,sheet.height-f.y-f.h,f.w,f.h);
                var sprite=Sprite.Create(sheet,rect,new Vector2(f.px/f.w,1-f.py/f.h),400f,0,SpriteMeshType.FullRect);
                sprite.name="WeaponArt/"+id+"/"+f.key;
                frames.Add(f.key,sprite);
            }
        }
        internal Sprite Select(string key,Sprite original)
        {
            if(!EnvironmentGraphics.Updated)return original;
            if(key!=null && frames.TryGetValue(key,out var sprite))return sprite;
            if(reported.Add(key))Debug.LogWarning($"Оружие {entry.id}, кадр {key} отсутствует в атласе. Показан оригинал {original.name}.");
            return original;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()=>catalog=null;
    }
}
