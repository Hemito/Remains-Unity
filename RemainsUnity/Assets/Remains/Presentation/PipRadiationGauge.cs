using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // Match the dial on the 2097 x 1080 shell. Only the inset has a baked pointer.
    public sealed class PipRadiationGauge : MaskableGraphic
    {
        private int exposure,ambient;
        private static readonly Color32 Personal=new(255,195,86,255), Surroundings=new(89,232,218,255);
        private static readonly Color32 Black=new(17,17,14,255);

        internal static PipRadiationGauge Attach(RectTransform frame)
        {
            var gauge=new GameObject("Дозиметр",typeof(RectTransform),typeof(CanvasRenderer),typeof(PipRadiationGauge)).GetComponent<PipRadiationGauge>();
            gauge.raycastTarget=false;
            var t=gauge.rectTransform;
            t.SetParent(frame,false);
            t.anchorMin=t.anchorMax=new Vector2(114f/2097,1-334f/1080);
            t.anchoredPosition=Vector2.zero;
            t.sizeDelta=Vector2.one*(128f*frame.sizeDelta.x/2097);
            return gauge;
        }

        public void SetReading(float fraction,float background)
        {
            // GeigerAudio saturates at drad = 5. Retain both readings when the inventory is closed.
            int a=Mathf.RoundToInt(Mathf.Clamp01(fraction)*160);
            int b=Mathf.RoundToInt(Mathf.Clamp01(background/GeigerAudio.SaturationDose)*160);
            if(a==exposure && b==ambient)return;
            exposure=a;ambient=b;SetVerticesDirty();
        }

        private static Vector2 Axis(float degrees)
        {
            float angle=degrees*Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float unit=rectTransform.rect.width/128;
            void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 tint)
            {
                int i=mesh.currentVertCount;
                mesh.AddVert(a*unit,tint,Vector2.zero);mesh.AddVert(b*unit,tint,Vector2.zero);
                mesh.AddVert(c*unit,tint,Vector2.zero);mesh.AddVert(d*unit,tint,Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
            }
            void Arc(Vector2 pivot,float inner,float outer,float start,float end,int steps,Color32 tint)
            {
                var a=Axis(start);
                for(int i=1;i<=steps;i++)
                {
                    var b=Axis(Mathf.Lerp(start,end,i/(float)steps));
                    Quad(pivot+inner*a,pivot+inner*b,pivot+outer*b,pivot+outer*a,tint);
                    a=b;
                }
            }
            void Needle(int value,float length,float width,Color32 tint)
            {
                var n=Axis(value-80);
                var w=new Vector2(-n.y,n.x)*width;
                Quad(w*1.35f,n*length+w*.4f,n*length-w*.4f,-w*1.35f,Black);
                Quad(w,n*(length-1)+w*.22f,n*(length-1)-w*.22f,-w,tint);
            }
            var center=Vector2.zero;
            Arc(center,0,62,-90,90,48,new Color32(56,55,43,255));
            Arc(center,34,53,-83,83,48,Black);
            for(int i=0;i<16;i++)
            {
                Color32 band=i<5?new Color32(86,106,52,255):i<11?new Color32(145,103,34,255):new Color32(126,46,34,255);
                Arc(center,36,51,i*10-79,i*10-71,4,band);
            }
            // Matching legends on the unused left half of the dial.
            var cross=new Vector2(-30,14);
            void Bar(Vector2 x,Vector2 y)=>Quad(cross-x-y,cross-x+y,cross+x+y,cross+x-y,Personal);
            Bar(Vector2.right*8,Vector2.up*2.5f);Bar(Vector2.right*2.5f,Vector2.up*8);
            var trefoil=new Vector2(-30,-15);
            Arc(trefoil,0,2.4f,0,360,12,Surroundings);
            for(int i=0;i<3;i++)Arc(trefoil,4,10,i*120,i*120+60,8,Surroundings);
            Needle(exposure,54,2.5f,Personal);
            Needle(ambient,40,1.8f,Surroundings);
            Arc(center,0,8,0,360,24,Black);
            Arc(center,0,4,0,360,16,new Color32(93,89,71,255));
        }
    }
}
