using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Presentation
{
    // Geometry is built only on room entry or when a paint page grows. Closed pages remain immutable on the GPU.
    public sealed class WallPaintView
    {
        private readonly List<Mesh> pages=new();
        private readonly List<Vector3> vertices=new();
        private readonly List<int> triangles=new();
        private readonly List<Color32> colors=new();
        private static readonly Vector2[] rim=Rim();
        private Material ink;
        private GameObject parent,root;
        private Mesh current;
        private string world,branch,level;
        private int page,offset;

        private static Vector2[] Rim()
        {
            var circle=new Vector2[12];
            for(int i=0;i<circle.Length;i++)
            {
                float angle=i*(2*Mathf.PI/circle.Length);
                circle[i]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            }
            return circle;
        }

        public void Reconcile(WorldState state,string location,GameObject room,WorldChangeKind change)
        {
            var source=state.paintPages;
            if(room!=parent || world!=state.worldId || branch!=state.branchId || level!=location ||
                page>source.Count || offset>0 && (page>=source.Count || offset>source[page].strokes.Count))
            {
                Clear();
                parent=room;world=state.worldId;branch=state.branchId;level=location;
            }
            else if(!change.Any(WorldChangeKind.Paint))return;

            while(page<source.Count)
            {
                var entries=source[page].strokes;
                int before=vertices.Count;
                while(offset<entries.Count)
                {
                    var stroke=entries[offset++];
                    if(stroke.level==location)Draw(stroke);
                }
                bool closed=offset==PaintPage.Capacity;
                if(vertices.Count!=before)
                {
                    if(current==null)CreatePage();
                    current.SetVertices(vertices);current.SetColors(colors);
                    current.SetTriangles(triangles,0,true);
                    current.UploadMeshData(closed);
                }
                if(!closed)break;
                page++;ClearBuffer();
            }
        }

        private void CreatePage()
        {
            int order=RoomTerrainView.DecorBackOrder+1+page;
            if(order>=RoomTerrainView.RearOrder)
                throw new InvalidOperationException($"Страница рисунков {page} выходит за границы слоя фона, уровень {level}.");
            if(root==null)
            {
                var shader=GameAssets.Load<Shader>(RoomDecorView.SpriteShaderResource);
                if(shader==null)throw new InvalidOperationException($"Нет шейдера фона для рисунков, уровень {level}, {RoomDecorView.SpriteShaderResource}.");
                ink=new Material(shader) {mainTexture=Texture2D.whiteTexture};
                ink.SetFloat("_EraseAffected",1);
                root=new GameObject("Рисунки на стенах");
                root.transform.SetParent(parent.transform,true);
            }
            current=new Mesh {name=$"Рисунки {level} · {page}"};
            pages.Add(current);
            var view=new GameObject(current.name) {layer=ExplorationMemory.SceneryLayer};
            view.transform.SetParent(root.transform,false);
            view.AddComponent<MeshFilter>().sharedMesh=current;
            var renderer=view.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=ink;renderer.sortingOrder=order;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }

        private void Draw(PaintStroke stroke)
        {
            float radius=stroke.wide ? .18f : .055f;
            var color=new Color32((byte)(stroke.rgb>>16),(byte)(stroke.rgb>>8),(byte)stroke.rgb,255);
            Vector2 previous=default;
            for(int i=0;i<stroke.xy.Length;i+=2)
            {
                Vector2 point=PaintStroke.Point(stroke.xy,i);
                if(i>0)
                {
                    Vector2 side=Vector2.Perpendicular(point-previous).normalized*radius;
                    int first=vertices.Count;
                    vertices.Add(previous-side);vertices.Add(previous+side);
                    vertices.Add(point-side);vertices.Add(point+side);
                    Triangle(first,first+1,first+2);Triangle(first+2,first+1,first+3);
                }
                int centre=vertices.Count;
                vertices.Add(point);
                for(int j=0;j<rim.Length;j++)
                {
                    vertices.Add(point+rim[j]*radius);
                    Triangle(centre,centre+1+j,centre+1+(j+1)%rim.Length);
                }
                previous=point;
            }
            while(colors.Count<vertices.Count)colors.Add(color);
        }

        private void Triangle(int a,int b,int c)
        {
            triangles.Add(a);triangles.Add(b);triangles.Add(c);
        }

        private void ClearBuffer()
        {
            offset=0;current=null;vertices.Clear();triangles.Clear();colors.Clear();
        }

        public void Clear()
        {
            if(root!=null){root.SetActive(false);Object.Destroy(root);}
            foreach(var mesh in pages)if(mesh!=null)Object.Destroy(mesh);
            if(ink!=null)Object.Destroy(ink);
            pages.Clear();ClearBuffer();
            page=0;parent=root=null;ink=null;world=branch=level=null;
        }
    }
}
