using Remains.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class PipSkillGauge : MaskableGraphic
    {
        private int owned, pending;
        public void Set(int points,int draft)
        {
            if(points==owned && pending==draft)return;
            owned=points;pending=draft;SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect=rectTransform.rect;
            int count=CharacterProgression.Maximum(false);
            var milestones=CharacterProgression.StandardRanks;
            float pitch=rect.width/count;
            int rank=0;
            for(int i=0;i<count;i++)
            {
                float x=rect.xMin+i*pitch;
                bool marker=rank<milestones.Count && i+1==milestones[rank];
                if(marker)rank++;
                Bar(x,pitch-1,color);
                Color fill=i<owned?new Color(.06f,.87f,.62f):
                    i<owned+pending?new Color(1,.48f,.78f):
                    marker?new Color(.56f,.55f,.01f):Color.black;
                Bar(x+1,pitch-3,fill,1);
            }
            void Bar(float x,float width,Color tint,float inset=0)
            {
                int n=mesh.currentVertCount;
                mesh.AddVert(new Vector3(x,rect.yMin+inset),tint,Vector2.zero);
                mesh.AddVert(new Vector3(x,rect.yMax-inset),tint,Vector2.zero);
                mesh.AddVert(new Vector3(x+width,rect.yMax-inset),tint,Vector2.zero);
                mesh.AddVert(new Vector3(x+width,rect.yMin+inset),tint,Vector2.zero);
                mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);
            }
        }
    }
}
