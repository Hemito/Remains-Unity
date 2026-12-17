using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // Fade the lit lens into the shell instead of drawing a rectangular crop.
    [RequireComponent(typeof(RawImage))]
    public sealed class PipLamp : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive() || mesh.currentVertCount!=4)return;
            var a=UIVertex.simpleVert;var b=a;
            mesh.PopulateUIVertex(ref a,0);mesh.PopulateUIVertex(ref b,2);
            mesh.Clear();
            const int segments=32;
            var vertex=a;
            vertex.position=(a.position+b.position)*.5f;
            vertex.uv0=(a.uv0+b.uv0)*.5f;
            mesh.AddVert(vertex);
            for(int ring=0;ring<2;ring++)
            for(int i=0;i<segments;i++)
            {
                float angle=i*2*Mathf.PI/segments;
                var dir=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(ring==0?.33f:.5f);
                vertex.position=(a.position+b.position)*.5f+Vector3.Scale(b.position-a.position,dir);
                vertex.uv0=(a.uv0+b.uv0)*.5f+Vector4.Scale(b.uv0-a.uv0,new Vector4(dir.x,dir.y));
                if(ring==1)vertex.color=Color.clear;
                mesh.AddVert(vertex);
            }
            for(int i=1;i<=segments;i++)
            {
                int next=i%segments+1;
                mesh.AddTriangle(0,next,i);
                mesh.AddTriangle(i,next,next+segments);
                mesh.AddTriangle(i,next+segments,i+segments);
            }
        }
    }
}
