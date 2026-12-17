using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // One-pixel frame and dark interior share the button's tint and draw call.
    [RequireComponent(typeof(Image))]
    public sealed class PipRowFrame : BaseMeshEffect
    {
        public Color Edge=new(.18f,1,.75f,.88f);
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive() || mesh.currentVertCount!=4)return;
            var a=UIVertex.simpleVert;var b=a;
            mesh.PopulateUIVertex(ref a,0);mesh.PopulateUIVertex(ref b,2);
            mesh.Clear();
            float x=a.position.x,y=a.position.y,r=b.position.x,t=b.position.y;
            Quad(x,y,r,t,new Color(0,.04f,.025f,.85f));
            var edge=Edge;
            Quad(x,y,r,y+1,edge);Quad(x,t-1,r,t,edge);
            Quad(x,y+1,x+1,t-1,edge);Quad(r-1,y+1,r,t-1,edge);
            void Quad(float x0,float y0,float x1,float y1,Color color)
            {
                int n=mesh.currentVertCount;
                mesh.AddVert(new Vector3(x0,y0),color,Vector2.zero);
                mesh.AddVert(new Vector3(x0,y1),color,Vector2.zero);
                mesh.AddVert(new Vector3(x1,y1),color,Vector2.zero);
                mesh.AddVert(new Vector3(x1,y0),color,Vector2.zero);
                mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);
            }
        }
    }
}
