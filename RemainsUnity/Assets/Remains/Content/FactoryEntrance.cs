using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // Authored, non-blocking doorway beside the canonical arrival marker.
    public sealed class FactoryEntrance : MonoBehaviour
    {
        [SerializeField,InspectorName("Дверь выхода")] private RoomTravelPointAuthoring doorway;
        public void Configure(RoomTravelPointAuthoring point) => doorway=point;
        public void Prepare(FactoryLevelRoot root)
        {
            if(doorway==null || doorway.transform.parent!=root.transform)
                throw new InvalidOperationException("Вход завода: отсутствует сериализованная дочерняя дверь выхода.");
            if(WorldFactories.IsTraining(root.Prepared.Level))
            {
                bool tunnels=root.Prepared.Level=="begin";
                string marker=tunnels?"CmNQjY1mJ1TE2vTn":"surfRaider1";
                var target=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Id==marker);
                var location=target.Position;
                if(!tunnels)location.x+=2*(float)target.Room.Template.Cell;
                doorway.transform.localPosition=location;
                doorway.Configure(root.Prepared.Level+":onward",TravelPointKind.Exit,"На выход",tunnels?"surf":"hub",
                    tunnels?null:"original:hub:worldMap",doorway.GetComponent<SpriteRenderer>().sprite.bounds.size,location);
                return;
            }
            if(root.Prepared.Level==CampRooms.Storeroom)
            {
                var point=root.CampExits[0];
                doorway.transform.localPosition=new Vector2(point.Bounds.center.x,point.y);
                doorway.Configure(point.id,point.kind,point.title,point.destination,point.arrivalPoint,
                    point.Bounds.size,point.Arrival);
                return;
            }
            // У стартовой точки с tele уже есть собственная область и время удержания.
            if(System.Linq.Enumerable.Any(root.ReturnPoints.Keys,p=>p.Room.Cell.Start))
            {
                doorway.gameObject.SetActive(false);
                return;
            }
            if(root.Prepared.Level=="thunder" || root.Prepared.Level==CampRooms.Bar || WorldFactories.IsExitRoom(root.Prepared.Level) || root.Prepared.Trial!=null || root.Prepared.Interiors.TryRoom(root.Prepared.Level,out _))
            {
                doorway.gameObject.SetActive(false);
                return;
            }
            var image=doorway.GetComponent<SpriteRenderer>();
            if(image==null || image.sprite==null)
                throw new InvalidOperationException("Вход завода: отсутствует изображение двери выхода.");
            var room=root.Prepared.Physics;
            var arrival=new Vector2(room.spawnX,room.spawnY);
            if(WorldFactories.IsRepeatedUnderground(root.Prepared.Level) || WorldFactories.BaseRegion(root.Prepared.Level) is ZebraEncounter.Road or "mane" or "mtn" or "canter" or "minst" or "mbase" or "bunker" or "covert" or "encl" or "pi" or "pi_atk" or "pis" or "grave")
            {
                doorway.transform.localPosition=arrival;
                doorway.Configure(root.Prepared.Level+":entrance:hub-exit",TravelPointKind.Exit,
                    "На выход","hub","original:hub:worldMap",image.sprite.bounds.size,arrival);
                return;
            }
            if(WorldFactories.IsCampaignMap(root.Prepared.Level))
            {
                var checkpoint=System.Linq.Enumerable.Single(root.Objects,p=>p.Source.Type=="remains:obj:checkpoint" && p.Room.Cell.Start);
                doorway.transform.localPosition=checkpoint.Position;
                image.enabled=false;
                doorway.Configure(root.Prepared.Level+":entrance:hub-exit",TravelPointKind.Exit,
                    "На выход","hub","original:hub:worldMap",image.sprite.bounds.size,arrival);
                return;
            }
            // In stable:vkhod a raised ledge ends immediately left of the player marker.
            var position=arrival+(root.Prepared.Level==WorldFactories.Stable?Vector2.right:Vector2.left)*2;
            var size=image.sprite.bounds.size;
            string rejection=FactoryArrival.Rejection(room,new MovementHull{width=size.x,height=size.y},position);
            if(rejection!=null) throw new InvalidOperationException($"Вход завода {root.Prepared.Level}: дверь у исходного маркера недоступна. {rejection}");
            doorway.transform.localPosition=position;
            doorway.Configure(root.Prepared.Level+":entrance:hub-exit",TravelPointKind.Exit,
                "На выход","hub","original:hub:worldMap",image.sprite.bounds.size,arrival);
        }
    }
}
