using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public sealed class RoomTravelPointAuthoring : MonoBehaviour
    {
        [SerializeField,InspectorName("Устойчивый ID")] private string stableId;
        [SerializeField,InspectorName("Назначение")] private TravelPointKind kind;
        [SerializeField,InspectorName("Название для игрока")] private string title;
        [SerializeField,InspectorName("Локация назначения")] private string destination;
        [SerializeField,InspectorName("ID точки прибытия (пусто — вход уровня)")] private string arrivalPoint;
        [SerializeField,InspectorName("Размер области взаимодействия")] private Vector2 size;
        [SerializeField,Min(.1f),InspectorName("Дальность взаимодействия")] private float range=1.3f;
        [SerializeField,InspectorName("Место прибытия к этой точке")] private Vector2 arrival;
        private string trialId;
        private int liftBand;
        public string StableId=>stableId;
        public bool IsTrialFinish=>kind==TravelPointKind.TrialFinish || kind==TravelPointKind.Interior && destination=="hub" && CampArena.IsLevel(stableId);
        public bool IsMap=>kind==TravelPointKind.Map;
        private double actionDuration;
        public void Configure(string id,TravelPointKind role,string label,string target,string targetPoint,Vector2 bounds,Vector2 spawn,string trial=null,int band=0,double holdSeconds=0)
        {actionDuration=holdSeconds;liftBand=band;trialId=trial;stableId=id;kind=role;title=label;destination=target;arrivalPoint=targetPoint;size=bounds;arrival=spawn;}
        public TravelPoint Read(RoomAuthoring room,string level)
        {
            var rect=RoomAuthoring.ReadRect(transform,room.transform);
            var result=new TravelPoint {holdSeconds=actionDuration,id=stableId,kind=kind,title=title,trialId=trialId,liftBand=liftBand,level=level,destination=destination,arrivalPoint=arrivalPoint,
                x=rect.x-size.x*rect.width*.5f,y=rect.y,width=size.x*rect.width,height=size.y*rect.height,range=range,
                arrivalX=arrival.x,arrivalY=arrival.y};
            result.Validate();return result;
        }
        private void OnValidate()
        {
            range=Mathf.Max(.1f,range);
            if(string.IsNullOrWhiteSpace(stableId) || string.IsNullOrWhiteSpace(destination) || size.x<=0 || size.y<=0)
                Debug.LogWarning($"Точка перехода {name}: задайте ID, назначение и положительный размер.",this);
        }
        public static TravelPoint[] ReadAll(RoomAuthoring room,string level)
        {
            var points=new List<TravelPoint>();var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var component in room.GetComponentsInChildren<RoomTravelPointAuthoring>(true))
            {
                if(!room.Included(component)) continue;
                var point=component.Read(room,level);
                if(!ids.Add(point.id)) throw new InvalidOperationException("Повтор точки перехода: "+point.id);
                points.Add(point);
            }
            if(room.TryGetComponent<FactoryLevelRoot>(out var root))
            {
                if(level==CampRooms.Bar)points.AddRange(root.CampExits);
                foreach(var station in root.Checkpoints.Values)
                {
                    if(!ids.Add(station.id))throw new InvalidOperationException("Повтор контрольной точки: "+station.id);
                    points.Add(station);
                }
                foreach(var exit in root.ReturnPoints.Values)
                {
                    if(!ids.Add(exit.id))throw new InvalidOperationException("Повтор точки возврата: "+exit.id);
                    points.Add(exit);
                }
                var links=root.Prepared.Interiors;
                foreach(var obj in root.Objects)
                {
                    if(!links.TryDestination(obj.Id,out string other))continue;
                    if(!ids.Add(obj.Id))throw new InvalidOperationException("Повтор точки перехода: "+obj.Id);
                    var cell=(float)obj.Room.Template.Cell;
                    float width=root.Catalog.Definitions.Require(obj.Source.Type,obj.Id).ObjectSize*cell;
                    bool rearExit=links.IsRearExit(obj.Id);
                    float dropClearance=obj.Source.Y*cell;
                    var landing=rearExit?obj.Position:FactoryArrival.InteriorLanding(root.Prepared.Physics,obj,out dropClearance);
                    var point=new TravelPoint
                    {
                        id=obj.Id,level=level,kind=TravelPointKind.Interior,title="Открыть дверь",
                        destination=links.DestinationLevel(obj.Id),arrivalPoint=other,exitInPlace=rearExit,
                        x=obj.Position.x-width*.5f,y=obj.Position.y,width=width,height=3*cell,
                        range=1.3f,dropClearance=dropClearance,arrivalX=landing.x,arrivalY=landing.y
                    };
                    point.Validate();
                    points.Add(point);
                }
            }
            return points.ToArray();
        }
    }
}
