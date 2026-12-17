using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    // Test the aperture in the assembled solid geometry, separately from access to it
    // (doors, ladders, movable props and approach routes).
    public static class SeamClearanceChecks
    {
        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();
            var state=new WorldState {seed=104,mechanismVersion=1,worldId="seam-clearance"};
            try
            {
                FactoryPreparation.Create(state,FactoryCatalogAsset.Load(),0);
                FactoryPreparation.CreateRegion(state,WorldFactories.Sewer);
                FactoryPreparation.CreateRegion(state,WorldFactories.Stable);
                int failures=0;
                foreach(string level in new[]{"factory:0",WorldFactories.Sewer,WorldFactories.Stable})
                {
                    FactoryContentSources.Prepare(state,level);
                    var room=RoomAuthoring.Load(level,state).CreateLayout(false);
                    RoomSurfaces.Prepare(room);
                    var grid=FactoryContentSources.Require(state,level).GetComponent<FactoryLevelRoot>().Prepared.Grid;
                    int standing=0,crouched=0,blocked=0;
                    float cell=(float)grid.Level.Cell;
                    int walls=0;
                    for(int x=1;x<grid.Level.Width-1;x++)
                    for(int row=1;row<grid.Level.Height-1;row++)
                    {
                        if(!grid.Border[x,row])continue;
                        var center=new Vector2((x+.5f)*cell,(grid.Level.Height-row-.5f)*cell);
                        if(ActorTerrainMotion.IsClear(room,Anatomy.Crouching("pony"),center))
                            throw new InvalidOperationException($"Нет коллизии общей стены {level} {x},{row}.");
                        walls++;
                    }
                    if(walls==0)throw new InvalidOperationException("Нет внутренних стен "+level);
                    foreach(var passage in grid.Passages)
                    {
                        var seam=passage.Seam;
                        var bounds=Rect.MinMaxRect(passage.Cells.Min(p=>p.X)*cell,
                            (grid.Level.Height-1-passage.Cells.Max(p=>p.Row))*cell,
                            (passage.Cells.Max(p=>p.X)+1)*cell,(grid.Level.Height-passage.Cells.Min(p=>p.Row))*cell);
                        if(Clear(room,bounds,seam.Down,Anatomy.Movement("pony")))standing++;
                        else if(Clear(room,bounds,seam.Down,Anatomy.Crouching("pony")))crouched++;
                        else
                        {
                            blocked++;
                            Debug.LogError($"Перекрыт стык {level} ({seam.X},{seam.Y}) слот {seam.Slot} {bounds}.");
                        }
                    }
                    if(grid.Passages.Count==0 || grid.Passages.Count!=grid.Layout.Seams.Count)
                        throw new InvalidOperationException("Потеряны стыки "+level);
                    Debug.Log($"Проёмы {level}: стоя {standing}, только пригнувшись {crouched}, перекрыто {blocked}, клеток стен {walls}.");
                    failures+=blocked;
                }
                if(failures!=0)throw new InvalidOperationException("Непроходимые стыки: "+failures);
                Debug.Log("Проёмы PASS: коллизии трёх собранных локаций.");
            }
            finally {FactoryContentSources.Clear();}
        }

        private static bool Clear(RoomLayout room,Rect bounds,bool down,MovementHull hull)
        {
            if(bounds.width+.0001f<hull.width || bounds.height+.0001f<hull.height)return false;
            var first=new Vector2(down?bounds.center.x:bounds.xMin+hull.width*.5f,bounds.yMin);
            var last=new Vector2(down?bounds.center.x:bounds.xMax-hull.width*.5f,down?bounds.yMax-hull.height:bounds.yMin);
            // Traversal in both directions, including deliberate descent through one-way ledges.
            bool Cross(Vector2 from,Vector2 to)=>ActorTerrainMotion.IsClear(room,hull,from) &&
                (ActorTerrainMotion.Move(room,hull,from,to-from,true)-to).sqrMagnitude<.0000001f;
            return Cross(first,last) && Cross(last,first);
        }
    }
}
