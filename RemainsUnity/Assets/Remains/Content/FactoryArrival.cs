using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // Generated regions use (0,0). Fixed maps designate their own starting cell.
    // A source player marker is an arrival instruction, not a spawned extra player.
    public static class FactoryArrival
    {
        // RoomsProb.exit_sewer calls gotoland with the room coordinates 2:2.
        internal static TravelPoint FallsSewerPoint(WorldState world)
        {
            const string level="raiders";
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var entrance=System.Linq.Enumerable.Single(root.Objects,p=>p.Room.Cell.X==2 && p.Room.Cell.Y==2 &&
                p.Source.Type=="remains:obj:player");
            return new TravelPoint {level=level,id=entrance.Id,arrivalX=entrance.Position.x,arrivalY=entrance.Position.y};
        }
        public static TravelPoint BoardingPoint(WorldState world)=>BoardingDeck(world).Entry;

        internal static ThunderDeck BoardingDeck(WorldState world)=>
            BoardingDeck(FactoryContentSources.Require(world,ThunderBoarding.Level).GetComponent<FactoryLevelRoot>());

        internal static ThunderDeck BoardingDeck(FactoryLevelRoot root)
        {
            const string level=ThunderBoarding.Level;
            var ship=System.Linq.Enumerable.Single(root.Objects,p=>p.Room.Cell.X==1 && p.Room.Cell.Y==0 && p.Source.Type=="remains:obj:player");
            var entry=new TravelPoint {level=level,id=ship.Id,arrivalX=ship.Position.x,arrivalY=ship.Position.y};
            TravelPoint station=null;
            foreach(var pair in root.Checkpoints)
            {
                var cell=pair.Key.Room.Cell;
                if(cell.X!=ship.Room.Cell.X || cell.Y!=ship.Room.Cell.Y || !pair.Value.hiddenCheckpoint)continue;
                if(station!=null)throw new InvalidOperationException($"На палубе {ship.Id} две станции {station.id} и {pair.Value.id}.");
                station=pair.Value;
            }
            return new ThunderDeck(entry,station??throw new InvalidOperationException($"Нет скрытой станции у входа {ship.Id}."));
        }
        public static FactoryPlacedObject Require(PreparedFactory factory,IReadOnlyList<FactoryPlacedObject> objects)
        {
            FactoryPlacedObject result=null;
            foreach(var placement in objects)
            {
                var cell=placement.Room.Cell;
                if(!cell.Start || placement.Source.Type!="remains:obj:player")continue;
                if(WorldFactories.BaseRegion(factory.Level) is "mane" or "encl" or "pi" or "pi_atk" ||
                    WorldFactories.IsRepeatedUnderground(factory.Level))
                {
                    if(cell.RolePoint!=placement.Source.Id)continue;
                }
                else if(!WorldFactories.IsCampaignMap(factory.Level) && (cell.X!=0 || cell.Y!=0))continue;
                if(result!=null) throw new InvalidOperationException($"Завод {factory.Level}: несколько точек игрока в стартовой комнате {cell.X},{cell.Y}: {result.Id}, {placement.Id}.");
                result=placement;
            }
            return result??throw new InvalidOperationException($"Завод {factory.Level}: нет исходной точки игрока в стартовой комнате.");
        }
        // Ventilation doors can sit over a gap at the edge of a one-way platform.
        // Search within interaction reach, sweeping horizontally to avoid crossing walls.
        public static Vector2 InteriorLanding(RoomLayout room,FactoryPlacedObject door)=>InteriorLanding(room,door,out _);
        public static Vector2 InteriorLanding(RoomLayout room,FactoryPlacedObject door,out float dropClearance)
        {
            dropClearance=0;
            var hull=Anatomy.Movement("pony");
            var center=door.Position;
            float cell=(float)door.Room.Template.Cell;
            if(ActorTerrainMotion.IsClear(room,hull,center))
            {
                if(ActorTerrainMotion.SupportedByStaticSurface(room,hull,center))return center;
                // Stable ventilation hatches can be mounted one tile above the floor.
                // Sweep down so a ledge or one-way surface stops the descent.
                var below=ActorTerrainMotion.Move(room,hull,center,Vector2.down*(cell*1.25f),false,bodyTops:false);
                if(ActorTerrainMotion.IsClear(room,hull,below) && ActorTerrainMotion.SupportedByStaticSurface(room,hull,below))
                    return below;
                for(int step=1;step<=8;step++)
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var position=ActorTerrainMotion.Move(room,hull,center,Vector2.right*(sign*step*cell*.25f),false,bodyTops:false);
                        if(ActorTerrainMotion.IsClear(room,hull,position) && ActorTerrainMotion.SupportedByStaticSurface(room,hull,position))
                            return position;
                    }
            }
            // Some vents open into a vertical shaft. Keep the player at the vent so that
            // gravity and the actual hatch decide the descent, including a hatch closed in co-op.
            if(door.Source.Type=="remains:obj:indoor3" && (WorldFactories.IsCampaignMap(WorldFactories.ParentLevel(room.id)) ||
                door.Room.Template.Objects.Exists(o=>o.Type=="remains:obj:hatch2" && o.X==door.Source.X && o.Y==door.Source.Y-1)))
            {
                var point=new TravelPoint {arrivalX=center.x,arrivalY=center.y,dropClearance=door.Source.Y*cell};
                if(point.HasLanding(room,hull))
                {
                    dropClearance=point.dropClearance;
                    return center;
                }
            }
            Debug.LogWarning($"Не найдена опора у двери {door.Id}, центр {center}. Переход проверит хост по габаритам персонажа.");
            return center;
        }

        public static string Rejection(RoomLayout room,MovementHull hull,Vector2 position)
        {
            if(!ActorTerrainMotion.IsClear(room,hull,position))
                return $"Прибытие на {room.id}: точка ({position.x}, {position.y}) перекрыта или вне границ уровня.";
            if(!ActorTerrainMotion.Supported(room,hull,position))
                return $"Прибытие на {room.id}: точка ({position.x}, {position.y}) не имеет физической опоры.";
            return null;
        }
    }
}
