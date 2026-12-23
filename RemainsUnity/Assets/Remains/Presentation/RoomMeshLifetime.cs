using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    [ExecuteAlways]
    public sealed class RoomMeshLifetime : MonoBehaviour
    {
        public readonly List<Mesh> Meshes=new();
        public readonly Dictionary<string,Material> Materials=new();
        public readonly List<Texture2D> Textures=new();
        private readonly List<System.Action<bool>> bindings=new();
        internal void BindTerrain(Material material,string id,Texture2D texture,Vector4 origin,float density)
        {
            // A headless player has no shader properties to read back. Keep the authored values.
            if(texture==null)throw new System.InvalidOperationException($"Нет текстуры рельефа {id} для материала {material.name}.");
            material.SetTexture("_MaterialTex",texture);
            material.SetVector("_MaterialOrigin",origin);
            material.SetFloat("_TexelsPerMeter",density);
            if(!EnvironmentTerrain.Tiles.TryGetValue(id,out var style))return;
            // The approved sheets may change aspect ratio on import. Keep both original world
            // periods and the same grid origin, including across adjacent backdrop meshes.
            var mapping=style.WorldWidth>0?new Vector4(0,style.WorldTop,0,0):
                new Vector4(origin.x,origin.y,density*style.Cycles/texture.width,density*style.CyclesY/texture.height);
            string keyword=style.File=="beam"?"REMAINS_BEAM":style.WorldWidth>0?null:
                style.Glass?"REMAINS_GLASS":style.Strip.y>0?"REMAINS_STRIP":"REMAINS_TILE";
            if(style.Strip.y>0)material.SetVector("_MaterialStrip",style.Strip);
            void Apply(bool updated)
            {
                if(keyword!=null)
                {
                    if(updated)material.EnableKeyword(keyword);
                    else material.DisableKeyword(keyword);
                }
                if(style.Glass)material.SetTexture("_GlassMask",updated?texture:null);
                var selected=updated?EnvironmentGraphics.Texture(style.File):texture;
                material.SetTexture("_MaterialTex",selected);
                material.SetVector("_MaterialOrigin",updated?mapping:origin);
                material.SetFloat("_TexelsPerMeter",updated && style.WorldWidth>0?selected.width/style.WorldWidth:density);
            }
            Bind(Apply);
        }
        internal void BindFront(Material material,Sprite sprite,string file,bool mirror)
        {
            var uv=new EnvironmentArtwork(file,new Rect(0,0,1,1)).Transform(sprite);
            if(mirror){uv.x=-uv.x;uv.z=1-uv.z;}
            material.SetVector("_UpdatedUV",uv);
            Bind(updated=>
            {
                material.SetTexture("_UpdatedTex",updated?EnvironmentGraphics.Texture(file):null);
                if(updated)material.EnableKeyword("REMAINS_UPDATED");
                else material.DisableKeyword("REMAINS_UPDATED");
            });
        }
        private void Bind(System.Action<bool> apply)
        {
            bindings.Add(apply);
            if(!isActiveAndEnabled)return;
            if(bindings.Count==1)EnvironmentGraphics.Changed+=Refresh;
            apply(EnvironmentGraphics.Updated);
        }
        private void Refresh()
        {
            foreach(var apply in bindings)apply(EnvironmentGraphics.Updated);
        }
        private void OnEnable()
        {
            if(bindings.Count==0)return;
            EnvironmentGraphics.Changed+=Refresh;
            Refresh();
        }
        private void OnDisable()
        {
            EnvironmentGraphics.Changed-=Refresh;
            foreach(var apply in bindings)apply(false);
        }
        private void OnDestroy()
        {
            foreach(var mesh in Meshes) if(mesh!=null) {if(Application.isPlaying) Destroy(mesh);else DestroyImmediate(mesh);}
            foreach(var texture in Textures) if(texture!=null) {if(Application.isPlaying) Destroy(texture);else DestroyImmediate(texture);}
            foreach(var material in Materials.Values) if(material!=null) {if(Application.isPlaying) Destroy(material);else DestroyImmediate(material);}
        }
    }
}
