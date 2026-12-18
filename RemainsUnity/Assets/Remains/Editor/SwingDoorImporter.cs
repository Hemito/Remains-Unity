using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Editor
{
    // One imported mesh and material per door. The opaque jamb, pins, panel and two handles
    // are in painter's order for the game's fixed orthographic view, including mirrored rooms.
    [ScriptedImporter(1,"swingdoor")]
    public sealed class SwingDoorImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string id=File.ReadAllText(ctx.assetPath).Trim();
            if(id is not ("indoor1" or "indoor2" or "indoor4"))
                throw new InvalidDataException("Неизвестный тип распашной двери "+id);
            T Require<T>(string path) where T:UnityEngine.Object
            {
                ctx.DependsOnArtifact(path);
                return AssetDatabase.LoadAssetAtPath<T>(path) ??
                    throw new InvalidDataException($"Дверь {id}, нет {typeof(T).Name} по пути {path}.");
            }
            var shader=Require<Shader>("Assets/Remains/Resources/Presentation/SwingDoor.shader");
            var material=new Material(shader){name=id};
            string folder="Assets/Remains/Art/SwingDoors/"+id;
            material.SetTexture("_MainTex",Require<Texture2D>(folder+"-face.png"));
            material.SetTexture("_EdgeTex",Require<Texture2D>(folder+"-edge.png"));
            material.SetFloat("_Glazed",id=="indoor1"?1:0);
            var mesh=new DoorMesh().Build(id);
            var root=new GameObject(id,typeof(MeshFilter),typeof(MeshRenderer));
            root.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            ctx.AddObjectToAsset("mesh",mesh);
            ctx.AddObjectToAsset("material",material);
            ctx.AddObjectToAsset("model",root);
            ctx.SetMainObject(root);
        }

        // Centred on the bottom of the jamb. Local +Z points from the wall towards the eye.
        // COLOR.a selects hinge rotation, UV.z selects solid colour, front, edge or reveal.
        private sealed class DoorMesh
        {
            private const float W=1.1f,H=2.2f,D=.037f,L=-W/2,Front=-.009f;
            private readonly List<Vector3> vertices=new(),uv=new();
            private readonly List<Color> colors=new();
            private readonly List<int> indices=new();
            private bool hinged;
            private void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int rgb,int surface=0)
            {
                int n=vertices.Count;
                vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);
                uv.Add(new(0,0,surface));uv.Add(new(1,0,surface));uv.Add(new(1,1,surface));uv.Add(new(0,1,surface));
                var tint=new Color((rgb>>16)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f);
                if(QualitySettings.activeColorSpace==ColorSpace.Linear)tint=tint.linear;
                tint.a=hinged?1:0;
                for(int i=0;i<4;i++)colors.Add(tint);
                indices.Add(n);indices.Add(n+1);indices.Add(n+2);
                indices.Add(n);indices.Add(n+2);indices.Add(n+3);
            }
            private void Rect(float x,float y,float w,float h,float z,int color,int surface=0)=>
                Quad(new(x,y,z),new(x+w,y,z),new(x+w,y+h,z),new(x,y+h,z),color,surface);
            private void Box(float x,float y,float w,float h,float back,float front,int color,int face=0,int edge=0)
            {
                float r=x+w,t=y+h;
                Quad(new(r,y,front),new(r,y,back),new(r,t,back),new(r,t,front),edge==0?0x605847:0xb8ab96,edge);
                Quad(new(x,t,back),new(r,t,back),new(r,t,front),new(x,t,front),0x897d6a);
                Rect(x,y,w,h,front,color,face);
            }
            private void Handle(string id,int side)
            {
                float x=L+W*(id=="indoor2"?.95f:.963f),y=H*(id=="indoor2"?.51f:.49f);
                void Bar(float u,float v,float w,float h,float z,float end)
                {
                    float d0=Front-D+side*z,d1=Front-D+side*end;
                    Box(u,v,w,h,Mathf.Min(d0,d1),Mathf.Max(d0,d1),0xb4a58c);
                }
                if(id=="indoor4")
                {
                    Bar(x-.014f,y-.014f,.028f,.028f,D,D+.063f);
                    Bar(x-.134f,y-.012f,.15f,.024f,D+.05f,D+.078f);
                }
                else
                {
                    foreach(float dy in new[]{-.098f,.098f}) Bar(x-.014f,y+dy-.014f,.028f,.028f,D,D+.063f);
                    Bar(x-.014f,y-.112f,.028f,.224f,D+.05f,D+.078f);
                }
            }
            public Mesh Build(string id)
            {
                Rect(L,0,W,H,-.15f,0xffffff,3);
                Rect(-.72f,H,1.44f,.17f,0,0x47433d);
                Rect(-.72f,2.351f,1.44f,.008f,0,0xa49a87);
                Rect(-.6f,2.219f,1.2f,.025f,0,0x211f1c);
                float[] bands={0,.09f,.18f,.68f,.72f,.79f,.9f,1};
                int[] trim={0x181c1d,0x969590,0x615f59,0x494641,0xaea392,0x675f55,0x353332};
                foreach(int dir in new[]{1,-1})
                    for(int i=0;i<trim.Length;i++)
                    {
                        float x=dir*(.72f-.17f*bands[i]),r=dir*(.72f-.17f*bands[i+1]);
                        Quad(new(x,0,0),new(r,0,0),new(r,2.37f-.17f*bands[i+1],0),new(x,2.37f-.17f*bands[i],0),trim[i]);
                    }
                float[] hinges={.23f,1.02f,1.87f};
                foreach(float y in hinges)
                {
                    Rect(L-.054f,y,.043f,.155f,.002f,0x706454);
                    Rect(L-.025f,y,.028f,.155f,.002f,0x302a25);
                    Rect(L-.02f,y,.009f,.155f,.002f,0xc4b498);
                    foreach(float dy in new[]{.045f,.107f})Rect(L-.025f,y+dy,.028f,.005f,.002f,0x1b1815);
                }
                hinged=true;
                Handle(id,-1);
                Box(L,0,W,H,Front-2*D,Front,0xffffff,1,2);
                Quad(new(-L,1.05f,Front-.023f),new(-L,1.05f,Front-.051f),
                    new(-L,1.14f,Front-.051f),new(-L,1.14f,Front-.023f),0xb9ac92);
                Handle(id,1);
                foreach(float y in hinges)Rect(L,y+.03f,.037f,.095f,Front+.002f,0x706454);
                var mesh=new Mesh{name=id+"-swing"};
                mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);
                mesh.bounds=new Bounds(new Vector3(0,1.13f,.5f),new Vector3(1.48f,2.52f,1.5f));
                return mesh;
            }
        }
    }
}
