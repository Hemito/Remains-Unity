using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;

namespace Remains.Gameplay
{
    // Keeps the RoomLayout identity stable for controllers that retain it.
    // Only the derived obstacle array changes; authored surfaces are immutable input.
    internal sealed class RoomDoorGeometry
    {
        public RoomLayout Room {get;}
        public long OcclusionRevision {get;private set;}
        private RoomSurface[] authored;
        private readonly TerrainCuts cuts;
        private bool cutsChanged;
        private RoomSurfaceIndex authoredIndex,publishedIndex;
        private (float x,float y,float width,float height)[] publishedSolids;
        private readonly Dictionary<string,RoomSurface> previousDoors=new(StringComparer.Ordinal);
        private readonly HashSet<string> ids=new(StringComparer.Ordinal);
        private readonly List<RoomSurface> selected=new();
        private readonly Dictionary<string,RoomSurface> blockSurfaces=new(StringComparer.Ordinal);
        private RoomSurface[] previousBlocks=Array.Empty<RoomSurface>();
        private RoomSurface[] doorSurfaces;
        public RoomDoorGeometry(RoomLayout room)
        {
            Room=room??throw new ArgumentNullException(nameof(room));
            authored=room.platforms??throw new ArgumentException("У комнаты нет поверхностей.");
            RoomSurfaces.Prepare(Room);
            authoredIndex=publishedIndex=Room.surfaceIndex;
            if(room.terrain!=null)cuts=new TerrainCuts(authoredIndex,room.terrain);
            publishedSolids=Array.Empty<(float,float,float,float)>();
        }
        public bool Reconcile(IReadOnlyList<DoorState> doors,string level,IReadOnlyList<WallBlockState> blocks=null,
            WorldChangeKind changes=WorldChangeKind.All,List<UnityEngine.Rect> broken=null)
        {
            var solidBlocks=doorSurfaces==null || changes.Any(WorldChangeKind.WallBlocks)?ReadBlocks(blocks,level,broken):previousBlocks;
            cutsChanged=cuts!=null && (doorSurfaces==null || changes.Any(WorldChangeKind.WallBlocks)) && cuts.Refresh(blocks,level,broken);
            if(cutsChanged)
            {
                authoredIndex=cuts.Kept;authored=authoredIndex.Source;
                if(cuts.Pieces.Count>0)solidBlocks=solidBlocks.Concat(cuts.Pieces).ToArray();
            }
            else if(cuts?.Pieces.Count>0 && !ReferenceEquals(solidBlocks,previousBlocks))
                solidBlocks=solidBlocks.Concat(cuts.Pieces).ToArray();
            bool blocksChanged=cutsChanged || !previousBlocks.SequenceEqual(solidBlocks);
            if(doorSurfaces!=null && !changes.Any(WorldChangeKind.Doors))
                return blocksChanged && Publish(solidBlocks);

            if(doors==null) throw new InvalidOperationException("В состоянии мира отсутствует список дверей.");
            selected.Clear();ids.Clear();
            foreach(var door in doors)
            {
                if(door==null) throw new InvalidOperationException("В состоянии мира сохранена пустая дверь.");
                door.Validate();
                if(!ids.Add(door.id)) throw new InvalidOperationException("Повторный ID двери: "+door.id);
                if(door.level!=level || !door.Blocks) continue;
                previousDoors.TryGetValue(door.id,out var surface);
                selected.Add(DoorGeometry.BlockingSurface(door,surface));
            }
            if(doorSurfaces!=null && selected.SequenceEqual(doorSurfaces))
                return blocksChanged && Publish(solidBlocks);

            doorSurfaces=selected.ToArray();
            previousDoors.Clear();
            foreach(var surface in doorSurfaces) previousDoors.Add(surface.sourceDoorId,surface);
            return Publish(solidBlocks);
        }

        private bool Publish(RoomSurface[] solidBlocks)
        {
            // A tool may explicitly rebuild after editing authored surfaces in place. Do not
            // retain the old authored buckets across that publication, even if refs are stable.
            if(!ReferenceEquals(Room.surfaceIndex,publishedIndex)) authoredIndex=new RoomSurfaceIndex(authored);
            using(Remains.Diagnostics.FrameHitchLog.Section("Двери и блоки: состав поверхностей"))
            {
                if(doorSurfaces.Length==0 && solidBlocks.Length==0) Room.platforms=authored;
                else
                {
                    var composed=new RoomSurface[authored.Length+doorSurfaces.Length+solidBlocks.Length];
                    authored.CopyTo(composed,0);
                    // ActorBodySupport caches the non-door prefix, including blocks and split runs.
                    solidBlocks.CopyTo(composed,authored.Length);
                    doorSurfaces.CopyTo(composed,authored.Length+solidBlocks.Length);
                    Room.platforms=composed;
                }
            }
            using(Remains.Diagnostics.FrameHitchLog.Section("Двери: индекс поверхностей")) RoomSurfaces.PrepareAppended(Room,authoredIndex);
            publishedIndex=Room.surfaceIndex;
            previousBlocks=solidBlocks;
            (float x,float y,float width,float height)[] solids;
            using(Remains.Diagnostics.FrameHitchLog.Section("Двери и блоки: сравнение препятствий")) solids=SolidShape(Room.platforms,authored.Length);
            if(!cutsChanged && publishedSolids.SequenceEqual(solids)) return false;
            publishedSolids=solids;OcclusionRevision++;return true;
        }
        // Compare actual composed obstacles, independent of door IDs, texture, HP or list order. Only the door
        // surfaces and wall blocks (appended after authored surfaces): sorting all ~7900 factory
        // surfaces on every door change compared the same authored part each time.
        private RoomSurface[] ReadBlocks(IReadOnlyList<WallBlockState> blocks,string level,List<UnityEngine.Rect> broken)
        {
            if(Room.wallBlocks.Length==0) return Array.Empty<RoomSurface>();
            if(blocks==null) throw new InvalidOperationException($"Нет состояния разрушаемых блоков уровня {level}.");
            var byId=blocks.Where(block=>block.level==level).ToDictionary(block=>block.id,StringComparer.Ordinal);
            var solids=new List<RoomSurface>(Room.wallBlocks.Length);
            foreach(var definition in Room.wallBlocks)
            {
                string id=definition.WorldId(level);
                if(!byId.TryGetValue(id,out var block)) throw new InvalidOperationException($"Блок {id} не установлен в состоянии мира.");
                if(block.Destroyed)
                {
                    if(blockSurfaces.Remove(id)) broken?.Add(new UnityEngine.Rect(definition.x,definition.y,definition.width,definition.height));
                    continue;
                }
                if(!blockSurfaces.TryGetValue(id,out var surface))
                {
                    surface=new RoomSurface {x=definition.x,y=definition.y,width=definition.width,height=definition.height,
                        texture=definition.texture,sourceWallBlockId=id};
                    blockSurfaces.Add(id,surface);
                }
                solids.Add(surface);
            }
            return solids.ToArray();
        }

        private static (float x,float y,float width,float height)[] SolidShape(RoomSurface[] surfaces,int start)
            =>surfaces.Skip(start).Where(surface=>!surface.oneWay).Select(surface=>(surface.x,surface.y,surface.width,surface.height))
                .OrderBy(shape=>shape.x).ThenBy(shape=>shape.y).ThenBy(shape=>shape.width).ThenBy(shape=>shape.height).ToArray();
    }
}
