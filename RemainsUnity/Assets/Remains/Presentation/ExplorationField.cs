using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Persistence;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Presentation
{
    // Local presentation only. The minimap remembers terrain the viewer has actually seen.
    public sealed partial class ExplorationField
    {
        public const int Radius=64,Center=Radius+3,Size=2*Center+1;
        public const int MapWidth=161,MapHeight=81;
        private const int Scale=2;
        private enum Tile : byte { Unknown,Floor,Wall,Platform,Door,Ladder,Lift,OneWayLift }
        private readonly Tile[] terrain=new Tile[Size*Size],background=new Tile[Size*Size];
        private RoomSurfaceIndex rasterIndex;
        public int StaticRasterCount {get;private set;}
        private readonly byte[] sight=new byte[Size*Size],horizontal=new byte[Size*Size];
        private ExplorationArchive archive;
        private string profile,character;
        private readonly Dictionary<string,TerrainMemory> memory=new();
        private TerrainMemory explored;
#if UNITY_EDITOR
        public (int known,int capacity) MeasureCurrentMemory()=>explored.Measure();
#endif
        private string world,branch,player,level;
        private RoomLayout layout;
        private readonly List<int> surfaces=new();
        private readonly List<(RectInt rect,Tile tile)> lifts=new();
        private DynamicSurfaceFrame liftFrame;
        private long liftSequence,liftTopology;
        private RoomLadder[] ladders;
        private readonly Dictionary<int,List<RoomLadder>> columns=new();
        private long revision;
        private Vector2Int origin;
        [Flags] private enum BlockedExit { None=0,Left=1,Right=2,Down=4,Up=8 }
        private BlockedExit blocked;
        private readonly List<Rect> eyeWalls=new(),eyeLifts=new();

        // A thin barrier can share the eye cell. Only a span across the whole cell
        // separates its two sides. A corner alone must not close half the view.
        private void RememberBarrier(RoomSurface surface,List<Rect> list)
        {
            var rect=new Rect(surface.x,surface.y,surface.width,surface.height);
            float x=origin.x/(float)Scale,y=origin.y/(float)Scale;
            const float size=1f/Scale;
            if(rect.xMin<x+size && rect.xMax>x && rect.yMin<y+size && rect.yMax>y)
                list.Add(rect);
        }
        private BlockedExit Exits(List<Rect> barriers,Vector2 eye)
        {
            var result=BlockedExit.None;
            float x=origin.x/(float)Scale,y=origin.y/(float)Scale;
            const float size=1f/Scale;
            foreach(var rect in barriers)
            {
                if(rect.yMin<=y && rect.yMax>=y+size)
                {
                    if(eye.x<=rect.xMin)result|=BlockedExit.Right;
                    else if(eye.x>=rect.xMax)result|=BlockedExit.Left;
                }
                if(rect.xMin<=x && rect.xMax>=x+size)
                {
                    if(eye.y<=rect.yMin)result|=BlockedExit.Up;
                    else if(eye.y>=rect.yMax)result|=BlockedExit.Down;
                }
            }
            return result;
        }
        private Color32[] fog;
        private bool fogDirty;
        public Color32[] Fog
        {
            get
            {
                fog??=new Color32[Size*Size];
                if(fogDirty){Soften();fogDirty=false;}
                return fog;
            }
        }
        public readonly Color32[] Map=new Color32[MapWidth*MapHeight];
        public Rect Bounds=>new((origin.x-Center)/(float)Scale,(origin.y-Center)/(float)Scale,Size/(float)Scale,Size/(float)Scale);

        public void Clear()
        {
            if(archive!=null)
            {
                foreach(var terrainMemory in memory.Values)terrainMemory.Sync(true);
                archive.Flush();archive=null;
            }
            profile=character=null;
            eyeWalls.Clear();eyeLifts.Clear();blocked=BlockedExit.None;
            rasterIndex=null;memory.Clear();columns.Clear();lifts.Clear();liftFrame=null;ladders=null;explored=null;layout=null;world=branch=player=level=null;
        }
        public bool HasViewFor(WorldState state,ActorState viewer,RoomLayout room)=>
            room!=null && layout==room && world==state.worldId && branch==state.branchId && player==viewer.id && character==viewer.character && level==viewer.level;

        public bool Refresh(WorldState state,ActorState viewer,RoomLayout room,long geometry,bool presented=true,string profilePath=null)
        {
            // Collision can advance several revisions before the light and artwork.
            // Never record cells that were only visible in an unpublished revision.
            if(!presented)return false;
            if(world!=state.worldId || branch!=state.branchId || player!=viewer.id || character!=viewer.character || profile!=profilePath)
            {
                Clear();world=state.worldId;branch=state.branchId;player=viewer.id;
                profile=profilePath;character=viewer.character;
                if(profile!=null)archive=new ExplorationArchive(profile,character,world,branch,state.ancestors);
            }
            var position=viewer.BodyPosition+Vector2.up*.55f;
            var eye=Vector2Int.FloorToInt(position*Scale);
            bool moved=layout!=room || origin!=eye || level!=viewer.level;
            origin=eye;
            bool rebuild=moved || revision!=geometry || rasterIndex!=room.surfaceIndex || ladders!=room.ladders;
            bool restored=explored!=null && explored.Sync(false);
            bool changed=UpdateLifts(room.dynamicSurfaces,moved);
            if(!changed && !rebuild && blocked==(Exits(eyeWalls,position)|Exits(eyeLifts,position)))
            {
                if(restored)DrawMap();
                return restored;
            }
            layout=room;revision=geometry;
            if(level!=viewer.level)
            {
                level=viewer.level;
                if(!memory.TryGetValue(level,out explored))memory.Add(level,explored=new TerrainMemory(archive,level));
            }
            if(rebuild)
            {
                Rasterize(room);
                rasterIndex=room.surfaceIndex;
                StaticRasterCount++;
                Array.Copy(terrain,background,terrain.Length);
            }
            else Array.Copy(background,terrain,terrain.Length);
            blocked=Exits(eyeWalls,position)|Exits(eyeLifts,position);
            OverlayLifts();
            Array.Clear(sight,0,sight.Length);
            for(int i=-Radius;i<=Radius;i++)
            {
                Trace(Radius,i);Trace(-Radius,i);Trace(i,Radius);Trace(i,-Radius);
            }
            CoverExposedFaces();
            fogDirty=true;
            DrawMap();
            return true;
        }

        // Cache only visible cell footprints. A new physics sample need not redraw either texture.
        private bool UpdateLifts(DynamicSurfaceFrame frame,bool moved)
        {
            if(frame==null || frame.Count==0)
            {
                bool had=lifts.Count!=0;
                lifts.Clear();eyeLifts.Clear();liftFrame=null;
                return had;
            }
            frame.RequirePublished();
            if(!moved && frame==liftFrame && liftSequence==frame.Sequence && liftTopology==frame.TopologyVersion)return false;
            eyeLifts.Clear();
            liftFrame=frame;liftSequence=frame.Sequence;liftTopology=frame.TopologyVersion;
            int count=0;
            bool changed=false;
            var bounds=Bounds;
            for(int i=0;i<frame.Count;i++)
            {
                var surface=frame.Pose(i).Current;
                if(surface.x>=bounds.xMax || surface.y>=bounds.yMax ||
                    surface.x+surface.width<=bounds.xMin || surface.y+surface.height<=bounds.yMin)continue;
                var rect=Cells(surface,bounds);
                var tile=surface.oneWay || surface.shotsPassThrough?Tile.OneWayLift:Tile.Lift;
                if(tile==Tile.Lift)RememberBarrier(surface,eyeLifts);
                if(count==lifts.Count){lifts.Add((rect,tile));changed=true;}
                else if(!lifts[count].rect.Equals(rect) || lifts[count].tile!=tile)
                {lifts[count]=(rect,tile);changed=true;}
                count++;
            }
            if(count<lifts.Count){lifts.RemoveRange(count,lifts.Count-count);changed=true;}
            return changed;
        }

        private static RectInt Cells(RoomSurface surface,Rect bounds)
        {
            int left=Math.Max(0,Mathf.FloorToInt((surface.x-bounds.xMin)*Scale+.0001f));
            int bottom=Math.Max(0,Mathf.FloorToInt((surface.y-bounds.yMin)*Scale+.0001f));
            int right=Math.Min(Size,Mathf.CeilToInt((surface.x+surface.width-bounds.xMin)*Scale-.0001f));
            int top=Math.Min(Size,Mathf.CeilToInt((surface.y+surface.height-bounds.yMin)*Scale-.0001f));
            return new RectInt(left,bottom,Math.Max(0,right-left),Math.Max(0,top-bottom));
        }

        private void Rasterize(RoomLayout room)
        {
            eyeWalls.Clear();
            Array.Fill(terrain,Tile.Floor);
            var bounds=Bounds;
            RoomSurfaces.CollectStatic(room,bounds,surfaces);
            foreach(int surfaceIndex in surfaces)
            {
                var surface=room.platforms[surfaceIndex];
                var tile=surface.oneWay || surface.transparentOpening || surface.shotsPassThrough?Tile.Platform:
                    surface.sourceDoorId!=null?Tile.Door:Tile.Wall;
                var rect=Cells(surface,bounds);
                if(tile!=Tile.Platform && surface.slopeDirection==0)RememberBarrier(surface,eyeWalls);
                int left=rect.xMin,bottom=rect.yMin,right=rect.xMax,top=rect.yMax;
                for(int x=left;x<right;x++)
                {
                    int start=bottom,end=top;
                    if(surface.slopeDirection!=0)
                    {
                        float wx=bounds.xMin+(x+.5f)/Scale;
                        int row=Mathf.FloorToInt((RoomSupport.Top(surface,wx)-bounds.yMin)*Scale);
                        start=Math.Max(bottom,Math.Min(top-1,row));
                        end=Math.Min(top,start+1);
                    }
                    for(int y=start;y<end;y++)
                    {
                        int index=y*Size+x;
                        if(tile!=Tile.Platform || terrain[index]==Tile.Floor)terrain[index]=tile;
                    }
                }
            }
            RasterizeLadders(room.ladders);
            for(int y=0;y<Size;y++)
            for(int x=0;x<Size;x++)
            {
                float wx=bounds.xMin+(x+.5f)/Scale,wy=bounds.yMin+(y+.5f)/Scale;
                if(wx<room.left || wx>=room.right || wy<room.bottom || wy>=room.top)terrain[y*Size+x]=Tile.Unknown;
            }
        }
        private void OverlayLifts()
        {
            foreach(var lift in lifts)
            for(int y=lift.rect.yMin;y<lift.rect.yMax;y++)
            for(int x=lift.rect.xMin;x<lift.rect.xMax;x++)
            {
                int index=y*Size+x;
                if(!Blocks(index))terrain[index]=lift.tile;
            }
        }
        private void RasterizeLadders(RoomLadder[] source)
        {
            if(ladders!=source)
            {
                columns.Clear();
                ladders=source;
                if(source==null)return;
                foreach(var ladder in source)
                {
                    int key=Mathf.FloorToInt(LadderMotion.Axis(ladder)*Scale);
                    if(!columns.TryGetValue(key,out var list))columns.Add(key,list=new());
                    list.Add(ladder);
                }
            }
            if(columns.Count==0)return;
            for(int x=0;x<Size;x++)
            {
                if(!columns.TryGetValue(origin.x+x-Center,out var list))continue;
                foreach(var ladder in list)
                {
                    int first=Math.Max(0,Mathf.FloorToInt(ladder.bottom*Scale)-origin.y+Center);
                    int end=Math.Min(Size,Mathf.CeilToInt(ladder.top*Scale)-origin.y+Center);
                    for(int y=first;y<end;y++)
                    {
                        int index=y*Size+x;
                        if(!Blocks(index))terrain[index]=Tile.Ladder;
                    }
                }
            }
        }

        private bool Blocks(int index)=>terrain[index] is Tile.Wall or Tile.Door or Tile.Unknown or Tile.Lift;
        private void Trace(int dx,int dy)
        {
            if(blocked!=BlockedExit.None &&
                (dx<0 && (blocked&BlockedExit.Left)!=0 || dx>0 && (blocked&BlockedExit.Right)!=0 ||
                 dy<0 && (blocked&BlockedExit.Down)!=0 || dy>0 && (blocked&BlockedExit.Up)!=0))return;
            int last=Center*Size+Center;
            for(int step=0;step<=Radius;step++)
            {
                int x=(dx*step+Math.Sign(dx)*(Radius/2))/Radius;
                int y=(dy*step+Math.Sign(dy)*(Radius/2))/Radius;
                int dist=x*x+y*y;
                if(dist>Radius*Radius)return;
                int index=(y+Center)*Size+x+Center;
                if(terrain[index]==Tile.Unknown)return;
                int shift=index-last;
                if(Math.Abs(shift)>1 && Math.Abs(shift)!=Size)
                {
                    int side=shift-Math.Sign(shift)*Size;
                    if(Blocks(last+side) && Blocks(index-side))return;
                }
                if(sight[index]==0)
                {
                    sight[index]=(byte)Math.Min(255,1+(Radius*Radius-dist)/4);
                    if(terrain[index] is not (Tile.Lift or Tile.OneWayLift))
                        explored[origin.x+x,origin.y+y]=terrain[index];
                }
                if(step>0 && Blocks(index))return;
                last=index;
            }
        }
        // At grazing angles adjacent rays can stop several columns apart along a flat floor.
        // Fill only its first opaque cell. A wall never seeds a second row or opens sight behind it.
        private void CoverExposedFaces()
        {
            for(int y=1;y<Size-1;y++)
            for(int x=1;x<Size-1;x++)
            {
                int i=y*Size+x;
                if(terrain[i]!=Tile.Wall || sight[i]!=0)continue;
                int value=0;
                if(x!=Center)value=Exposed(i+Math.Sign(Center-x));
                if(y!=Center)value=Math.Max(value,Exposed(i+Math.Sign(Center-y)*Size));
                if(value==0)continue;
                sight[i]=(byte)value;
                explored[origin.x+x-Center,origin.y+y-Center]=Tile.Wall;
            }
            int Exposed(int index)=>Blocks(index)?0:sight[index];
        }

        private void Soften()
        {
            for(int i=1;i<sight.Length-1;i++)
                horizontal[i]=(byte)((sight[i-1]+2*sight[i]+sight[i+1])/4);
            for(int i=0;i<fog.Length;i++)
            {
                int light=i<Size || i>=fog.Length-Size || sight[i]==0?0:
                    (horizontal[i-Size]+2*horizontal[i]+horizontal[i+Size])/4;
                fog[i]=new Color32(0,0,0,(byte)(255-light));
            }
        }
        private void DrawMap()=>DrawMap(Map,origin);

        internal object MapIdentity=>explored;
        internal Vector2Int MapCenter=>origin;
        internal Vector2 ClampCenter(Vector2 cell)=>new(
            Mathf.Clamp(cell.x,Mathf.Min(origin.x,layout.left*Scale),Mathf.Max(origin.x,layout.right*Scale)),
            Mathf.Clamp(cell.y,Mathf.Min(origin.y,layout.bottom*Scale),Mathf.Max(origin.y,layout.top*Scale)));

        internal void DrawMap(Color32[] pixels,Vector2Int center)
        {
            for(int y=0;y<MapHeight;y++)
            for(int x=0;x<MapWidth;x++)
            {
                int dx=x-MapWidth/2+center.x-origin.x,dy=y-MapHeight/2+center.y-origin.y;
                bool visible=Math.Abs(dx)<=Radius && Math.Abs(dy)<=Radius && sight[(Center+dy)*Size+Center+dx]>0;
                var value=visible?terrain[(Center+dy)*Size+Center+dx]:
                    explored[origin.x+dx,origin.y+dy];
                var color=value switch
                {
                    Tile.Wall=>new Color32(115,210,157,245),
                    Tile.Door=>new Color32(255,193,78,255),
                    Tile.Ladder=>new Color32(110,226,245,245),
                    Tile.Platform or Tile.Lift or Tile.OneWayLift=>new Color32(79,152,139,230),
                    Tile.Floor=>new Color32(28,78,63,215),
                    _=>new Color32(3,14,13,195)
                };
                if(!visible){color.r/=2;color.g/=2;color.b/=2;}
                if(Math.Abs(dx)+Math.Abs(dy)<=2)color=new Color32(245,255,225,255);
                pixels[y*MapWidth+x]=color;
            }
        }
    }
}
