using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;
using Object=UnityEngine.Object;

#if UNITY_EDITOR
[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]
#endif

namespace Remains.Presentation
{
    // One local presentation preference. Neither network state nor collision geometry depends on it.
    public static class EnvironmentGraphics
    {
        internal const string Preference="Remains.EnvironmentGraphics";
        private const int DefaultPreference=1|2; // Updated artwork and quick switching.
        private const string Folder="Presentation/StoreKit/";
        private static readonly Dictionary<string,Texture2D> textures=new(StringComparer.Ordinal);
        private static readonly Dictionary<(Material,Sprite,string),Material> variants=new();
        private static EnvironmentTranslations translations;
        internal static event Action Changed;
        public static bool Updated {get;private set;}
        public static bool Quick {get;private set;}
        public static int TextureCount=>textures.Count;

        // Normalized artwork bounds, measured on the supplied PNG before Unity import.
        private static Dictionary<string,string> itemFrames;
        internal static string ItemFrame(string id)
        {
            _=Artwork;
            return id!=null && itemFrames.TryGetValue(id,out string frame)?frame:null;
        }
        private static Dictionary<string,EnvironmentArtwork> artwork;
        private static Dictionary<string,EnvironmentArtwork> Artwork=>artwork??=ReadArtwork();
        private static Dictionary<string,EnvironmentArtwork> ReadArtwork()
        {
            var frames=new Dictionary<string,EnvironmentArtwork>(StringComparer.Ordinal)
            {
                ["object:radbarrel:1"]=new("barrel",Region(1049,1499,70,25,909,1458)),
                ["object:mcrate3:1"]=new("mcrate3",Region(1254,1254,18,12,1218,1229)),
                ["object:box:1"]=new("box",Region(1254,1254,18,11,1219,1232)),
                ["object:case:1"]=new("case",Region(1374,1145,9,62,1358,986)),
                ["object:chest:1"]=new("chest",Region(1536,1024,30,187,1476,582)),
                ["object:instr1:1"]=new("instr1-1",new Rect(0,0,1,1)),
                ["object:instr1:2"]=new("instr1-2",new Rect(0,0,1,1)),
                ["object:safe:1"]=new("safe",Region(1254,1254,30,29,1195,1195)),
                ["decor:depot:1"]=new("rack",Region(1208,1302,40,11,1128,1266))
            };
            var items=new Dictionary<string,string>(StringComparer.Ordinal);
            EnvironmentArtwork.ReadApproved(frames,"approved-sprites",items);
            EnvironmentArtwork.ReadApproved(frames,"gates");
            itemFrames=items;
            return frames;
        }
        private static Rect Region(float w,float h,float x,float y,float width,float height)=>new(x/w,y/h,width/w,height/h);
        private static string FrameKey(string id)=>id.Contains(':')?id:"object:"+id+":1";
        internal static bool Supports(string id)=>!string.IsNullOrEmpty(id) && Artwork.ContainsKey(FrameKey(id));
        internal static Texture2D ArtworkTexture(string key)=>Texture(Artwork[FrameKey(key)].File);
        internal static Rect ArtworkUV(string key)=>Artwork[FrameKey(key)].UV;
        internal static IEnumerable<string> FrameKeys=>Artwork.Keys;
        internal static Texture2D Texture(string file)=>Translated(file)??textures[file];
        internal static Texture2D Translated(string file)=>translations?.Find(file);
        internal static IReadOnlyList<string> LocalizedFiles=>translations?.Files??Array.Empty<string>();

        private static void LanguageChanged()=>translations.Select(GameLocalization.CurrentLanguage,RefreshLanguage);

        private static void RefreshLanguage()
        {
            // Inactive rooms can reuse these materials later. Keep the instances and their lighting state.
            foreach(var pair in variants)
                pair.Value.SetTexture("_UpdatedTex",ArtworkTexture(pair.Key.Item3));
            StatuetteIcon.Release();
            Changed?.Invoke();
        }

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
                    foreach(var item in Artwork.Values)Load(item.File);
                    foreach(var tile in EnvironmentTerrain.Tiles.Values)Load(tile.File);
                    translations=new EnvironmentTranslations(textures);
                    translations.Select(GameLocalization.CurrentLanguage,null);
                    GameLocalization.Changed+=LanguageChanged;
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
            if(textures.ContainsKey(file))return;
            var texture=GameAssets.Load<Texture2D>(Folder+file);
            if(texture==null)throw new InvalidOperationException("Нет текстуры обновлённого окружения "+Folder+file);
            textures.Add(file,texture);
        }

        private static void Release()
        {
            StatuetteIcon.Release();
            foreach(var material in variants.Values)
                if(Application.isPlaying)Object.Destroy(material);else Object.DestroyImmediate(material);
            variants.Clear();
            GameLocalization.Changed-=LanguageChanged;
            translations?.Release();
            translations=null;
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
            var item=Artwork[FrameKey(id)];
            material.SetVector("_UpdatedUV",item.Transform(sprite));
            material.SetVector("_UpdatedBounds",item.Bounds);
            if(material.HasProperty("_PreserveOutside"))material.SetFloat("_PreserveOutside",id.StartsWith("item:",StringComparison.Ordinal)?1:0);
            if(material.HasProperty("_UpdatedTranspose"))material.SetFloat("_UpdatedTranspose",item.Transpose?1:0);
            material.SetTexture("_UpdatedTex",Texture(item.File));
            material.EnableKeyword("REMAINS_UPDATED");
        }
    }
}
