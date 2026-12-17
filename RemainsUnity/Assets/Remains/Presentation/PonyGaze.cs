using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // Keep the eye opening fixed. Only the texture coordinates of the pupil move.
    internal static class PonyGaze
    {
        private static Material material;
        internal static bool IsPupilMaterial(Material candidate)=>material && candidate==material;
        private static readonly int Mask=Shader.PropertyToID("_EyeMask");
        private static readonly int U=Shader.PropertyToID("_EyeU"),V=Shader.PropertyToID("_EyeV");

        internal static void Prepare()
        {
            if(material!=null)return;
            var pupil=GameAssets.Load<Texture2D>("Original/Pony/202");
            if(pupil==null)throw new InvalidOperationException("Нет текстуры зрачка Original/Pony/202.");
            material=WorldArtworkMaterial.Create(pupil);
            material.hideFlags=HideFlags.HideAndDontSave;
            material.EnableKeyword("REMAINS_PUPIL");
        }

        internal static void Apply(PonyRenderPart white,PonyRenderPart pupil,Vector2 offset,
            MeshFilter filter,MeshRenderer renderer,MaterialPropertyBlock block)
        {
            var p=pupil.points;
            Vector2 x=p[1]-p[0],y=p[2]-p[0];
            float det=x.x*y.y-y.x*x.y;
            if(Mathf.Abs(det)<1e-8f)throw new InvalidOperationException("Вырожденная геометрия зрачка "+pupil.sourcePath);
            var w=white.points;
            Vector4 Row(Vector2 axis,float shift)=>new(
                Vector2.Dot(axis,w[1]-w[0]),Vector2.Dot(axis,w[2]-w[0]),Vector2.Dot(axis,w[0]-p[0])+shift,0);
            renderer.GetPropertyBlock(block);
            block.SetTexture(Mask,white.material.mainTexture);
            // Shape 202 spans 576 x 735 twips. Flash Y increases downwards.
            block.SetVector(U,Row(new Vector2(y.y,-y.x)/det,-offset.x*20/576));
            block.SetVector(V,Row(new Vector2(-x.y,x.x)/det,offset.y*20/735));
            filter.sharedMesh=white.mesh;
            renderer.sharedMaterial=material;
            renderer.SetPropertyBlock(block);
        }
    }
}
