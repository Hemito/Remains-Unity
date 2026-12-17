using System.Collections.Generic;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class RoomMeshLifetime : MonoBehaviour
    {
        public readonly List<Mesh> Meshes=new();
        public readonly Dictionary<string,Material> Materials=new();
        public readonly List<Texture2D> Textures=new();
        private readonly List<System.Action<bool>> bindings=new();
        internal void BindTerrain(Material material,string id)
        {
            if(!EnvironmentGraphics.Terrain.TryGetValue(id,out var style))return;
            var texture=material.GetTexture("_MaterialTex");
            var origin=material.GetVector("_MaterialOrigin");
            float density=material.GetFloat("_TexelsPerMeter");
            void Apply(bool updated)
            {
                if(style.file=="beam")
                {
                    if(updated)material.EnableKeyword("REMAINS_BEAM");
                    else material.DisableKeyword("REMAINS_BEAM");
                }
                var selected=updated?EnvironmentGraphics.Texture(style.file):texture;
                material.SetTexture("_MaterialTex",selected);
                material.SetVector("_MaterialOrigin",updated?new Vector4(0,style.origin,0,0):origin);
                material.SetFloat("_TexelsPerMeter",updated?selected.width/style.period:density);
            }
            bindings.Add(Apply);
            if(!isActiveAndEnabled)return;
            if(bindings.Count==1)EnvironmentGraphics.Changed+=Refresh;
            Apply(EnvironmentGraphics.Updated);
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
