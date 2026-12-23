using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Presentation
{
    // An ordinary selected item. Its existing held pose/aim is the source of truth on every peer.
    // Only the direct beam is directional. The illuminated spot uses the ordinary radial light field.
    public sealed class FlashlightLightSources
    {
        public const string ItemDefinition=LightTestItems.Flashlight;
        public const float Reach=7.5f,EmitterWidth=.18f,InnerHalfAngle=15,OuterHalfAngle=30;
        public static readonly Color Radiance=new(6,5.7f,5.1f,1);
        public const float ReflectionGain=.5f;
        private sealed class Entry
        {
            public string Id,ReflectionId;
            public readonly Vector4[] Points=new Vector4[1],Reflected=new Vector4[1];
            public RoomSurface[] Surfaces;
            public DynamicSurfaceFrame Moving;
            public long Sequence;
            public Vector2 Position,Direction;
            public float Distance;
            public float Reach;
        }
        private readonly Dictionary<string,Entry> entries=new(StringComparer.Ordinal);
        private readonly HashSet<string> retained=new(StringComparer.Ordinal);
        private readonly List<string> gone=new();
        public void Begin()=>retained.Clear();
        public void Append(ActorState actor,List<WorldLightEmission> output,Rect? visibleArea=null,RoomLayout room=null)
        {
            if(output==null)throw new ArgumentNullException(nameof(output));
            if(actor==null || !ActorPresence.IsPresent(actor) || ActorPresence.Hidden(actor) || ActorSessionRules.IsPassive(actor) ||
                actor.health<=0 || RatForm.Active(actor) || actor.flashlightOff || !actor.heldItemPoseValid)return;
            var item=HeldItemSelection.Selected(actor);
            if(!LightTestItems.IsHandheldTool(item) || InventoryAvailability.Count(actor,item)<=0)return;
            bool pen=item.definition==LightTestItems.Penlight;
            float scale=pen?.6f:1,reach=Reach*scale,width=EmitterWidth*(pen?.55f:1);
            Color radiance=Radiance*scale;
            if(string.IsNullOrWhiteSpace(actor.id) || !float.IsFinite(actor.weaponAngle) ||
                !float.IsFinite(actor.heldItemPoseX) || !float.IsFinite(actor.heldItemPoseY))
                throw new InvalidOperationException($"Фонарик: некорректная подтверждённая поза, actor={actor.id}, level={actor.level}.");
            Vector2 position=HeldItemPose.Mount(actor);
            if(!float.IsFinite(position.x) || !float.IsFinite(position.y))
                throw new InvalidOperationException($"Фонарик: некорректная точка удерживания, actor={actor.id}, position={position}.");
            var affected=new Rect(position-Vector2.one*reach,Vector2.one*(reach*2));
            if(visibleArea.HasValue && !visibleArea.Value.Overlaps(affected))return;
            // The door tick can precede the next held pose from the owner.
            if(room!=null && !RoomVisibility.Clear(room,HeldItemPose.Anchor(actor),position))return;
            retained.Add(actor.id);
            if(!entries.TryGetValue(actor.id,out var entry))
            {entry=new Entry{Id="flashlight:"+actor.id,ReflectionId="flashlight-reflection:"+actor.id};entries.Add(actor.id,entry);}
            entry.Points[0]=new Vector4(position.x,position.y,1,0);
            float angle=actor.weaponAngle*Mathf.Deg2Rad;
            var cone=new LightEmissionCone(new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)),InnerHalfAngle*scale,OuterHalfAngle*scale);
            output.Add(new WorldLightEmission(entry.Id,entry.Points,Bounds(position),radiance,width,reach,cone:cone));
            if(room==null)return;
            long sequence=room.dynamicSurfaces?.Sequence??0;
            if(entry.Surfaces!=room.platforms || entry.Moving!=room.dynamicSurfaces || entry.Sequence!=sequence ||
                !entry.Position.Equals(position) || !entry.Direction.Equals(cone.Direction) || entry.Reach!=reach)
            {
                entry.Surfaces=room.platforms;entry.Moving=room.dynamicSurfaces;entry.Sequence=sequence;
                entry.Position=position;entry.Direction=cone.Direction;entry.Reach=reach;
                Reflect(room,entry);
            }
            if(entry.Distance<=0)return;
            output.Add(new WorldLightEmission(entry.ReflectionId,entry.Reflected,Bounds(entry.Reflected[0]),radiance,
                width,reach-entry.Distance,ReflectionGain,incident:new Vector3(position.x,position.y,entry.Distance)));
        }

        private static Rect Bounds(Vector2 point)=>new(point-Vector2.one*.02f,Vector2.one*.04f);

        // Only the central ray chooses a reflector. The same spatial index and immutable obstacle
        // arrays that drive movement are replaced on a door/cell transition. No per-level scan.
        private static void Reflect(RoomLayout room,Entry entry)
        {
            entry.Distance=0;
            var start=entry.Position;var incident=entry.Direction;
            var end=start+incident*entry.Reach;
            float nearest=1;
            foreach(var surface in RoomSurfaces.Near(room,SurfaceContact.QueryBounds(start,end)))
            {
                if(surface.oneWay || surface.shotsPassThrough)continue;
                var hit=SurfaceContact.Entry(surface,start,end);
                if(hit.HasValue && hit.Value<nearest)nearest=hit.Value;
            }
            if(nearest<=0 || entry.Reach*(1-nearest)<PolarDirectLight.OuterPitch)return;
            var point=start+incident*(entry.Reach*nearest);
            // Keep the new emitter on the illuminated side, including very near closed doors.
            entry.Distance=nearest*entry.Reach;
            var source=point-incident*Mathf.Min(.06f,entry.Distance*.5f);
            entry.Reflected[0]=new Vector4(source.x,source.y,1,0);
        }
        public void End()
        {
            gone.Clear();foreach(string id in entries.Keys)if(!retained.Contains(id))gone.Add(id);
            foreach(string id in gone)entries.Remove(id);
        }
        public void Clear(){entries.Clear();retained.Clear();gone.Clear();}
    }
}
