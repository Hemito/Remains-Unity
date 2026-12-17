using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Content
{
    // Stable appearance IDs 6..14 correspond to Raider1..9 in PonyAnim.fla.
    // The animation bank keeps its original five selectors and source indices.
    public static class RaiderHair
    {
        public const int First=6, Last=14;
        public static int Selector(int style)=>style>=First && style<=Last?1:style;
        private const string Root="Original/Pony/RaiderHair/";
        [Serializable] private sealed class Bank {public Style[] styles;}
        [Serializable] private sealed class Style {public int id;public Layer[] layers;}
        [Serializable] private sealed class Layer {public string name,shape;public float[] corners;}

        private static readonly Dictionary<(int,string),Layer> layers=new();
        private static readonly Dictionary<string,Material> materials=new();
        private static readonly Dictionary<(Layer,Mesh),Mesh> meshes=new();
        private static readonly Dictionary<(int,PonyRenderPart,bool),PonyRenderPart> pieces=new();

        public static void Prepare(Material template)
        {
            if(layers.Count!=0)Reset();
            if(PonyAnimationData.Library.hairStyles!=First-1)
                throw new InvalidOperationException("Изменились номера исходных причёсок. Проверьте идентификаторы грив рейдеров.");
            var json=GameAssets.Load<TextAsset>(Root+"styles");
            var data=json==null?null:JsonUtility.FromJson<Bank>(json.text);
            if(data?.styles?.Length!=Last-First+1)throw new InvalidOperationException("Неполный каталог "+Root+"styles.");
            foreach(var style in data.styles)
            {
                if(style.id<1 || style.id>data.styles.Length)throw new InvalidOperationException("Неверный номер гривы "+style.id);
                foreach(var layer in style.layers)
                {
                    if(layer.corners?.Length!=8 || Array.Exists(layer.corners,x=>!float.IsFinite(x)))
                        throw new InvalidOperationException("Неверные координаты "+layer.name);
                    layers.Add((style.id,layer.shape),layer);
                    if(layer.shape is "236" or "238" || materials.ContainsKey(layer.name))continue;
                    var texture=GameAssets.Load<Texture2D>(Root+layer.name);
                    if(texture==null)throw new InvalidOperationException("Отсутствует слой "+Root+layer.name);
                    materials.Add(layer.name,new Material(template){name=layer.name,mainTexture=texture});
                }
            }
        }

        public static PonyRenderPart Resolve(PonyAppearanceKey appearance,PonyRenderPart part,PonyRenderPart[] frame)
        {
            int style=appearance.HairStyle;
            if(style<First)return part;
            int id=style-First+1;
            bool horn=(part.sourceShape is "236" or "238") && layers.ContainsKey((id,part.sourceShape));
            if(!horn && part.hairStyle!=1)return part;
            bool secondaryTail=appearance.SecondaryEnabled && part.sourcePath.StartsWith("tail/",StringComparison.Ordinal);
            if(part.slot=="hairSecondary" || (id==8 && part.sourceShape=="221"))return null;
            if(pieces.TryGetValue((id,part,secondaryTail),out var cached))return cached;
            var anchor=part;
            if((part.sourceShape is "183" or "882") && layers.ContainsKey((id,"160")))
                anchor=Array.Find(frame,p=>p.sourceShape=="160")??throw new InvalidOperationException("Нет шеи для гривы "+id);
            if(!layers.TryGetValue((id,anchor.sourceShape),out var layer))
                throw new InvalidOperationException($"Нет слоя гривы Raider{id} для {anchor.sourceShape}, {part.sourcePath}.");
            if(!meshes.TryGetValue((layer,anchor.mesh),out var mesh))
            {
                mesh=new Mesh {name=horn?part.sourceShape:layer.name,vertices=Project(anchor.mesh.vertices,layer.corners),
                    uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one},triangles=new[]{0,2,1,2,3,1},
                    colors=horn?anchor.mesh.colors:new[]{Color.white,Color.white,Color.white,Color.white}};
                mesh.RecalculateBounds();
                meshes.Add((layer,anchor.mesh),mesh);
            }
            var value=new PonyRenderPart {mesh=mesh,material=horn?part.material:materials[layer.name],slot=horn?part.slot:secondaryTail?"hairSecondary":"hair",visible=true,
                sourceIndex=part.sourceIndex,drawOrder=part.drawOrder,orderPath=part.orderPath,hairStyle=horn?part.hairStyle:style,
                sourcePath=anchor.sourcePath,sourceShape=horn?part.sourceShape:layer.name,symbolId=anchor.symbolId,symbolPose=anchor.symbolPose,
                points=Project(anchor.points,layer.corners),baseColor=horn?part.baseColor:Color.white};
            pieces.Add((id,part,secondaryTail),value);
            return value;
        }

        private static Vector3[] Project(Vector3[] quad,float[] uv)
        {
            var points=new Vector3[4];
            for(int i=0;i<4;i++)points[i]=quad[0]+(quad[1]-quad[0])*uv[2*i]+(quad[2]-quad[0])*uv[2*i+1];
            return points;
        }

        public static void Reset()
        {
            foreach(var mesh in meshes.Values)Release(mesh);
            foreach(var material in materials.Values)Release(material);
            meshes.Clear();materials.Clear();pieces.Clear();layers.Clear();
        }
        private static void Release(UnityEngine.Object value)
        {
            if(Application.isPlaying)UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
