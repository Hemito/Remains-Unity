using System;
using Remains.Content;

namespace Remains.Domain
{
    public interface IDoorDamageRule
    {
        float Damage(DoorState door,AttackEvent impact,WeaponDefinition weapon);
    }
    // AllData.obj.thre and Tile.udar: a strike at the threshold deals full structural damage.
    public sealed class CatalogDoorImpactDamage : IDoorDamageRule
    {
        internal static float StrikeThreshold(string definition)=>definition switch
        {
            "door1" or "hatch1"=>10,
            "door1a" or "door1b"=>50,
            "door2" or "door2a" or "stdoor" or "hatch2" or "grate" or "hgrate" or "window2"=>100,
            "door3" or "door4" or "platform1" or "basedoor" or "encldoor" or "enclpole"=>800,
            "alib1" or "alib2"=>4000,
            _=>0 // Unrated openings, including septum and window1.
        };

        internal float ContactDamage(DoorState door,AttackEvent impact,WeaponDefinition weapon,ActorState source)
        {
            float amount=Damage(door,impact,weapon);
            if(weapon.strike?.Configured==true)
                amount=PonyStrikeRules.StructureDamage(weapon,source?.progression);
            else if(weapon.meleeMotion==null)return amount;
            return amount<StrikeThreshold(door.definition)?0:amount;
        }

        public float Damage(DoorState door,AttackEvent impact,WeaponDefinition weapon)
        {
            if(door==null || impact==null || weapon==null || impact.weapon!=weapon.id)
                throw new ArgumentException("Не совпали дверь, атака и определение оружия для урона объекту.");
            // A projectile with an impact blast resolves structural damage only at detonation.
            if(!string.IsNullOrEmpty(weapon.impactBlast))return 0;
            // The prototype weapons and the original's weapons connected from the export (ids "weapon:<id>:grade:<n>").
            if(weapon.id is not ("pistol" or "energy" or "crowbar" or "spear" or PonyStrikeRules.Punch or PonyStrikeRules.Kick) &&
                !(weapon.IsThrowableLight && weapon.throwableLight.contactProjectile) &&
                !(weapon.id.StartsWith("weapon:",StringComparison.Ordinal) && !weapon.explosive))
                throw new InvalidOperationException($"Нет правила урона закреплённой двери: door={door.id}, weapon={weapon.id}. Мод должен задать IDoorDamageRule.");
            if(!float.IsFinite(weapon.damage) || weapon.damage<=0)
                throw new InvalidOperationException($"Некорректный базовый урон: door={door.id}, weapon={weapon.id}, damage={weapon.damage}.");
            if(weapon.meleeMotion!=null)return weapon.MeleeStructureDamage;
            return weapon.id is (PonyStrikeRules.Punch or PonyStrikeRules.Kick)
                ? weapon.damage*(impact.progressionDamageMultiplier??1f) : weapon.damage;
        }
    }
}
