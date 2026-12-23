using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Content
{
    [Serializable] public sealed class ActorTypeDefinition
    {
        public string id,presentation,artwork;
        public bool combatAi,hasWeapon,bodyInventory;
        [InspectorName("Аликорн (цель для бонуса урона)")] public bool alicorn;
        [InspectorName("Оружие на точке кадра атласа")] public bool atlasWeaponSocket;
        [InspectorName("Может пользоваться дверями")] public bool canUseDoors;
        [Min(0),InspectorName("Масса тела, кг")] public float bodyMassKg;
        [InspectorName("Разрешён перенос телекинезом")] public bool telekinesisMovable;
        public float restoreHealthAfterHit;
        [Serializable] public struct DamageFactor
        {
            [InspectorName("Тип урона")] public string type;
            [Min(0),InspectorName("Множитель урона")] public float factor;
        }
        [InspectorName("Уязвимости и сопротивления")] public DamageFactor[] damageFactors;
        public float DamageMultiplier(string damageType)
        {
            if(damageFactors!=null)
                foreach(var entry in damageFactors)if(entry.type==damageType)return entry.factor;
            return 1f;
        }
        [Min(0),InspectorName("Поглощение урона от попадания")] public float hitProtection;
        [InspectorName("Восприятие (для боевого AI)")] public Remains.Domain.NpcPerceptionSettings perception;
        [SerializeReference,InspectorName("Таран в полёте")]
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Remains.Domain.NaturalAttackDefinition ram;
        [SerializeReference,InspectorName("Естественная атака (пусто — оружейный AI)")] public Remains.Domain.NaturalAttackDefinition naturalAttack;
        [InspectorName("Поведение (семейство существа оригинала; пусто — ползун)")] public string behavior;
        [InspectorName("Движение существа (летуны, слизь)")] public Remains.Domain.CreatureMotionSettings motion;
        // Original Unit.udarBullet material: flesh (10), metal (1), slime (12). Hit sounds are chosen by it when the
        // audio catalogs have no entry for this very type. Empty: the type has its own entries.
        [InspectorName("Материал попадания (flesh/metal/slime)")] public string hitMaterial;
        // Original Unit.udarUnit by the attacker's damage type (fang_hit, acid, hit_flesh...): one is chosen per touch.
        [InspectorName("Звуки атаки касанием (AudioClipSource)")] public string[] attackSounds;
        // Original Unit.activateTrap (AllData param acttrap): 2 springs traps (players and most units), 1 is a small
        // creature that only players' mines notice, 0 springs nothing. Unset in older assets: 2, the original default.
        [Range(0,2),InspectorName("Срабатывание ловушек (acttrap: 2 — да, 1 — мелкое, 0 — нет)")] public int activateTrap=2;
        [InspectorName("Турель: наблюдение и поворот ствола")] public Remains.Domain.TurretSettings turret;
        [InspectorName("Рейдер: решения UnitRaider")] public Remains.Domain.RaiderSettings raider;
        // A cosmetic blast where it dies (UnitTurret.expl: newPart "miniexpl"), as a fraction of the explosion picture; 0 — none.
        [Min(0),InspectorName("Взрыв при гибели (доля изображения взрыва)")] public float deathBlastScale;
        // A real explosion when its death is accepted (UnitMsp.dropLoot → explosion): the explosive weapon of the blast.
        [InspectorName("Взрыв при принятой гибели (взрывчатое оружие; пусто — нет)")] public string deathExplosion;
        // A radioactive creature (Obj.radioactiv/radrad of a unit: the glowing ghoul) — a radiation source around it.
        [InspectorName("Свечение: радиация вокруг (пусто — нет)")] public Remains.Domain.RadiationAura radiationAura;
        // Unit.radDamage (comb raddamage): a touch leaves the player a fading dose of this (UnitPlayer.drad2).
        [Min(0),InspectorName("Радиация удара (raddamage)")] public float radiationHit;
    }
    [Serializable] public sealed class ActorTypeList {public ActorTypeDefinition[] actors;}
    public static class ActorTypes
    {
        private static readonly Dictionary<string,ActorTypeDefinition> definitions=new(StringComparer.Ordinal);
        public static ActorTypeDefinition Get(string id)=>id!=null && definitions.TryGetValue(id,out var value)?value:
            throw new InvalidOperationException($"Не найден тип актёра: {id ?? "<null>"}.");
        public static void Load()
        {
            var entries=EntityAssetCatalog.Load().CreateActors();
            definitions.Clear();foreach(var definition in entries) Register(definition);
        }
        public static void Register(ActorTypeDefinition definition,bool replace=false)
        {
            Validate(definition);
            AtlasWeaponSockets.Prepare(definition);
            if(definition.behavior==Remains.Domain.NpcCreatureBehaviours.Alicorn)AtlasAnimationData.Get(definition.artwork);
            if(!replace && definitions.ContainsKey(definition.id)) throw new InvalidOperationException($"Повтор типа актёра: {definition.id}.");
            definitions[definition.id]=definition;
        }
        internal static void Validate(ActorTypeDefinition definition)
        {
            if(definition?.damageFactors!=null)
            {
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var entry in definition.damageFactors)
                    if(string.IsNullOrEmpty(entry.type) || !seen.Add(entry.type) || !float.IsFinite(entry.factor) || entry.factor<0)
                        throw new InvalidOperationException($"Некорректный множитель урона {definition.id}, тип {entry.type}, значение {entry.factor}.");
            }
            if(definition==null || string.IsNullOrWhiteSpace(definition.id) || string.IsNullOrWhiteSpace(definition.presentation) ||
                !float.IsFinite(definition.restoreHealthAfterHit) || definition.restoreHealthAfterHit<0 ||
                !float.IsFinite(definition.hitProtection) || definition.hitProtection<0 ||
                !float.IsFinite(definition.bodyMassKg) || definition.bodyMassKg<0 ||
                definition.telekinesisMovable && definition.bodyMassKg<=0)
                throw new InvalidOperationException($"Некорректное определение актёра: {definition?.id}.");
            if(definition.atlasWeaponSocket && (!definition.hasWeapon || definition.presentation!="atlas" || string.IsNullOrWhiteSpace(definition.artwork)))
                throw new InvalidOperationException($"Тип {definition.id}: точка оружия требует оружие и атласное представление с указанным ресурсом.");
            if(definition.combatAi)
            {
                if(definition.perception==null) throw new InvalidOperationException($"У боевого типа {definition.id} нет настроек восприятия.");
                definition.perception.Validate();
            }
            if(!Remains.Domain.NpcCreatureBehaviours.Valid(definition.behavior))
                throw new InvalidOperationException($"Тип {definition.id}: неизвестное поведение {definition.behavior}.");
            if(Remains.Domain.NpcCreatureBehaviours.Fixed(definition.behavior) && (!definition.combatAi || !definition.hasWeapon || !definition.atlasWeaponSocket || definition.naturalAttack!=null))
                throw new InvalidOperationException($"Тип {definition.id}: турель требует боевой ИИ с оружием на точке атласа.");
            if(Remains.Domain.NpcCreatureBehaviours.Fixed(definition.behavior))
            {
                if(definition.turret==null) throw new InvalidOperationException($"Тип {definition.id}: нет настроек турели.");
                definition.turret.Validate(definition.id);
            }
            if(Remains.Domain.NpcCreatureBehaviours.UsesRaiderBrain(definition.behavior))
            {
                if(definition.behavior==Remains.Domain.NpcCreatureBehaviours.Robobrain && definition.raider?.robot!=true)
                    throw new InvalidOperationException($"Тип {definition.id}: робомозгу нужен ИИ робота (RaiderSettings.robot).");
                if((definition.behavior==Remains.Domain.NpcCreatureBehaviours.Zombie)!=(definition.raider?.zombie==true))
                    throw new InvalidOperationException($"Тип {definition.id}: ИИ зомби (RaiderSettings.zombie) — только у зомби.");
                // A zombie fights with its body alone (attKorp); its weapon super powers are stage 2.
                bool bodyOnly=definition.behavior==Remains.Domain.NpcCreatureBehaviours.Raider &&
                    definition.raider is {attacker:Remains.Domain.RaiderAttacker.Teeth or Remains.Domain.RaiderAttacker.Thrower,bodyHit:not null} &&
                    !definition.atlasWeaponSocket;
                if(!definition.combatAi || !definition.hasWeapon && !bodyOnly && definition.behavior!=Remains.Domain.NpcCreatureBehaviours.Zombie || definition.naturalAttack!=null || definition.raider==null)
                    throw new InvalidOperationException($"Тип {definition.id}: рейдер требует боевой ИИ с оружием (зомби — без) и настройки рейдера.");
                definition.raider.Validate(definition.id);
            }
            if(definition.radiationAura!=null && definition.radiationAura.strength>0) definition.radiationAura.Validate(definition.id);
            if(!float.IsFinite(definition.radiationHit) || definition.radiationHit<0) throw new InvalidOperationException($"Тип {definition.id}: некорректная радиация удара.");
            if(!float.IsFinite(definition.deathBlastScale) || definition.deathBlastScale<0) throw new InvalidOperationException($"Тип {definition.id}: некорректный взрыв при гибели.");
            if(Remains.Domain.FlyingRam.Applies(definition.behavior)!=(definition.ram!=null))
                throw new InvalidOperationException($"Тип {definition.id}: проверьте параметры тарана для поведения {definition.behavior}.");
            definition.ram?.Validate(definition.id);
            if(Remains.Domain.NpcCreatureBehaviours.FlyingGun(definition.behavior))
            {
                if(!definition.combatAi || !definition.hasWeapon || !definition.atlasWeaponSocket || definition.naturalAttack!=null || definition.motion==null)
                    throw new InvalidOperationException($"Тип {definition.id}: поведение {definition.behavior} требует боевой ИИ с оружием на точке атласа и движение.");
                definition.motion.Validate(definition.id);
            }
            if(definition.behavior==Remains.Domain.NpcCreatureBehaviours.SpiderMine)
            {
                if(!definition.combatAi || definition.hasWeapon || definition.naturalAttack!=null || definition.motion==null || string.IsNullOrWhiteSpace(definition.deathExplosion))
                    throw new InvalidOperationException($"Тип {definition.id}: мина-паук требует боевой ИИ без оружия, движение и взрыв при гибели.");
                definition.motion.Validate(definition.id);
            }
            if(Remains.Domain.NpcCreatureBehaviours.Touches(definition.behavior))
            {
                if(definition.naturalAttack==null || definition.motion==null) throw new InvalidOperationException($"Тип {definition.id}: поведение {definition.behavior} требует атаку касанием и движение.");
                definition.motion.Validate(definition.id);
            }
            if(definition.naturalAttack!=null)
            {
                if(!definition.combatAi || definition.hasWeapon || definition.atlasWeaponSocket)
                    throw new InvalidOperationException("Естественная атака требует безоружный боевой тип: "+definition.id);
                definition.naturalAttack.Validate(definition.id);
                if((definition.naturalAttack.approachSpeed==0)!=(definition.behavior==Remains.Domain.NpcCreatureBehaviours.Nest))
                    throw new InvalidOperationException("Неверная скорость сближения для типа "+definition.id);
            }
        }
    }
}
