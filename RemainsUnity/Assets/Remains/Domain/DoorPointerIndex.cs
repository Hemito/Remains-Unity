using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    public sealed class DoorPointerIndex : PointerGrid<DoorState>
    {
        protected override string Prefix=>"doors:";
        protected override WorldChangeKind Kind=>WorldChangeKind.Doors;
        protected override List<DoorState> Sources(WorldState world)=>world.doors;
        protected override string Id(DoorState door)=>door.id;
        protected override string Level(DoorState door)=>door.level;
        protected override DoorState Resolve(WorldState world,string id)=>world.FindDoor(id);
        protected override Rect Bounds(DoorState door)=>door.InteractionBounds;
    }
}
