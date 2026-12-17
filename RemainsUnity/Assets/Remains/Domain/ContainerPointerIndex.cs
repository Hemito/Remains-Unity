using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    public sealed class ContainerPointerIndex : PointerGrid<ContainerState>
    {
        private Vector2 lastPointer;
        private ContainerState nearest;
        public int PickupVisits {get;private set;}
        protected override string Prefix=>"containers:";
        protected override WorldChangeKind Kind=>WorldChangeKind.Containers;
        protected override List<ContainerState> Sources(WorldState world)=>world.containers;
        protected override string Id(ContainerState box)=>box.id;
        protected override string Level(ContainerState box)=>box.level;
        protected override ContainerState Resolve(WorldState world,string id)=>WorldProps.Find(world,id) as ContainerState;
        protected override Rect Bounds(ContainerState box)
        {
            if(box.id.StartsWith(InventorySource.BodyPrefix,StringComparison.Ordinal))
                throw new InvalidOperationException("ID контейнера использует префикс инвентарей тел: "+box.id);
            return ((InventorySource)box).Bounds;
        }
        protected override void Invalidate()=>nearest=null;
        protected override void Changed(RectInt range)
        {
            // The centre can move even if the occupied cells stay the same.
            if(nearest!=null && Covers(range,lastPointer))nearest=null;
        }
        public void Moved(PropState prop,Vector2 previous)
        {
            if(prop is ContainerState box && Current(box.id,box))Update(box.id,box);
        }

        // Only a geometric candidate. A denial must never hide an accessible item beneath it.
        internal ContainerState NearestPickup(WorldState world,string activeLevel,Vector2 pointer)
        {
            ValidateContext(world,activeLevel);
            PickupVisits=0;
            if(!LocalGroup(pointer,out var local) || local.Count<8)return null;
            if(nearest!=null && lastPointer.Equals(pointer))return nearest;
            nearest=null;
            lastPointer=pointer;
            float best=float.PositiveInfinity;
            foreach(var box in local)
            {
                PickupVisits++;
                InventorySource source=box;
                var bounds=source.Bounds;
                if(!bounds.Contains(pointer))continue;
                // Mixed interactions have additional priorities (alarms, terminals, containers).
                if(!source.IsLooseItem || box.AlarmArmed || box.definition=="term3")return nearest=null;
                float distance=(pointer-bounds.center).sqrMagnitude;
                if(distance>best || distance==best && nearest!=null &&
                    StringComparer.Ordinal.Compare(box.id,nearest.id)>=0)continue;
                nearest=box;
                best=distance;
            }
            return nearest;
        }
    }
}
