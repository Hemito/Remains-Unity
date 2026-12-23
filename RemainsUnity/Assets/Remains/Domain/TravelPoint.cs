using System;
using UnityEngine;

namespace Remains.Domain
{
    public enum TravelPointKind { Map, Exit, Interior, TrialFinish, Lift, Checkpoint }
    [Serializable] public sealed class TravelPoint
    {
        public string id,level,destination,arrivalPoint,title,trialId;
        [NonSerialized] internal string arenaKey;
        public TravelPointKind kind;
        public int liftBand;
        public double holdSeconds;
        public bool AcceptsDuration(double seconds)=>double.IsFinite(seconds) && seconds>=holdSeconds;
        public bool OpensMap=>kind is TravelPointKind.Map or TravelPointKind.Lift;
        public bool Interactable(WorldState world,ActorState actor,RoomLayout room)=>
            (kind==TravelPointKind.Lift ? room!=null && LiftAccess.WithinReach(actor,this,room) : Rejection(actor)==null) &&
            CanSelect(world,actor);
        public bool CanSelect(WorldState world,ActorState actor)=>!hiddenCheckpoint && Available(world) && !Locked(world) &&
            (!CampArena.IsLevel(destination) || CampArena.CanEnter(world,actor,this)) &&
            (kind!=TravelPointKind.Lift || LiftAccess.Granted(world,actor,id)) &&
            (checkpointCode==null || CampaignCheckpoints.Status(world?.campaign,actor?.id,this)==
                (kind==TravelPointKind.Checkpoint?CampaignCheckpoints.Phase.Open:CampaignCheckpoints.Phase.Active));
        public float x,y,width,height,range,arrivalX,arrivalY;
        // Set only from an authored interior hatch. The host resolves the point itself.
        public float dropClearance;
        public bool exitInPlace;
        public bool requiresOverlap;
        public string checkpointCode;
        public bool hiddenCheckpoint;
        [NonSerialized] internal FactoryPanel checkpointLock;
        internal bool Locked(WorldState world)=>checkpointLock!=null &&
            (world==null || !world.factoryPanels.TryGetValue(id,out var panel) || !panel.resolved);
        // Only the host's registered source point supplies these coordinates. This target
        // exists for landing validation, never in the destination interaction list.
        public TravelPoint LayerLanding()
        {
            if(!exitInPlace || kind!=TravelPointKind.Interior || arrivalPoint!=id+":landing" ||
                level!=destination+":back:1")throw new InvalidOperationException("Некорректный выход между слоями "+id);
            return new TravelPoint {kind=kind,id=arrivalPoint,level=destination,destination=level,
                arrivalPoint=id,arrivalX=arrivalX,arrivalY=arrivalY,dropClearance=dropClearance,
                title=title,x=x,y=y,width=width,height=height,range=range};
        }
        public static bool FinishOpen(WorldState world,string level)=>
            level!=null && world?.trials!=null && world.trials.TryGetValue(level,out var trial) && trial.completed;
        public bool Available(WorldState world)=>CampaignRoute.Available(world,this) &&
            (kind!=TravelPointKind.TrialFinish || FinishOpen(world,level));
        public bool HasLanding(RoomLayout room,MovementHull hull)=>LandingRejection(room,hull,this)==null;
        public static string LandingRejection(RoomLayout room,MovementHull hull,TravelPoint arrival)
        {
            var position=arrival?.Arrival??new Vector2(room.spawnX,room.spawnY);
            if(!ActorTerrainMotion.IsClear(room,hull,position))return TravelNotice.Blocked;
            if(ActorTerrainMotion.Supported(room,hull,position) || room.IsOpenSkyAt(position))return null;
            if(arrival==null || arrival.dropClearance<=0)return TravelNotice.Unsupported;
            var floor=ActorTerrainMotion.Move(room,hull,position,Vector2.down*arrival.dropClearance,false,bodyTops:false);
            return floor.y<position.y && ActorTerrainMotion.IsClear(room,hull,floor) &&
                ActorTerrainMotion.SupportedByStaticSurface(room,hull,floor)?null:TravelNotice.Unsupported;
        }
        public Rect Bounds=>new(x,y,width,height);
        public Vector2 Arrival=>new(arrivalX,arrivalY);
        public float Distance(ActorState actor)
        {
            var center=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.5f);
            return Vector2.Distance(center,new Vector2(Mathf.Clamp(center.x,x,x+width),Mathf.Clamp(center.y,y,y+height)));
        }
        public string Rejection(ActorState actor)
        {
            if(actor==null || !actor.connected) return TravelNotice.Disconnected;
            if(actor.down) return TravelNotice.Down;
            if(kind is not (TravelPointKind.Lift or TravelPointKind.Checkpoint) && CurseEffects.Fettered(actor))return TravelNotice.Unavailable;
            if(actor.level!=level) return TravelNotice.Destination;
            if(requiresOverlap && !Bounds.Overlaps(InventorySource.BodyBounds(actor)))return TravelNotice.Closer;
            return Distance(actor)>range?TravelNotice.Closer:null;
        }
        public void Validate()
        {
            if(kind==TravelPointKind.Checkpoint && (string.IsNullOrWhiteSpace(checkpointCode) || destination!=level || !requiresOverlap))
                throw new InvalidOperationException("Некорректная контрольная точка "+id);
            if(!double.IsFinite(holdSeconds) || holdSeconds<0 || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(level) || string.IsNullOrWhiteSpace(destination) ||
                string.IsNullOrWhiteSpace(title) || !Enum.IsDefined(typeof(TravelPointKind),kind) ||
                !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height) ||
                !float.IsFinite(dropClearance) || dropClearance<0 || width<=0 || height<=0 || !float.IsFinite(range) || range<=0 || !float.IsFinite(arrivalX) || !float.IsFinite(arrivalY))
                throw new InvalidOperationException($"Некорректная точка перехода: {id}, level={level}, destination={destination}.");
        }
    }
}
