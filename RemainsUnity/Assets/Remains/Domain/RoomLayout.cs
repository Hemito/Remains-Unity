using System;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable] public sealed class RoomSurface { public float x,y,width,height; public string texture,movementSound; [NonSerialized] public string sourceDoorId,sourceWallBlockId; [NonSerialized] public bool transparentOpening; [NonSerialized] internal PropState supportBody; public bool oneWay,shotsPassThrough; public int slopeDirection; }
    public enum LadderFacing { [InspectorName("Влево")] Left=-1, [InspectorName("Вправо")] Right=1 }
    [Serializable] public sealed class RoomLadder { public float x,bottom,top,movementOffset,artworkOffset; public LadderFacing facing=LadderFacing.Right; public string texture="floor",artwork; public bool nativeScale; }
    [Serializable] public sealed class RoomArtwork { public float x,y,width,height,shade=1; public string texture; public int order,slopeDirection; public bool repeat,stretchY,selfIlluminated,backgroundLighting; }
    // Spikes of the level (SpikeCatalog, loc/Trap.as): the hurting box and the danger (locDifLevel) of its room.
    [Serializable] public sealed class RoomSpike { public string id,definition; public float x,y,width,height,danger; }
    // A bed to lie on (BedRest): its box, bottom-left corner, the top is where a resting body lies.
    [Serializable] public sealed class RoomRest
    {
        public string id;public float x,y,width,height;
        // What it is called in the action hint, accusative («лечь на …»); empty — a bed. Its head end is on the right.
        public string label;public bool headRight;
    }
    [Serializable] public sealed class RoomLayout
    {
        // Adapters replace whole arrays. Shared geometry stays read-only until CreateLayout makes a deep copy.
        internal RoomLayout ForContentInstallation()=>(RoomLayout)MemberwiseClone();
        public string id,lightingProfile,movementSound;
        // A loaded instance has a world address distinct from its authored layout ID.
        // Standalone layouts (no world binding) are addressed by their own ID.
        [NonSerialized] string loadedLevel;
        internal string LevelId=>loadedLevel??id;
        [InspectorName("Запрет пространственной магии")] public bool spatialMagicDisabled;
        [InspectorName("Запрет спутников")] public bool companionsDisabled;
        public bool CompanionsDisabledAt(Vector2 position)=>templateOptionAt?.Invoke(position,"petoff")??companionsDisabled;
        [InspectorName("Запрет левитации")] public bool levitationDisabled;
        [InspectorName("Открытое небо")] public bool openSky;
        [NonSerialized] public Func<Vector2,string,bool> templateOptionAt;
        [NonSerialized] public Func<Vector2,Rect> templateBounds;
        public Rect BoundsAt(Vector2 position)=>templateBounds==null?Rect.MinMaxRect(left,bottom,right,top):templateBounds(position);
        public bool IsOpenSkyAt(Vector2 position)=>templateOptionAt?.Invoke(position,"sky")??openSky;
        public bool IsLevitationDisabledAt(Vector2 position)=>templateOptionAt?.Invoke(position,"levitoff")??levitationDisabled;
        public bool IsSpatialMagicDisabledAt(Vector2 position)=>templateOptionAt?.Invoke(position,"portoff")??spatialMagicDisabled;
        public float left,right;
        public float bottom,top=7,spawnX,spawnY;
        [NonSerialized] public TerrainDurability terrain;
        public RoomSurface[] platforms;
        public RoomLadder[] ladders;
        public RoomArtwork[] artwork;
        public RoomSpike[] spikes=Array.Empty<RoomSpike>();
        public CraftingStation[] stations=Array.Empty<CraftingStation>();
        public RoomRest[] beds=Array.Empty<RoomRest>();
        [InspectorName("Разрушаемые блоки")] public RoomWallBlock[] wallBlocks=Array.Empty<RoomWallBlock>();
        [Min(1),InspectorName("Версия набора разрушаемых блоков")] public int wallBlockContentVersion=1;
        [NonSerialized] public Func<Vector2,bool,float> radiationAt;
        [NonSerialized] public Func<Vector2,WaterContact.Dose> waterDamageAt;
        [NonSerialized] public Content.PinkCloudField pinkClouds;
        [NonSerialized] public Func<Vector2,(float range,float waterOpacity)> sightAt;
        [NonSerialized] public RoomWater water;
        public WaterDepth WaterAt(Vector2 feet,float height)=>water?.Sample(feet,height)??WaterDepth.Dry;
        [NonSerialized] public System.Collections.Generic.IReadOnlyDictionary<string,string> wakeAfterDefeat;
        [NonSerialized] public Vector2? alicornArena;
        [NonSerialized] public System.Collections.Generic.Dictionary<string,Vector2> ultraArenas;
        [NonSerialized] public System.Collections.Generic.HashSet<string> stationaryWhenCalm;
        [NonSerialized] public System.Collections.Generic.Dictionary<string,float> observationOffsets;
        public float ObservationOffset(string id)=>id!=null && observationOffsets!=null &&
            observationOffsets.TryGetValue(id,out var offset)?offset:0;
        [NonSerialized] public System.Collections.Generic.HashSet<string> ignoresBroadcast;
        [NonSerialized] public System.Collections.Generic.Dictionary<string,TurretTrack> wallPatrol;
        [NonSerialized] public System.Collections.Generic.Dictionary<string,float> concealedSight;

        public const string TurretWatch="watch";
        public float TurretSightScale(ActorState actor)
        {
            if(concealedSight==null || actor.turretControl!=TurretControl.Normal ||
                actor.creature?.mode is not (null or TurretWatch))return 1f;
            return concealedSight.TryGetValue(actor.id,out float scale)?scale:1f;
        }
        [NonSerialized] public RoomPortal[] portals=Array.Empty<RoomPortal>();
        [NonSerialized] public RoomLift[] lifts=Array.Empty<RoomLift>();
        public void BindLifts(WorldState world,string level)
        {
            foreach(var lift in lifts)lift.Bind(world,level);
        }
        public float GravityAt(Vector2 point)
        {
            foreach(var lift in lifts)
                if(lift.Active && lift.Bounds.Contains(point))return lift.Gravity;
            return 1f;
        }
        [NonSerialized] public TravelPoint[] travelPoints;
        [NonSerialized] public DynamicSurfaceFrame dynamicSurfaces;
        [NonSerialized] internal BodyTopIndex bodyTopIndex;
        [NonSerialized] public System.Collections.Generic.List<RoomSurface> bodySurfaces;   // BodyTopSurfaces: actor movement only
        [NonSerialized] internal RoomSurfaceIndex surfaceIndex;
        public static RoomLayout Load(string level="factory:0")
            =>Load(level,null);
        public static RoomLayout Load(string level,WorldState world)
        {
            var source=Remains.Content.RoomAuthoring.Load(level,world);
            var result=source.CreateLayout(campaign:world?.campaign!=null);
            result.loadedLevel=level;
            result.travelPoints=source.TravelPoints(level,world);
            if(result.platforms==null || result.ladders==null || result.left>=result.right)
                throw new InvalidOperationException($"Некорректная геометрия комнаты: {result.id}.");
            RoomSurfaces.Prepare(result);
            return result;
        }
    }
}
