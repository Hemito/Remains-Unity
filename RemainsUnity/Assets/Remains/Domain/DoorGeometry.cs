using System;
using System.Collections.Generic;

namespace Remains.Domain
{
    public static class DoorGeometry
    {
        // Explicit rebuild input for movement, shots and AI; no hidden collider
        // or renderer state. Call on topology changes, not in a physics loop.
        public static RoomSurface[] Compose(RoomSurface[] authored,IEnumerable<DoorState> doors,string level)
        {
            if(authored==null || doors==null || string.IsNullOrWhiteSpace(level)) throw new ArgumentException("Не заданы геометрия, двери или ID локации.");
            var result=new List<RoomSurface>(authored);
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var door in doors)
            {
                if(door==null) throw new InvalidOperationException("В списке дверей сохранена пустая запись.");
                door.Validate();
                if(!ids.Add(door.id)) throw new InvalidOperationException("Повторный ID двери: "+door.id);
                if(door.level!=level || !door.Blocks) continue;
                result.Add(BlockingSurface(door));
            }
            return result.ToArray();
        }

        // Inputs have already passed DoorState.Validate. Never mutate a published surface.
        internal static RoomSurface BlockingSurface(DoorState door,RoomSurface previous=null)
        {
            bool pass=door.definition is "grate" or "hgrate";
            bool transparent=pass || door.definition is "window1" or "window2";
            if(previous!=null && previous.sourceDoorId==door.id && previous.texture==door.surfaceTexture &&
                previous.transparentOpening==transparent && previous.shotsPassThrough==pass && previous.x==door.x && previous.y==door.y &&
                previous.width==door.width && previous.height==door.height) return previous;
            return new RoomSurface {x=door.x,y=door.y,width=door.width,height=door.height,texture=door.surfaceTexture,
                sourceDoorId=door.id,shotsPassThrough=pass,transparentOpening=transparent};
        }
    }
}
