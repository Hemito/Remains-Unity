using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    // Sleeping NPCs can enter a frame through a nearby bucket, an authoritative pose,
    // or a state change. Only previously active actors can move locally between events.
    public sealed class ActorFrameIndex
    {
        private const float CellSize=24;
        private sealed class Entry
        {
            public ActorState Actor;
            public (string Level,int X,int Y) Cell;
            public long Order;
            public bool HasEffect;
        }
        private readonly Dictionary<string,Entry> entries=new(StringComparer.Ordinal);
        private readonly Dictionary<(string Level,int X,int Y),HashSet<Entry>> cells=new();
        private readonly Dictionary<string,HashSet<Entry>> always=new(StringComparer.Ordinal);
        private readonly Dictionary<string,HashSet<Entry>> effects=new(StringComparer.Ordinal);
        private readonly List<ActorState> players=new(),frame=new();
        private readonly HashSet<Entry> selected=new();
        private readonly List<Entry> ordered=new();
        private string worldId,branchId;
        private long order;
        public IReadOnlyList<ActorState> Frame=>frame;
        public IReadOnlyList<ActorState> Players=>players;
        public int Visited {get;private set;}
        public ActorState Find(string id)=>id!=null && entries.TryGetValue(id,out var entry)?entry.Actor:null;
        // Simulation holds the selected references for its whole step. Presentation runs later,
        // after network events may have replaced or removed a selected actor.
        public ActorState CurrentAt(int slot)=>Find(frame[slot].id);
        private readonly Dictionary<(string Level,int X,int Y),List<FireState>> fireCells=new();
        private readonly Stack<List<FireState>> fireLists=new();
        public int FireVisited {get;private set;}

        // Motion since Select can put an actor across a cell boundary. Refresh those entries
        // before querying, and keep ongoing effects even outside all patch cells.
        public void BeginFireContacts()
        {
            foreach(var actor in frame) Observe(actor);
            foreach(var list in fireCells.Values){list.Clear();fireLists.Push(list);}
            fireCells.Clear();selected.Clear();ordered.Clear();FireVisited=0;
            foreach(var bucket in effects.Values)
                foreach(var entry in bucket)selected.Add(entry);
        }

        public void IncludeFireContacts(FireState fire,IReadOnlyList<FirePatch> patches)
        {
            for(int i=0;i<patches.Count;i++)
            {
                var patch=patches[i];
                float reach=patch.radius+FireRules.Reach+Anatomy.MaxMovementExtent;
                int right=Cell(patch.position.x+reach),top=Cell(patch.position.y+reach);
                for(int x=Cell(patch.position.x-reach);x<=right;x++)
                for(int y=Cell(patch.position.y-reach);y<=top;y++)
                {
                    var key=(fire.level,x,y);
                    if(!cells.TryGetValue(key,out var bucket))continue;
                    if(!fireCells.TryGetValue(key,out var nearby))
                    {
                        nearby=fireLists.Count>0?fireLists.Pop():new List<FireState>();
                        fireCells.Add(key,nearby);
                        foreach(var entry in bucket){FireVisited++;selected.Add(entry);}
                    }
                    if(nearby.Count==0 || nearby[nearby.Count-1]!=fire)nearby.Add(fire);
                }
            }
        }

        public IReadOnlyList<FireState> NearbyFires(ActorState actor)=>
            fireCells.TryGetValue(Key(actor),out var nearby)?nearby:Array.Empty<FireState>();

        public void CollectFireContacts(List<ActorState> output)
        {
            output.Clear();
            ordered.Clear();ordered.AddRange(selected);
            ordered.Sort((a,b)=>a.Order.CompareTo(b.Order));
            foreach(var entry in ordered)output.Add(entry.Actor);
        }

        public void CollectBurning(List<ActorState> output)
        {
            output.Clear();
            foreach(var bucket in effects.Values)
                foreach(var entry in bucket) output.Add(entry.Actor);
        }

        // Presentation needs the original actor order, including effects beyond the camera's activity window.
        public int CollectFlames(string level,double now,List<ActorState> output)
        {
            output.Clear();
            if(!effects.TryGetValue(level,out var bucket))return 0;
            ordered.Clear();
            foreach(var entry in bucket)
            {
                var actor=entry.Actor;
                if(actor.burnLevel==level && actor.burnUntil>now && ActorPresence.IsPresent(actor))ordered.Add(entry);
            }
            ordered.Sort((a,b)=>a.Order.CompareTo(b.Order));
            foreach(var entry in ordered)output.Add(entry.Actor);
            return bucket.Count;
        }

        public void Reconcile(WorldState world,IReadOnlyCollection<string> parts=null)
        {
            if(world==null || worldId!=world.worldId || branchId!=world.branchId || parts==null)
            {
                if(worldId!=world?.worldId || branchId!=world?.branchId) frame.Clear();
                branchId=world?.branchId;pointerActors.Clear();pointerHits.Clear();
                worldId=world?.worldId;
                entries.Clear();cells.Clear();always.Clear();effects.Clear();players.Clear();order=0;
                if(world!=null) foreach(var actor in world.actors) Add(actor);
                return;
            }
            foreach(string part in parts)
            {
                if(!part.StartsWith("actors:",StringComparison.Ordinal)) continue;
                string id=part.Substring(7);
                var actor=world.Find(id);
                if(!entries.TryGetValue(id,out var entry))
                {
                    if(actor!=null) Add(actor);
                    continue;
                }
                if(ReferenceEquals(actor,entry.Actor)) {Observe(actor);continue;}
                if(entry.Actor.player) players.Remove(entry.Actor);
                if(actor==null)
                {
                    Unlink(entry);entries.Remove(id);
                    continue;
                }
                entry.Actor=actor;
                if(actor.player) players.Add(actor);
                Observe(actor);
            }
        }

        public void Observe(ActorState actor)
        {
            if(actor==null || !entries.TryGetValue(actor.id,out var entry) || !ReferenceEquals(entry.Actor,actor)) return;
            var cell=Key(actor);
            if(cell!=entry.Cell) {Unlink(entry);Link(entry,cell);}
            UpdateAlways(entry);
        }

        public void Select(ActorActivity activity,string visibleLevel,Rect visibleArea)
        {
            foreach(var actor in frame) Observe(actor);
            frame.Clear();selected.Clear();ordered.Clear();Visited=0;
            var levels=activity.Connected.EnumerateLevels();
            while(levels.MoveNext())
                if(always.TryGetValue(levels.Current,out var required))
                    foreach(var entry in required)
                    {
                        Visited++;
                        if(activity.Active(entry.Actor)) selected.Add(entry);
                    }
            var connected=activity.Connected.Players;
            for(int i=0;i<connected.Count;i++)
            {
                var player=connected[i];
                Query(player.level,Rect.MinMaxRect(player.x-NpcActivity.HalfWidth,player.y-NpcActivity.HalfHeight,
                    player.x+NpcActivity.HalfWidth,player.y+NpcActivity.HalfHeight),activity);
            }
            if(visibleLevel!=null) Query(visibleLevel,visibleArea,activity);
            ordered.AddRange(selected);
            ordered.Sort((a,b)=>a.Order.CompareTo(b.Order));
            foreach(var entry in ordered) frame.Add(entry.Actor);
        }

        private readonly List<ActorState> pointerActors=new();
        private readonly List<Entry> pointerHits=new();
        // Borrowed until the next cursor query. Keep world order for overlapping allies.
        public IReadOnlyList<ActorState> AtPointer(string level,Vector2 cursor)
        {
            pointerActors.Clear();pointerHits.Clear();
            float extent=Anatomy.MaxMovementExtent;
            int right=Cell(cursor.x+extent),top=Cell(cursor.y);
            for(int x=Cell(cursor.x-extent);x<=right;x++)
                for(int y=Cell(cursor.y-extent);y<=top;y++)
                    if(cells.TryGetValue((level,x,y),out var bucket))
                        foreach(var entry in bucket)
                            if(InventorySource.BodyBounds(entry.Actor).Contains(cursor))pointerHits.Add(entry);
            if(pointerHits.Count>1)pointerHits.Sort((a,b)=>a.Order.CompareTo(b.Order));
            foreach(var entry in pointerHits)pointerActors.Add(entry.Actor);
            return pointerActors;
        }

        // Whole cells, in world order. The caller still evaluates the actual source position.
        public void CollectInCells(string level,Vector2 center,float radius,List<ActorState> output)
        {
            ordered.Clear();output.Clear();
            int right=Cell(center.x+radius),top=Cell(center.y+radius);
            for(int x=Cell(center.x-radius);x<=right;x++)
            for(int y=Cell(center.y-radius);y<=top;y++)
                if(cells.TryGetValue((level,x,y),out var bucket))ordered.AddRange(bucket);
            if(ordered.Count>1)ordered.Sort((a,b)=>a.Order.CompareTo(b.Order));
            foreach(var entry in ordered)output.Add(entry.Actor);
        }

        public void NearbyNpcs(ActorState observer,float radius,List<ActorState> output)
        {
            output.Clear();
            for(int x=Cell(observer.x-radius);x<=Cell(observer.x+radius);x++)
                for(int y=Cell(observer.y-radius);y<=Cell(observer.y+radius);y++)
                    if(cells.TryGetValue((observer.level,x,y),out var bucket))
                        foreach(var entry in bucket)
                        {
                            var other=entry.Actor;
                            if(!other.player && other.id!=observer.id && !other.down && other.health>0 &&
                                NpcPost.HostileNpc(other) && !ActorPresence.Hidden(other) &&
                                Remains.Content.ActorTypes.Get(other.actorType).combatAi) output.Add(other);
                        }
        }

        private void Query(string level,Rect area,ActorActivity activity)
        {
            int right=Cell(area.xMax),top=Cell(area.yMax);
            for(int x=Cell(area.xMin);x<=right;x++)
            for(int y=Cell(area.yMin);y<=top;y++)
                if(cells.TryGetValue((level,x,y),out var bucket)) foreach(var entry in bucket)
                {
                    Visited++;
                    if(activity.Active(entry.Actor)) selected.Add(entry);
                }
        }

        private void Add(ActorState actor)
        {
            var entry=new Entry {Actor=actor,Order=order++};
            entries.Add(actor.id,entry);
            if(actor.player) players.Add(actor);
            Link(entry,Key(actor));UpdateAlways(entry);
        }
        private void UpdateAlways(Entry entry)
        {
            var actor=entry.Actor;
            if(actor.player || actor.attackBusy || actor.id==CampaignFinal.ShipId || ActorSessionRules.IsPassive(actor) || ActorHoldRules.Active(actor))
            {
                if(!always.TryGetValue(actor.level,out var required))always.Add(actor.level,required=new());
                required.Add(entry);
            }
            else RemoveAlways(entry);
            if(string.IsNullOrEmpty(actor.burnLevel) && actor.acidPulses==0) RemoveEffect(entry);
            else if(!entry.HasEffect)
            {
                if(!effects.TryGetValue(actor.level,out var bucket))effects.Add(actor.level,bucket=new());
                bucket.Add(entry);entry.HasEffect=true;
            }
        }
        private void RemoveEffect(Entry entry)
        {
            if(!entry.HasEffect)return;
            string level=entry.Cell.Level;
            var bucket=effects[level];
            bucket.Remove(entry);entry.HasEffect=false;
            if(bucket.Count==0)effects.Remove(level);
        }
        private static int Cell(float position)=>Mathf.FloorToInt(position/CellSize);
        private static (string Level,int X,int Y) Key(ActorState actor)=>(actor.level,Cell(actor.x),Cell(actor.y));
        private void Link(Entry entry,(string Level,int X,int Y) cell)
        {
            entry.Cell=cell;
            if(!cells.TryGetValue(cell,out var bucket)) cells.Add(cell,bucket=new());
            bucket.Add(entry);
        }
        private void RemoveAlways(Entry entry)
        {
            string level=entry.Cell.Level;
            if(always.TryGetValue(level,out var required) && required.Remove(entry) && required.Count==0)
                always.Remove(level);
        }
        private void Unlink(Entry entry)
        {
            RemoveAlways(entry);RemoveEffect(entry);
            var bucket=cells[entry.Cell];
            bucket.Remove(entry);
            if(bucket.Count==0) cells.Remove(entry.Cell);
        }
    }
}
