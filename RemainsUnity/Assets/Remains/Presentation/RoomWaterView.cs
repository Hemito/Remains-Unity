using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // One static mesh for the visible level, with a bright lip only on air-facing cells.
    public sealed class RoomWaterView : MonoBehaviour
    {
        public const string Resource="Presentation/Effects/room-water";
        [SerializeField,InspectorName("Сетка воды")] private MeshFilter surface;
        [SerializeField,InspectorName("Толща воды")] private Color body=new(.10f,.40f,.38f,.46f);
        [SerializeField,InspectorName("Кромка")] private Color edge=new(.51f,.86f,.73f,.78f);
        private Mesh mesh;
        public void Configure(MeshFilter target)=>surface=target;
        public static RoomWaterView Install(Transform parent,RoomWater water)
        {
            if(water==null)return null;
            var prefab=GameAssets.Load<RoomWaterView>(Resource);
            if(prefab==null || prefab.surface==null)throw new InvalidOperationException("Нет префаба слоя воды "+Resource);
            var view=Instantiate(prefab,parent,false);
            view.mesh=Build(water,view.body,view.edge);
            view.surface.sharedMesh=view.mesh;
            return view;
        }

        private static Mesh Build(RoomWater water,Color body,Color edge)
        {
            var vertices=new List<Vector3>();
            var colors=new List<Color32>();
            var triangles=new List<int>();
            float c=water.Cell;
            void Strip(float left,float right,float bottom,float top,Color low,Color high)
            {
                int i=vertices.Count;
                vertices.Add(new Vector3(left,bottom));vertices.Add(new Vector3(left,top));
                vertices.Add(new Vector3(right,top));vertices.Add(new Vector3(right,bottom));
                colors.Add(low);colors.Add(high);colors.Add(high);colors.Add(low);
                triangles.Add(i);triangles.Add(i+1);triangles.Add(i+2);
                triangles.Add(i);triangles.Add(i+2);triangles.Add(i+3);
            }
            for(int y=0;y<water.Height;y++)
                for(int x=0;x<water.Width;)
                {
                    if(!water.Wet(x,y)){x++;continue;}
                    bool covered=water.Wet(x,y+1);
                    float left=x*c;
                    do{x++;}while(water.Wet(x,y) && water.Wet(x,y+1)==covered);
                    float top=(y+1)*c;
                    if(covered)Strip(left,x*c,y*c,top,body,body);
                    else
                    {
                        Strip(left,x*c,y*c,top-.05f*c,body,Color.Lerp(body,edge,.24f));
                        Strip(left,x*c,top-.05f*c,top,edge,edge);
                    }
                }
            var result=new Mesh {name="Вода комнаты"};
            if(vertices.Count>65535)result.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            result.SetVertices(vertices);result.SetColors(colors);result.SetTriangles(triangles,0);
            return result;
        }

        private void OnDestroy()
        {
            if(mesh==null)return;
            if(Application.isPlaying)Destroy(mesh);else DestroyImmediate(mesh);
        }
    }
}
