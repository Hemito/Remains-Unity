using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    public sealed class FactoryPlacedObject
    {
        public string Id {get;}
        public FactoryRoomPlacement Room {get;}
        public RoomObject Source {get;}
        internal RoomPhysicalPlacement Physical {get;set;}
        public int Index {get;}
        public Vector2 Position {get;}
        internal FactoryPlacedObject(string id,FactoryRoomPlacement room,RoomObject source,int index,Vector2 position)
        {Id=id;Room=room;Source=source;Index=index;Position=position;}
    }

    // Instantiated from an authored shell prefab, explicitly initialized while loading.
    // The stored layout/grid is authoritative; prefab metadata validates its authored consumers.
    public sealed class FactoryLevelRoot : MonoBehaviour
    {
        public const string ResourceKey="Content/FactoryLevelRoot";
        [SerializeField,InspectorName("Каталог завода")] private FactoryCatalogAsset catalog;
        [SerializeField,InspectorName("Геометрия уровня")] private RoomAuthoring authoring;
        [SerializeField,InspectorName("Контейнер комнат")] private Transform rooms;
        public PreparedFactory Prepared {get;private set;}
        internal TunnelCharge Explosives {get;private set;}
        internal SurfaceEncounter Rescue {get;private set;}
        internal ObserverRoute Observer {get;private set;}
        internal ChiefReinforcements Reinforcements {get;private set;}
        public TrialWavePlan Waves {get;private set;}
        public FactoryCatalogAsset Catalog=>catalog;
        public RoomAuthoring Authoring=>authoring;
        public Transform Rooms=>rooms;
        public IReadOnlyList<FactoryPlacedObject> Objects {get;private set;}
        internal readonly Dictionary<string,int> OpponentRanks=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,(string key,bool hero)> OpponentNames=new(StringComparer.Ordinal);
        internal readonly List<TravelPoint> Lifts=new();
        internal readonly Dictionary<string,string> DefeatUnlocks=new(StringComparer.Ordinal);
        internal readonly Dictionary<FactoryPlacedObject,TravelPoint> ReturnPoints=new();
        internal readonly Dictionary<FactoryPlacedObject,TravelPoint> Checkpoints=new();
        public IReadOnlyList<FactoryRolePoint> RolePoints {get;private set;}
        // Security and presentation can be prepared from separate copies of the same network grid.
        private static (int,int,int,int,string,bool) RoomKey(FactoryRoomPlacement room)
            =>(room.Cell.X,room.Cell.Y,room.Column,room.Row,room.Cell.Template,room.Cell.Mirror);
        private readonly Dictionary<(int,int,int,int,string,bool),RoomTemplateInstance> instances=new();
        private readonly Dictionary<RoomTemplateInstance,Dictionary<int,List<SpriteRenderer>>> objectArtwork=new();
        public void HideObjectArtwork(FactoryPlacedObject placement)
        {
            if(ObjectArtwork(placement) is { } targets)
                foreach(var renderer in targets)renderer.enabled=false;
        }

        public IReadOnlyList<SpriteRenderer> ObjectArtwork(FactoryPlacedObject placement)
        {
            var room=RequireInstance(placement.Room,placement.Id);
            if(!objectArtwork.TryGetValue(room,out var artwork))
            {
                artwork=new Dictionary<int,List<SpriteRenderer>>();
                foreach(var sprite in room.GetComponentsInChildren<RoomSpriteAuthoring>(true))
                {
                    if(sprite.Kind!=RoomSpriteKind.Object)continue;
                    if(!artwork.TryGetValue(sprite.Index,out var renderers))artwork.Add(sprite.Index,renderers=new List<SpriteRenderer>());
                    renderers.Add(sprite.GetComponent<SpriteRenderer>());
                }
                objectArtwork.Add(room,artwork);
            }
            return artwork.TryGetValue(placement.Index,out var targets)?targets:null;
        }
        public void Configure(FactoryCatalogAsset source,RoomAuthoring geometry,Transform roomParent)
        {
            if(source==null || geometry==null || roomParent==null || geometry.transform!=transform || roomParent.parent!=transform)
                throw new ArgumentException("Корень завода: задайте каталог, геометрию на корне и дочерний контейнер комнат.");
            catalog=source;authoring=geometry;rooms=roomParent;
        }
        public Vector2 Offset(FactoryRoomPlacement room)
        {
            if(Prepared==null) throw new InvalidOperationException("Корень завода ещё не подготовлен.");
            return Offset(Prepared,room);
        }
        internal static Vector2 Offset(PreparedFactory prepared,FactoryRoomPlacement room)
        {
            var level=prepared.Grid.Level;float cell=(float)level.Cell;
            return new Vector2(room.Column*cell,(level.Height-room.Row-room.Template.Height)*cell);
        }
        public void Initialize(WorldState world,string level)
        {
            if(Prepared!=null) throw new InvalidOperationException("Повторная подготовка корня завода запрещена: "+level);
            if(catalog==null || authoring==null || rooms==null) throw new InvalidOperationException("Корень завода: отсутствуют сериализованные ссылки.");
            string land=WorldFactories.Land(level);
            if(land!=catalog.Land)catalog=FactoryCatalogAsset.ForLand(land);
            var prepared=FactoryPreparation.Prepare(world,catalog,level);
            var placed=new List<FactoryPlacedObject>();var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var room in prepared.Grid.Rooms)
            {
                var prefab=prepared.Templates.Prefab(room.Cell.Template,room.Cell.Mirror);
                var points=prefab.GetComponentsInChildren<RoomTemplateObjectPoint>(true);
                var source=room.Template;
                var offset=Offset(prepared,room);
                foreach(var point in points)
                {
                    var obj=source.Objects[point.Index];
                    var definition=catalog.Definitions.Require(obj.Type,$"{level}, {room.Cell.X},{room.Cell.Y}, {obj.Id}");
                    int width=Math.Max(1,definition.ObjectSize);
                    int x=RoomSpriteLayout.ObjectCellX(source,obj,definition,room.Cell.Mirror);
                    var anchor=new Vector2((float)((x+width/2.0)*source.Cell),(float)(obj.Y*source.Cell));
                    var rect=RoomAuthoring.ReadRect(point.transform,prefab.transform);
                    if(point.Cell!=new Vector2Int(x,obj.Y) || point.Width!=width ||
                        Vector2.Distance(new Vector2(rect.x,rect.y),anchor)>.0001f ||
                        Mathf.Abs(rect.width-1)+Mathf.Abs(rect.height-1)>.0001f)
                        throw new InvalidOperationException($"Корень завода {level}: точка {point.Id} в {prefab.name} не соответствует клетке/ширине/якорю шаблона.");
                    string id=FactoryInteriors.ObjectId(level,room.Cell,point.Id);
                    if(!ids.Add(id)) throw new InvalidOperationException("Повтор мирового ID объекта завода: "+id);
                    if(room==prepared.Grid.Arena)
                        anchor.y+=(room.Template.Height-room.Template.Height/3)*(float)source.Cell;
                    placed.Add(new FactoryPlacedObject(id,room,obj,point.Index,offset+anchor));
                }
            }
            bool exit=WorldFactories.IsExitRoom(level);
            bool camp=CampRooms.IsAnnex(level);
            if(camp)CampExits=CampPassages.Annex(prepared,placed);
            var arrival=camp?null:exit?placed.Find(p=>p.Source.Type=="remains:obj:player")
                :prepared.Trial!=null
                ?placed.Find(p=>p.Source.Id==prepared.Trial.entry && p.Source.Type=="remains:obj:player")
                :prepared.Interiors.TryRoom(level,out _)
                ?placed.Find(p=>prepared.Interiors.TryDestination(p.Id,out _))
                :FactoryArrival.Require(prepared,placed);
            if(prepared.Interiors.OneWayArrival(level,out var sourceDoor))
            {
                prepared.Interiors.TryRoom(level,out var interior);
                var room=System.Linq.Enumerable.Single(prepared.Grid.Rooms,r=>r.Cell.Entrance==interior.Entrance);
                var width=catalog.Definitions.Require(sourceDoor.Type,sourceDoor.Id).ObjectSize;
                var cell=(float)room.Template.Cell;
                var position=Offset(prepared,room)+new Vector2((sourceDoor.X+width*.5f)*cell,sourceDoor.Y*cell);
                arrival=new FactoryPlacedObject(level+":arrival",room,sourceDoor,-1,position);
            }
            if(!camp && arrival==null)throw new InvalidOperationException($"Нет входа в комнату {level}.");
            var spawn=camp?CampExits[0].Arrival:exit || prepared.Trial!=null || prepared.Interiors.TryRoom(level,out _)?FactoryArrival.InteriorLanding(prepared.Physics,arrival):arrival.Position;
            if(level=="thunder" && prepared.Grid.Arena==null || WorldFactories.BaseRegion(level)=="mane")
            {
                // In the sky and in the tower shafts the authored player marker can be airborne.
                // Keep its column and descend only within the start room. The host still checks
                // the resulting position against current doors, blocks and the traveller's hull.
                var hull=Anatomy.Movement("pony");
                if(ActorTerrainMotion.IsClear(prepared.Physics,hull,spawn) &&
                    !ActorTerrainMotion.SupportedByStaticSurface(prepared.Physics,hull,spawn))
                {
                    float distance=(float)(arrival.Source.Y*arrival.Room.Template.Cell);
                    var floor=ActorTerrainMotion.Move(prepared.Physics,hull,spawn,Vector2.down*distance,false,bodyTops:false);
                    if(ActorTerrainMotion.SupportedByStaticSurface(prepared.Physics,hull,floor))spawn=floor;
                    else Debug.LogWarning($"Вход {arrival.Id} на {level}, под точкой {spawn} нет опоры в пределах {distance} м. Переход проверит хост.");
                }
            }
            prepared.Physics.spawnX=spawn.x;prepared.Physics.spawnY=spawn.y;
            if(world.campaign!=null)prepared.Physics.pinkClouds=PinkCloudField.Prepare(prepared,placed);
            authoring.ConfigurePrepared(prepared.Physics);
            Prepared=prepared;Objects=placed.AsReadOnly();
            RolePoints=Array.AsReadOnly(FactoryRolePoints.Read(prepared,Objects));
            if(!TryGetComponent<FactoryEntrance>(out var entrance))
                throw new InvalidOperationException("Корень завода: нет авторского входа/выхода.");
            if(world.campaign!=null)CampaignReturns.Prepare(this,world);
            entrance.Prepare(this);
            if(!camp)TrialDoors.Install(this,arrival,world.campaign!=null);
            Waves=TrialWavePlan.Prepare(world,this);
            Reinforcements=ChiefReinforcements.Prepare(world,this);
            if(level=="begin")Explosives=new TunnelCharge(this);
            if(level=="surf")Rescue=new SurfaceEncounter(this);
            if(level==ObserverDeparture.Level && world.campaign!=null)Observer=new ObserverRoute(this);
        }
        internal TravelPoint[] CampExits {get;private set;}
        private RoomTemplateInstance RequireInstance(FactoryRoomPlacement room,string context)
        {
            var key=RoomKey(room);
            if(instances.TryGetValue(key,out var instance))return instance;
            throw new InvalidOperationException($"Не установлена комната {key} уровня {Prepared.Level}, запрос {context}.");
        }
        internal Transform RoomInstance(FactoryRoomPlacement room)=>RequireInstance(room,"узел комнаты").transform;
        public void InstantiateRooms()
        {
            if(Prepared==null || rooms.childCount!=0) throw new InvalidOperationException("Корень завода: комнаты не подготовлены или уже установлены.");
            foreach(var room in Prepared.Grid.Rooms)
            {
                var instance=Instantiate(Prepared.Templates.Prefab(room.Cell.Template,room.Cell.Mirror),rooms,false);
                instance.name=$"Комната {room.Cell.X},{room.Cell.Y}: {room.Cell.Template}";
                instance.transform.localPosition=Offset(room);
                instances.Add(RoomKey(room),instance);
            }

            Prepared.Physics.pinkClouds?.Instantiate(this);
            if(Prepared.Trial!=null)
                foreach(var marker in Objects)
                    if(marker.Source.Type=="remains:obj:doorout")HideObjectArtwork(marker);
        }
        public static FactoryLevelRoot Create(WorldState world,string level)
        {
            var asset=GameAssets.Load<GameObject>(ResourceKey)??throw new InvalidOperationException("Нет авторского корня завода: "+ResourceKey);
            var prefab=asset.GetComponent<FactoryLevelRoot>()??throw new InvalidOperationException("Нет FactoryLevelRoot в "+ResourceKey);
            var root=Instantiate(prefab);
            try {root.Initialize(world,level);return root;}
            catch {if(Application.isPlaying) Destroy(root.gameObject);else DestroyImmediate(root.gameObject);throw;}
        }
    }
}
