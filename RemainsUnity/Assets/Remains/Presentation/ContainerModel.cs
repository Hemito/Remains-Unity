using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Presentation
{
    // One sheet per approved design. Every instance shares the material and cropped sprites.
    [Serializable]
    internal sealed class ContainerModel
    {
        private const string Path="Presentation/ContainerModels/";
        [Serializable] private sealed class Catalog { public ContainerModel[] entries; }
        [Serializable] internal sealed class Region { public string role;public int x,y,w,h; }
        public string name,kind,version;
        public float W,H,axisX,axisY,span,rise,depth,angle;
        public int width,height;
        public Region[] regions;
        private static Dictionary<string,ContainerModel> models;
        private Dictionary<string,Sprite> faces;
        private Texture2D texture;
        internal Material Material {get;private set;}
        internal static Material Mask {get;private set;}
        private int users;

        internal static bool Find(string id,out ContainerModel model)
        {
            if(models==null)
            {
                var asset=GameAssets.Load<TextAsset>(Path+"manifest");
                if(!asset)throw new InvalidOperationException("Отсутствует реестр моделей "+Path+"manifest");
                var items=new Dictionary<string,ContainerModel>(StringComparer.Ordinal);
                foreach(var entry in JsonUtility.FromJson<Catalog>(asset.text).entries)
                    items.Add(entry.name,entry);
                models=items;
            }
            return models.TryGetValue(id,out model);
        }
        internal Sprite Face(string role)=>faces.TryGetValue(role,out var face)?face:
            throw new InvalidOperationException($"Нет поверхности {role} для {name}, {version}.");

        internal void Acquire()
        {
            if(users>0){users++;return;}
            texture=GameAssets.Load<Texture2D>(Path+name);
            if(!texture || texture.width!=width || texture.height!=height)
                throw new InvalidOperationException($"Атлас {Path}{name} отсутствует или не соответствует размеру {width}×{height}.");
            faces=new Dictionary<string,Sprite>();
            foreach(var region in regions)
            {
                var rect=new Rect(region.x,height-region.y-region.h,region.w,region.h);
                if(kind=="double" && region.role=="front")
                {
                    rect.width/=2;
                    Add("left",rect);rect.x+=rect.width;Add("right",rect);
                }
                else Add(region.role,rect);
            }
            Material=WorldArtworkMaterial.Create(texture);
            // Preserve the authored sprite for glow, selection, physics and the light occluder.
            if(!Mask){Mask=WorldArtworkMaterial.CreateForSpriteRenderer();Mask.color=Color.clear;}
            users=1;
            void Add(string key,Rect rect)
            {
                var sprite=Sprite.Create(texture,rect,new Vector2(.5f,.5f),1,0,SpriteMeshType.FullRect);
                sprite.name=name+"/"+key;faces.Add(key,sprite);
            }
        }
        internal void Release()
        {
            if(--users>0)return;
            foreach(var sprite in faces.Values)Object.Destroy(sprite);
            faces=null;Object.Destroy(Material);Material=null;
            Resources.UnloadAsset(texture);texture=null;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset(){models=null;Mask=null;}
    }
}
