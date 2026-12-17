using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Presentation
{
    // One local presentation preference. Neither network state nor collision geometry depends on it.
    public static class EnvironmentGraphics
    {
        private const string Preference="Remains.EnvironmentGraphics";
        private const int DefaultPreference=1|2; // Updated artwork and quick switching.
        private const string Folder="Presentation/StoreKit/";
        private static readonly Dictionary<string,Texture2D> textures=new(StringComparer.Ordinal);
        private static readonly Dictionary<(Material,Sprite,string),Material> variants=new();
        internal static event Action Changed;
        public static bool Updated {get;private set;}
        public static bool Quick {get;private set;}
        public static int TextureCount=>textures.Count;

        // Normalized artwork bounds, measured on the supplied PNG before Unity import.
        private static readonly Dictionary<string,(string file,Rect rect)> artwork=new(StringComparer.Ordinal)
        {
            ["radbarrel"]=("barrel",Region(1049,1499,70,25,909,1458)),
            ["mcrate3"]=("mcrate3",Region(1254,1254,18,12,1218,1229)),
            ["box"]=("box",Region(1254,1254,18,11,1219,1232)),
            ["case"]=("case",Region(1374,1145,9,62,1358,986)),
            ["chest"]=("chest",Region(1536,1024,30,187,1476,582)),
            ["instr1"]=("tools",Region(1536,1024,9,110,1517,750)),
            ["safe"]=("safe",Region(1254,1254,30,29,1195,1195)),
            ["remains:decor:depot"]=("rack",Region(1208,1302,40,11,1128,1266))
        };
        // Same world phase for every room and every tile of the same material.
        internal static readonly Dictionary<string,(string file,float period,float origin)> Terrain=new(StringComparer.Ordinal)
        {
            ["texture:tMetalRust"]=("wall",5.6f,9.6f),
            ["texture:tKlep"]=("floor",.8f,0f),
            ["texture:tShelf"]=("beam",3.2f,0f)
        };
        private static Rect Region(float w,float h,float x,float y,float width,float height)=>new(x/w,y/h,width/w,height/h);
        internal static bool Supports(string id)=>artwork.ContainsKey(id);
        internal static Texture2D Texture(string file)=>textures[file];

        internal static void Initialize()
        {
            int value=PlayerPrefs.GetInt(Preference,DefaultPreference);
            if(value<0 || value>3)
            {
                Debug.LogWarning($"Некорректный параметр {Preference}={value}. Выбрана обновлённая графика с быстрым переключением.");
                value=DefaultPreference;
            }
            Set((value&1)!=0,(value&2)!=0,false);
        }

        public static bool Toggle()
        {
            if(!Quick)return false;
            Set(!Updated,true);return true;
        }

        public static void Set(bool updated,bool quick,bool save=true)
        {
            if(Updated==updated && Quick==quick)return;
            if((updated || quick) && textures.Count==0)
            {
                try
                {
                    foreach(var item in artwork.Values)Load(item.file);
                    foreach(var item in Terrain.Values)Load(item.file);
                }
                catch {Release();throw;}
            }
            Updated=updated;Quick=quick;
            Changed?.Invoke();
            if(!Updated && !Quick)Release();
            if(save && Application.isPlaying)PlayerPrefs.SetInt(Preference,(updated?1:0)|(quick?2:0));
        }

        private static void Load(string file)
        {
            var texture=GameAssets.Load<Texture2D>(Folder+file);
            if(texture==null)throw new InvalidOperationException("Нет текстуры обновлённого окружения "+Folder+file);
            textures.Add(file,texture);
        }

        private static void Release()
        {
            foreach(var material in variants.Values)
                if(Application.isPlaying)Object.Destroy(material);else Object.DestroyImmediate(material);
            variants.Clear();
            foreach(var texture in textures.Values)Resources.UnloadAsset(texture);
            textures.Clear();
        }

        // Keep the source sprite, including its pivot, bounds, animation, shadow and light masks.
        internal static Material Variant(Material source,Sprite sprite,string id)
        {
            var key=(source,sprite,id);
            if(variants.TryGetValue(key,out var result))return result;
            result=new Material(source){name=source.name+" / "+id+" HD"};
            Apply(result,sprite,id,true);
            variants.Add(key,result);
            return result;
        }

        internal static void Apply(Material material,Sprite sprite,string id,bool enabled)
        {
            if(!enabled)
            {
                material.DisableKeyword("REMAINS_UPDATED");
                material.SetTexture("_UpdatedTex",null);
                return;
            }
            var item=artwork[id];
            Rect src=sprite.textureRect;
            Vector2 size=new(sprite.texture.width,sprite.texture.height);
            Vector2 scale=item.rect.size*size/src.size;
            Vector2 offset=item.rect.position-src.position/size*scale;
            material.SetVector("_UpdatedUV",new Vector4(scale.x,scale.y,offset.x,offset.y));
            material.SetTexture("_UpdatedTex",Texture(item.file));
            material.EnableKeyword("REMAINS_UPDATED");
        }
    }
}
