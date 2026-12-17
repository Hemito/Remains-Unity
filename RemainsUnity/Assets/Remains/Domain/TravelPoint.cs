using System;
using UnityEngine;

namespace Remains.Domain
{
    public enum TravelPointKind { Map, Exit, Interior, TrialFinish, Lift }
    [Serializable] public sealed class TravelPoint
    {
        public string id,level,destination,arrivalPoint,title,trialId;
        public TravelPointKind kind;
        public int liftBand;
        public bool OpensMap=>kind is TravelPointKind.Map or TravelPointKind.Lift;
        public bool Interactable(WorldState world,ActorState actor,RoomLayout room)=>
            (kind==TravelPointKind.Lift ? room!=null && LiftAccess.WithinReach(actor,this,room) : Rejection(actor)==null) &&
            CanSelect(world,actor);
        public bool CanSelect(WorldState world,ActorState actor)=>Available(world) &&
            (kind!=TravelPointKind.Lift || LiftAccess.Granted(world,actor,id));
        public float x,y,width,height,range,arrivalX,arrivalY;
        // Set only from an authored interior hatch. The host resolves the point itself.
        public float dropClearance;
        public static bool FinishOpen(WorldState world,string level)=>
            level!=null && world?.trials!=null && world.trials.TryGetValue(level,out var trial) && trial.completed;
        public bool Available(WorldState world)=>kind!=TravelPointKind.TrialFinish || FinishOpen(world,level);
        public bool HasLanding(RoomLayout room,MovementHull hull)=>LandingRejection(room,hull,this)==null;
        public static string LandingRejection(RoomLayout room,MovementHull hull,TravelPoint arrival)
        {
            var position=arrival?.Arrival??new Vector2(room.spawnX,room.spawnY);
            if(!ActorTerrainMotion.IsClear(room,hull,position))return TravelNotice.Blocked;
            if(ActorTerrainMotion.Supported(room,hull,position))return null;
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
            if(actor.level!=level) return TravelNotice.Destination;
            return Distance(actor)>range?TravelNotice.Closer:null;
        }
        public void Validate()
        {
            if(string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(level) || string.IsNullOrWhiteSpace(destination) ||
                string.IsNullOrWhiteSpace(title) || !Enum.IsDefined(typeof(TravelPointKind),kind) ||
                !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height) ||
                !float.IsFinite(dropClearance) || dropClearance<0 || width<=0 || height<=0 || !float.IsFinite(range) || range<=0 || !float.IsFinite(arrivalX) || !float.IsFinite(arrivalY))
                throw new InvalidOperationException($"Некорректная точка перехода: {id}, level={level}, destination={destination}.");
        }
    }
}
