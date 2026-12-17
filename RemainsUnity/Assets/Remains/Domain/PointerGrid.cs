using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // Geometry only. Exact hit tests and access rules run on the current state at selection.
    public abstract class PointerGrid<T> where T:class
    {
        private readonly Dictionary<Vector2Int,HashSet<T>> cells=new();
        private readonly Dictionary<string,(T item,RectInt range)> entries=new(StringComparer.Ordinal);
        private readonly List<T> large=new(),hits=new();
        private string worldId,branchId;
        protected string level;
        public int Count=>entries.Count;
        private static Vector2Int Cell(Vector2 p)=>Vector2Int.FloorToInt(p/2f);
        private static RectInt Range(Rect bounds)
        {
            // Keep oversized modded objects in one list rather than allocating a world-sized grid.
            if(bounds.width>16 || bounds.height>16)return default;
            var min=Cell(bounds.min);
            return new RectInt(min,Cell(bounds.max)-min+Vector2Int.one);
        }

        protected abstract string Prefix {get;}
        protected abstract WorldChangeKind Kind {get;}
        protected abstract List<T> Sources(WorldState world);
        protected abstract T Resolve(WorldState world,string id);
        protected abstract string Id(T item);
        protected abstract string Level(T item);
        protected abstract Rect Bounds(T item);
        protected virtual void Invalidate() {}

        public void Reconcile(WorldState world,string activeLevel,WorldChangeKind changes,IReadOnlyCollection<string> parts)
        {
            if(world==null || worldId!=world.worldId || branchId!=world.branchId || level!=activeLevel ||
                changes.Any(WorldChangeKind.Identity) || changes.Any(Kind) && parts==null)
            {
                cells.Clear();entries.Clear();large.Clear();hits.Clear();Invalidate();
                worldId=world?.worldId;branchId=world?.branchId;level=activeLevel;
                if(world!=null && level!=null)
                    foreach(var item in Sources(world))if(Level(item)==level)Update(Id(item),item);
                return;
            }
            if(level==null || !changes.Any(Kind))return;
            foreach(string part in parts)
            {
                if(!part.StartsWith(Prefix,StringComparison.Ordinal))continue;
                string id=part.Substring(Prefix.Length);
                Update(id,Resolve(world,id));
            }
        }

        protected bool Current(string id,T item)=>entries.TryGetValue(id,out var entry) && ReferenceEquals(entry.item,item);
        protected bool LocalGroup(Vector2 pointer,out HashSet<T> local)
        {
            local=null;
            return large.Count==0 && cells.TryGetValue(Cell(pointer),out local);
        }
        protected virtual void Changed(RectInt range) {}
        protected static bool Covers(RectInt range,Vector2 point)=>range.width==0 || range.Contains(Cell(point));
        protected void Update(string id,T item)
        {
            bool active=item!=null && Level(item)==level;
            var range=active?Range(Bounds(item)):default;
            if(active)Changed(range);
            if(entries.TryGetValue(id,out var old))
            {
                Changed(old.range);
                if(active && old.range.Equals(range) && ReferenceEquals(old.item,item))return;
                if(old.range.width==0)large.Remove(old.item);
                else foreach(var cell in old.range.allPositionsWithin)
                {
                    var list=cells[cell];
                    list.Remove(old.item);
                    if(list.Count==0)cells.Remove(cell);
                }
                entries.Remove(id);
            }
            if(!active)return;
            entries.Add(id,(item,range));
            if(range.width==0)large.Add(item);
            else foreach(var cell in range.allPositionsWithin)
            {
                if(!cells.TryGetValue(cell,out var list))cells.Add(cell,list=new HashSet<T>());
                list.Add(item);
            }
        }

        protected void ValidateContext(WorldState world,string activeLevel)
        {
            if(world.worldId!=worldId || world.branchId!=branchId || activeLevel!=level)
                throw new InvalidOperationException($"Не обновлены цели курсора: мир {world.worldId}, уровень {activeLevel}, индекс {worldId}/{level}.");
        }

        public List<T> Candidates(WorldState world,string activeLevel,Vector2 pointer)
        {
            ValidateContext(world,activeLevel);
            hits.Clear();
            if(cells.TryGetValue(Cell(pointer),out var local))hits.AddRange(local);
            hits.AddRange(large);
            return hits;
        }

        internal IEnumerable<T> IndexedItems()
        {
            foreach(var entry in entries.Values)yield return entry.item;
        }

        internal void Query(WorldState world,string activeLevel,Rect bounds,HashSet<T> result)
        {
            ValidateContext(world,activeLevel);
            result.Clear();
            var range=Range(bounds);
            if(range.width==0)
            {
                foreach(var entry in entries.Values)result.Add(entry.item);
                return;
            }
            foreach(var cell in range.allPositionsWithin)
                if(cells.TryGetValue(cell,out var local))result.UnionWith(local);
            result.UnionWith(large);
        }
    }
}
