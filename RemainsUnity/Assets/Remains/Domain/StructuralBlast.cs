using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // Resolve only the surfaces near the explosion, using the cover frozen before any damage.
    public static class StructuralBlast
    {
        public static void Apply(WorldState world,RoomLayout room,AttackEvent blast,GrenadeCoverVolume[] cover,bool damageDoors)
        {
            var weapon=WeaponCatalog.Get(blast.weapon);
            float damage=weapon.wallBlockDamage,radius=ExplosionRules.Radius(blast);
            if(!weapon.explosive || damage<=0 || radius<=0) return;
            var center = blast.End;
            var bounds = Rect.MinMaxRect(center.x - radius, center.y - radius, center.x + radius, center.y + radius);
            var hits = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (var surface in RoomSurfaces.NearStatic(room, bounds))
            {
                if(surface.sourceDoorId!=null)
                {
                    if(damageDoors && world.FindDoor(surface.sourceDoorId) is {Blocks:true,trialSealed:false,integrity:not null} door &&
                        door.level==blast.level)
                        HitDoor(world,door,blast,damage,radius,cover);
                    continue;
                }
                if(surface.oneWay || surface.slopeDirection!=0)continue;
                float step=room.terrain!=null && surface.sourceWallBlockId==null?room.terrain.Cell:surface.width;
                if(step<=0)continue;
                int first=Mathf.Max(0,Mathf.FloorToInt((bounds.xMin-surface.x)/step));
                int end=Mathf.Min(Mathf.RoundToInt(surface.width/step),Mathf.CeilToInt((bounds.xMax-surface.x)/step));
                for(int x=first;x<end;x++)
                {
                    float left=surface.x+x*step;
                    var target=new Vector2(Mathf.Clamp(center.x,left,left+step),Mathf.Clamp(center.y,surface.y,surface.y+surface.height));
                    float distance=Vector2.Distance(center,target);
                    if(distance>=radius || !GrenadeRules.BlastClear(cover,center,target))continue;
                    var id=TerrainDurability.Target(room,surface,new Vector2(left+step*.5f,target.y));
                    if(id!=null)hits[id]=AtDistance(damage,distance,radius);
                }
            }
            foreach(var hit in hits)TerrainDurability.Damage(world,room,hit.Key,blast.id,hit.Value);
        }

        private static float AtDistance(float damage,float distance,float radius)
            =>damage*Mathf.Min(1,2*(1-distance/radius));

        private static void HitDoor(WorldState world,DoorState door,AttackEvent blast,float damage,float radius,GrenadeCoverVolume[] cover)
        {
            var bounds=door.Bounds;
            var target=new Vector2(Mathf.Clamp(blast.End.x,bounds.xMin,bounds.xMax),
                Mathf.Clamp(blast.End.y,bounds.yMin,bounds.yMax));
            float distance=Vector2.Distance(blast.End,target);
            if(distance>=radius || !GrenadeRules.BlastClear(cover,blast.End,target))return;
            float amount=AtDistance(damage,distance,radius);
            if(amount<CatalogDoorImpactDamage.StrikeThreshold(door.definition))return;
            var result=DoorDamageOperations.Apply(door,blast.id,amount,out var reason);
            if(result==DoorChange.Changed)WorldChanges.Mark(world,door);
            if(result==DoorChange.Rejected)
                throw new InvalidOperationException($"Не применён урон взрыва {blast.id} к двери {door.id}: {reason}");
        }
    }
}
