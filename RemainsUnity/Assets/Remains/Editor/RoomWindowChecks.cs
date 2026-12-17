using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    public static class RoomWindowChecks
    {
        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            var world=new WorldState {worldId="window",seed=104};
            FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
            var root=FactoryLevelRoot.Create(world,"factory:0");
            try
            {
                var level=new FactoryTemplateLevel(root);
                Verify(level.Rooms,(float)level.Grid.Cell);
                Verify(level.Rooms.Where((_,i)=>i%5!=0).Reverse().ToArray(),(float)level.Grid.Cell);
                Verify(level.Rooms.Take(1).ToArray(),(float)level.Grid.Cell);
            }
            finally{UnityEngine.Object.DestroyImmediate(root.gameObject);}
        }

        private static void Verify(IReadOnlyList<TemplateLevelRoom> rooms,float cell)
        {
            var index=new RoomWindowIndex(rooms,cell);
            int width=rooms.Max(r=>r.X)+1,height=rooms.Max(r=>r.Y)+1;
            int w=Math.Min(width,FactoryLevelView.WindowRooms),h=Math.Min(height,FactoryLevelView.WindowRooms);
            var visible=new List<int>();
            int samples=0;
            void Check(Vector2 p)
            {
                float best=float.MaxValue;
                int cx=0,cy=0;
                foreach(var room in rooms)
                {
                    float rw=room.Cells.width*cell,rh=room.Cells.height*cell;
                    float dx=Mathf.Max(0,Mathf.Max(room.Offset.x-p.x,p.x-(room.Offset.x+rw)));
                    float dy=Mathf.Max(0,Mathf.Max(room.Offset.y-p.y,p.y-(room.Offset.y+rh)));
                    float d=dx*dx+dy*dy;
                    if(d<best){best=d;cx=room.X;cy=room.Y;}
                }
                var expected=new RectInt(Mathf.Clamp(cx-w/2,0,width-w),Mathf.Clamp(cy-h/2,0,height-h),w,h);
                var actual=index.WindowFor(p);
                if(actual!=expected)throw new InvalidOperationException($"Камера {p}, окно {actual}, ожидалось {expected}.");
                index.Collect(actual,visible);
                int n=0;
                for(int i=0;i<rooms.Count;i++)
                    if(expected.Contains(new Vector2Int(rooms[i].X,rooms[i].Y)) && (n>=visible.Count || visible[n++]!=i))
                        throw new InvalidOperationException($"Окно {expected}, нарушен порядок комнат у {i}.");
                if(n!=visible.Count)throw new InvalidOperationException($"Окно {expected}, лишние комнаты.");
                samples++;
            }
            foreach(var r in rooms)
            {
                var size=new Vector2(r.Cells.width*cell,r.Cells.height*cell);
                for(int y=-1;y<=5;y++)
                for(int x=-1;x<=5;x++)Check(r.Offset+Vector2.Scale(size,new Vector2(x,y))*.25f);
                Check(r.Offset+size-Vector2.one*(cell*.5f));
                Check(r.Offset+size+Vector2.one*100);
                Check(r.Offset-Vector2.one*100);
            }
            Debug.Log($"Room window PASS: комнат {rooms.Count}, позиций {samples}.");
        }
    }
}
