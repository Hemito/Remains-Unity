using System.Collections.Generic;
using System.Threading.Tasks;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed partial class ExplorationField
    {
        // Only observed terrain, never markers, actors or the current visibility mask.
        private sealed class TerrainMemory
        {
            private const int Width=ExplorationArchive.MapSide;
            private sealed class Page
            {
                public Vector2Int Key;
                public readonly byte[] Tiles=new byte[Width*Width];
                public Task<byte[]> Loading;
                public bool Dirty,Queued;
            }

            private readonly Dictionary<Vector2Int,Page> pages=new();
            private readonly List<Page> pending=new();
            private readonly ExplorationArchive archive;
            private readonly string path;
            private Page current;
            private float nextSave;

            public TerrainMemory(ExplorationArchive archive,string level)
            {
                this.archive=archive;
                path=archive?.Level(level);
            }

            public Tile this[int x,int y]
            {
                get
                {
                    var page=Select(x,y,false);
                    return page==null?Tile.Unknown:(Tile)page.Tiles[Index(x,y)];
                }
                set
                {
                    var page=Select(x,y,true);
                    int index=Index(x,y);
                    if(page.Tiles[index]==(byte)value)return;
                    page.Tiles[index]=(byte)value;
                    if(archive==null)return;
                    page.Dirty=true;
                    Queue(page);
                }
            }

            private static int Index(int x,int y)=>(y&(Width-1))*Width+(x&(Width-1));
            private Page Select(int x,int y,bool write)
            {
                // Floor division at negative coordinates, with the same 16 m origin as REM1.
                var key=new Vector2Int((x&~(Width-1))/Width,(y&~(Width-1))/Width);
                if(current!=null && key==current.Key)return current;
                if(pages.TryGetValue(key,out current))return current;
                if(!write && archive==null)return null;
                current=new Page {Key=key};
                pages.Add(key,current);
                if(archive!=null)
                {
                    current.Loading=archive.LoadMap(path,key.x,key.y,(byte)Tile.OneWayLift);
                    Queue(current);
                }
                return current;
            }

            private void Queue(Page page)
            {
                if(page.Queued)return;
                page.Queued=true;
                pending.Add(page);
            }

            public bool Sync(bool final)
            {
                if(pending.Count==0)return false;
                bool save=final || Time.unscaledTime>=nextSave,restored=false;
                for(int i=pending.Count-1;i>=0;i--)
                {
                    var page=pending[i];
                    if(page.Loading!=null)
                    {
                        if(!final && !page.Loading.IsCompleted)continue;
                        var old=page.Loading.GetAwaiter().GetResult();
                        page.Loading=null;
                        if(old!=null)
                        {
                            // Fresh observations made during the asynchronous read win.
                            for(int j=0;j<old.Length;j++)
                                if(page.Tiles[j]==0 && old[j]!=0){page.Tiles[j]=old[j];restored=true;}
                        }
                    }
                    if(page.Dirty)
                    {
                        if(!save)continue;
                        archive.StoreMap(path,page.Key.x,page.Key.y,(byte[])page.Tiles.Clone());
                        page.Dirty=false;
                    }
                    page.Queued=false;
                    pending.RemoveAt(i);
                }
                if(save && !final)nextSave=Time.unscaledTime+1;
                return restored;
            }

#if UNITY_EDITOR
            public (int known,int capacity) Measure()
            {
                int known=0;
                foreach(var page in pages.Values)
                    foreach(byte tile in page.Tiles)if(tile!=0)known++;
                return (known,pages.Count*Width*Width);
            }
#endif
        }
    }
}
