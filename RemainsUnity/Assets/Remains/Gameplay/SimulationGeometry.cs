using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Networking;
using Remains.Diagnostics;

namespace Remains.Gameplay
{
    // Rebuilt on world changes, never while stepping physics.
    public sealed class SimulationGeometry : IDisposable
    {
        private readonly Dictionary<string,RoomDoorGeometry> rooms=new();
        private readonly Func<string,RoomLayout> load;
        private readonly CoopSession session;
        private readonly Dictionary<string,(long,string,string,string,string)> sources=new();
        private string worldId;
        // Kept outside rooms: no simulation or obstacle updates during a solo interior visit.
        private RoomDoorGeometry parent;
        private (long,string,string,string,string) parentSource;
        private WorldState reconciledWorld;
#if UNITY_EDITOR
        public int MembershipScans {get;private set;}
#endif
        private string stagedWorld,stagedLevel;
        private (long,string,string,string,string) stagedSource;
        private RoomDoorGeometry stagedEntry;
        private bool stagedReady;
        public long TopologyVersion {get;private set;}
        public event Action<string,RoomLayout,long> OcclusionChanged;
        internal event Action<string,UnityEngine.Rect> BlockRemoved;
        private readonly List<UnityEngine.Rect> broken=new();
        public IEnumerable<string> LoadedLevels=>rooms.Keys;
        public SimulationGeometry(Func<string,RoomLayout> load)=>this.load=load??throw new ArgumentNullException(nameof(load));
        public SimulationGeometry(CoopSession session):this(level=>RoomLayout.Load(level,session.World))
        {this.session=session??throw new ArgumentNullException(nameof(session));session.Changed+=OnSessionChanged;}
        private void OnSessionChanged()=>Reconcile(session.World,session.LastChange);
        // What the layout of one level is made from. A factory created elsewhere changes the world's lists, not this level:
        // its RoomLayout must stay the same object, because the light and movement of whoever stands there are bound to it.
        private static (long,string,string,string,string) Source(WorldState world,string level)
        {
            if(world.rooms==null || world.factories==null) throw new ArgumentException("Мир: отсутствует список локаций или заводов.");
            level=WorldFactories.ParentLevel(level);
            var factory=world.factories.Find(item=>item?.level==level);
            return (world.seed,world.rooms.Find(item=>item?.level==level)?.definition,factory?.definition,factory?.contentFingerprint,factory?.layout);
        }
        public void Dispose()
        {
            if(session!=null) session.Changed-=OnSessionChanged;
            reconciledWorld=null;parent=null;rooms.Clear();sources.Clear();ClearEntryPreparation();OcclusionChanged=null;BlockRemoved=null;
        }
        // Preparation has no live world or simulation owner. The same reviewed geometry
        // is adopted only after the ordinary Welcome publishes the matching world.
        public RoomLayout PrepareEntry(WorldState viewWorld,string level)
        {
            if(viewWorld==null || string.IsNullOrWhiteSpace(viewWorld.worldId) || string.IsNullOrWhiteSpace(level))
                throw new ArgumentException("Подготовка входа: не указаны мир или локация.");
            var source=Source(viewWorld,level);
            if(stagedEntry==null || stagedWorld!=viewWorld.worldId || stagedLevel!=level || stagedSource!=source)
            {
                stagedEntry=new RoomDoorGeometry(RoomLayout.Load(level,viewWorld));
                stagedWorld=viewWorld.worldId;stagedLevel=level;stagedSource=source;
            }
            stagedEntry.Room.BindLifts(viewWorld,level);
            stagedReady=false;stagedEntry.Reconcile(viewWorld.doors,level,viewWorld.wallBlocks);
            return stagedEntry.Room;
        }
        public long EntryOcclusionRevision(RoomLayout expected)
        {
            RequireEntry(expected);return stagedEntry.OcclusionRevision;
        }
        public void MarkEntryPrepared(RoomLayout expected) {RequireEntry(expected);stagedReady=true;}
        private void RequireEntry(RoomLayout expected)
        {
            if(stagedEntry==null || !ReferenceEquals(stagedEntry.Room,expected))
                throw new InvalidOperationException("Подготовка входа ссылается на другую геометрию локации.");
        }
        public void ClearEntryPreparation()
        {stagedEntry=null;stagedWorld=stagedLevel=null;stagedSource=default;stagedReady=false;}
        // changes: what the notification changed; door geometry of a loaded level is re-checked only for doors.
        // The server mutates a world in place on travel, including on the local host.
        // Checking the connected roster is cheap. Only a change of occupied levels
        // requires a full membership reconciliation and parent-room handoff.
        private readonly HashSet<string> occupied=new(StringComparer.Ordinal);
        public RoomLayout InteractionRoom(WorldState world,IReadOnlyList<ActorState> players,string level)
        {
            occupied.Clear();
            for(int i=0;i<players.Count;i++)
                if(players[i].connected && players[i].player) occupied.Add(players[i].level);
            var changes=WorldChangeKind.Doors|WorldChangeKind.WallBlocks;
            if(!rooms.ContainsKey(level) || !occupied.SetEquals(rooms.Keys)) changes|=WorldChangeKind.Actors;
            Reconcile(world,changes);
            return Get(level);
        }

        public void Reconcile(WorldState world,WorldChangeKind changes=WorldChangeKind.All)
        {
            using var timing=TransitionTiming.Measure("geometry.reconcile",world?.worldId);
            if(world!=null && ReferenceEquals(world,reconciledWorld) && worldId==world.worldId && stagedEntry==null &&
                !changes.Any(WorldChangeKind.Actors|WorldChangeKind.Skeleton|WorldChangeKind.Factories))
            {
                if(changes.Any(WorldChangeKind.Doors|WorldChangeKind.WallBlocks))
                    foreach(var pair in rooms) RefreshObstacles(world,pair.Key,pair.Value,changes);
                return;
            }
            reconciledWorld=null;
#if UNITY_EDITOR
            if(world!=null) MembershipScans++;
#endif
            if(worldId!=world?.worldId) {parent=null;rooms.Clear();sources.Clear();worldId=world?.worldId;TopologyVersion++;}
            var required=world==null?new HashSet<string>():new HashSet<string>(world.actors.Where(a=>a.player && a.connected).Select(a=>a.level));
            if(stagedEntry!=null && world!=null && required.Contains(stagedLevel))
            {
                if(!stagedReady || stagedWorld!=world.worldId || stagedSource!=Source(world,stagedLevel))
                    throw new InvalidOperationException($"Вход завершён до готовности согласованной геометрии: world={world.worldId}, level={stagedLevel}, ready={stagedReady}.");
                rooms[stagedLevel]=stagedEntry;sources[stagedLevel]=stagedSource;ClearEntryPreparation();TopologyVersion++;
            }
            bool Visiting(string id)=>required.Any(child=>child!=id && WorldFactories.ParentLevel(child)==id);
            if(parent!=null && ((!required.Contains(parent.Room.id) && !Visiting(parent.Room.id)) ||
                parentSource!=Source(world,parent.Room.id) || rooms.ContainsKey(parent.Room.id)))parent=null;
            foreach(string level in rooms.Keys.Where(level=>!required.Contains(level) || sources[level]!=Source(world,level)).ToArray())
            {
                if(rooms[level].Room.id==level && Visiting(level) && sources[level]==Source(world,level))
                {parent=rooms[level];parentSource=sources[level];}
                rooms.Remove(level);sources.Remove(level);TopologyVersion++;
            }
            foreach(string level in required)
            {
                bool created=false;
                if(!rooms.TryGetValue(level,out var geometry))
                {
                    if(parent?.Room.id==level){geometry=parent;parent=null;}
                    else geometry=new RoomDoorGeometry(load(level));
                    rooms.Add(level,geometry);sources.Add(level,Source(world,level));TopologyVersion++;created=true;
                }
                if(created || changes.Any(WorldChangeKind.Skeleton|WorldChangeKind.Identity))
                    geometry.Room.BindLifts(world,level);
                if(created || changes.Any(WorldChangeKind.Doors|WorldChangeKind.WallBlocks))
                    RefreshObstacles(world,level,geometry,created?WorldChangeKind.All:changes,created);
            }
            reconciledWorld=world;
        }
        private void RefreshObstacles(WorldState world,string level,RoomDoorGeometry geometry,WorldChangeKind changes,bool created=false)
        {
            // A loaded snapshot is not a destruction event. Reuse the collision delta, never rescan the map for effects.
            broken.Clear();
            bool observe=!created && BlockRemoved!=null && changes.Any(WorldChangeKind.WallBlocks);
            if(geometry.Reconcile(world.doors,level,world.wallBlocks,changes,observe?broken:null))
                OcclusionChanged?.Invoke(level,geometry.Room,geometry.OcclusionRevision);
            foreach(var bounds in broken) BlockRemoved?.Invoke(level,bounds);
        }
        public RoomLayout Get(string level)=>rooms.TryGetValue(level,out var room)?room.Room:
            throw new InvalidOperationException($"Не загружена геометрия активной локации: level={level}.");
        public RoomLayout Find(string level)=>level!=null && rooms.TryGetValue(level,out var room)?room.Room:null;
        public long OcclusionRevision(string level)=>rooms.TryGetValue(level,out var room)?room.OcclusionRevision:
            throw new InvalidOperationException($"Не загружены препятствия активной локации: level={level}.");
    }
}
