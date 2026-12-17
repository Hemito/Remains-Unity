using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Remains.Content
{
    [Serializable] public sealed class MeleePoseKey { public float time,angle,reach; public bool rest; }
    // A mine (original Mine.as): placed by the level or a player, it waits for a hostile actor inside its sensing
    // zone, counts down and explodes as its weapon. Lengths in metres (original px / 50), times in seconds (frames / 30).
    [Serializable] public sealed class MineProfile
    {
        public float sensitivity;    // half-width of the sensing zone; it reaches sensitivity above and 0.4 × below the mine
        public float delaySeconds;   // trigger → explosion
        [Min(0.01f)] public float health=100;
        public float visibility;     // a player notices an unnoticed mine within this distance (interim, no perception skill)
        public float width,height;   // drawn and interaction size
        public float mass;           // lying, for telekinesis (original massafix/50; preliminary kilograms)
        public string artwork;       // exported vector resource: frame 1 disarmed, 2 armed, 3+ triggered
        public string beepSound,defuseSound,placeSound;   // exported sound resources
        public bool remote;
        public bool Configured=>sensitivity>0 || remote;
    }
    [Serializable] public sealed class WeaponDefinition
    {
        public string id;
        [InspectorName("Тип урона (стабильный ID)")] public string damageType;
        public bool dropOnly;
        public float preparationSeconds,igniteChance,freezeSeconds,flightGravity,flightAcceleration;
        public bool continuousPreparation;
        public int acidPulses;
        public string impactBlast;
        public float damage,speedDamage,maxSpeedDamage,range,cooldown,manaCost;
        [Min(0),InspectorName("Расход магической силы за применение с рога")] public float manaHealthCost;
        [Newtonsoft.Json.JsonIgnore] public bool CastFromHorn=>manaHealthCost>0;
        // Legacy weapon definitions with no separate structural value use their base damage.
        [Newtonsoft.Json.JsonIgnore]
        public float MeleeStructureDamage=>wallBlockDamage>0?wallBlockDamage:damage;
        [Min(0),InspectorName("Урон по разрушаемым блокам")] public float wallBlockDamage;
        public string ammo;
        public int magazineSize,ammoPerShot;
        public float reloadSeconds,projectileSpeed,projectileSpeedVariation,projectileLifetime;
        [Min(0),InspectorName("Самоподзарядка одного заряда, с (0 — отключена)")] public float rechargeSeconds;
        public float shotSpreadHalfAngleDegrees;
        public WeaponRecoilProfile recoil;
        // An explosion (grenade, mine): resolved as a persisted ExplosionState around its position within `range`;
        // it may hurt its own author, does not take the direct friendly-fire choice, damages no doors or lamps directly.
        public bool explosive;
        public MineProfile mine;
        public float grenadeFuseSeconds,grenadeRestitution,grenadeGroundRetention,grenadeGravity;
        [InspectorName("Светящийся метательный предмет (без взрыва)")] public ThrowableLightProfile throwableLight;
        public bool IsThrowableLight=>throwableLight!=null && throwableLight.Configured;
        public bool IsGrenade=>(explosive || IsThrowableLight) && grenadeFuseSeconds>0;
        public float grenadeMaxLaunchSpeed,grenadeFullEffortDistance,grenadeAimLift;
        public float grenadeSpinRate,grenadeAngularRetention;
        public float meleeContactStart,meleeContactEnd=1;
        public MeleePoseKey[] meleeMotion;
        // A levitated weapon (original WClub): it hangs at the aim within the holding area and its blade turns around
        // that held point. Key angles are then relative to the aim, key reach is a share of the blade (range), and no key
        // is a rest key. The held point sits off the aim by meleeAimOffset blades (x along the aim's side, y up), so that
        // the arc of a swing meets the aim.
        [InspectorName("Взмах вокруг удерживаемой точки (WClub)")] public bool meleeAroundHold;
        [InspectorName("Смещение точки удержания от прицела, доли клинка")] public Vector2 meleeAimOffset;
        public HoldingArea holdingArea;
        // A body strike (original WKick), not an inventory weapon: see StrikeProfile.
        [InspectorName("Удар телом (WKick)")] public StrikeProfile strike;
        // A grenade that splashes burning droplets instead of a blast (molotov, incendiary grenade): see FireSplash.
        [InspectorName("Огненные брызги")] public FireSplash fire;
        public bool IsFire=>IsGrenade && fire!=null && fire.Configured;
        public Vector2 ProjectileSpeedRange=>new(projectileSpeed*(1-projectileSpeedVariation),projectileSpeed*(1+projectileSpeedVariation));
        public float FlightRange(float speed)=>projectileLifetime>0?speed*projectileLifetime:range;
        public bool stopAtFirstActor,stopAtTerrain;
        // Projectiles per shot (original kol): a volley fanned shotSpreadHalfAngleDegrees apart around the aim, each pellet
        // with its own spread and damage. 0 or 1: a single projectile.
        public int pellets;
        public int Pellets=>Math.Max(1,pellets);
        // A magazine refilled by reloading without ammunition items (original turret guns: holder and reload with an
        // endless supply). Weapons with an ammo item use their magazine as well.
        public bool unlimitedReserve;
        public bool UsesMagazine=>!string.IsNullOrEmpty(ammo) || unlimitedReserve || rechargeSeconds>0;
    }
    // WKick.actions: at `contact` of the strike (its cooldown) one contact of horizontal segments from `near` to `far`
    // in front of the body (behind it for a kick) at the heights above the support, metres.
    [Serializable] public sealed class StrikeProfile
    {
        [InspectorName("Назад (пинок)")] public bool behind;
        [Min(0),InspectorName("Ближний край, м")] public float near;
        [Min(0),InspectorName("Дальний край, м")] public float far;
        [Range(0,1),InspectorName("Момент контакта, доля удара")] public float contact;
        [InspectorName("Высоты отрезков от опоры, м")] public float[] heights;
        public bool Configured=>heights!=null && heights.Length>0;
    }
    // Burning droplets (FireRules; user 2026-11-02: a splash with inertia, damage only from the burning patches). The
    // original's numbers: a pulse every explPeriod 10 frames, explkol pulses, damexpl per pulse, dop igni burning for 7 s.
    [Serializable] public sealed class FireSplash
    {
        [Min(0),InspectorName("Капель")] public int droplets;
        [Min(0),InspectorName("Разлёт капель, м/с")] public float spread;
        [InspectorName("Во все стороны (граната), иначе с инерцией бутылки")] public bool radial;
        [Min(0),InspectorName("Радиус горящего пятна, м")] public float patchRadius;
        [Min(0),InspectorName("Вспышка урона раз в, с")] public float pulseSeconds;
        [Min(0),InspectorName("Вспышек у пятна")] public int pulses;
        [Min(0),InspectorName("Урон вспышки")] public float pulseDamage;
        [Min(0),InspectorName("Поджог: урон в секунду")] public float igniteDamage;
        [Min(0),InspectorName("Поджог: секунд")] public float igniteSeconds;
        // A bottle (bumc): it may break on impact — never below shatterSpeed, surely from sureShatterSpeed, by chance between;
        // one that never breaks burns from its neck as a torch: one patch for droplets × pulses.
        [InspectorName("Бутылка: бьётся от удара")] public bool shatter;
        [Min(0),InspectorName("Не бьётся медленнее, м/с")] public float shatterSpeed;
        [Min(0),InspectorName("Бьётся наверняка от, м/с")] public float sureShatterSpeed;
        public bool Configured=>droplets>0 && pulses>0 && pulseSeconds>0 && patchRadius>0;
        public float PatchSeconds=>pulses*pulseSeconds;
    }
    [Serializable] public sealed class WeaponList { public WeaponDefinition[] weapons; }
    [Serializable] public sealed class ModOrder { public string[] mods; }
    [Serializable] public sealed class ModManifest { public string id,version; public string[] dependencies; public WeaponOverride[] weaponOverrides; public CodeModEntry code; public CosmeticPackEntry cosmetics; }
    [Serializable] public sealed class WeaponOverride { public string id,source; }

    public static class WeaponCatalog
    {
        private static Dictionary<string,WeaponDefinition> definitions=new();
        private static HashSet<string> ammunition=new(StringComparer.Ordinal);
        public static bool UsesAmmo(string id)=>ammunition.Contains(id);
        private static ContentManifest manifest;
        public static Remains.Domain.GameplayRuleSet Rules {get;private set;}
        public static ContentManifest ManifestCopy()=>manifest?.Copy() ?? throw new InvalidOperationException("Каталог контента ещё не загружен.");
        public static IEnumerable<WeaponDefinition> All => definitions.Values;
        public static string ModFingerprint { get; private set; }="";
        public static string ModDescription { get; private set; }="";
        public static WeaponDefinition Get(string id)=>definitions.TryGetValue(id,out var value)?value:
            throw new InvalidOperationException($"Отсутствует определение оружия: {id}.");
        public static bool Contains(string id)=>id!=null && definitions.ContainsKey(id);
        // A melee weapon is one with a swing (meleeMotion); the loader turns an empty one into null.
        public static bool IsMelee(string id)=>id!=null && definitions.TryGetValue(id,out var value) && value.meleeMotion!=null;
        public static bool IsStrike(string id)=>id!=null && definitions.TryGetValue(id,out var value) && value.strike!=null && value.strike.Configured;
        public static bool IsExplosive(string id)=>id!=null && definitions.TryGetValue(id,out var value) && value.explosive;
        // A hand grenade: thrown from the inventory and flown by GrenadeRules for its fuse (the hand-made grenade and the
        // original's, FirearmAuthoring.Grenade).
        public static bool IsGrenade(string id)=>id!=null && definitions.TryGetValue(id,out var value) && value.IsGrenade;
        public static bool IsMine(string id)=>id!=null && definitions.TryGetValue(id,out var value) && value.explosive && value.mine!=null && value.mine.Configured;

        public static void Load()
        {
            WeaponRigs.Load();
            _=CarriedItemCatalog.Original;
            ActorTypes.Load();PropCatalog.Load();HazardCatalog.Load();SpikeCatalog.Load();
            var asset=GameAssets.Load<WeaponAssetCatalog>("Content/WeaponCatalog");
            if(asset==null) throw new InvalidOperationException("Не найден каталог оружия Content/WeaponCatalog.");
            CasingEffectCatalog.Load();
            FootSupportCatalog.Load();
            var loaded=WeaponCatalogLoader.Load(asset.CreateJson(),Path.Combine(Application.streamingAssetsPath,"Mods"),deferDamageTypeReferences:true);
            CosmeticContentMods.Prepare(loaded);
            // Code mods may register additional visuals/definitions during Configure, before first queries freeze the registries.
            var rules=Rules??GameplayCodeMods.Compose(loaded.codeMods);
            // Resolve cross-content references only after code packs can register their damage categories.
            foreach(var definition in loaded.definitions.Values) WeaponCatalogLoader.Validate(definition,"собранный каталог после Configure");
            ArmorProtectionCatalog.Load();
            var inputs=new SortedDictionary<string,string>(StringComparer.Ordinal);
            inputs.Add(ExportedContentCatalog.ResourcePath,ExportedContentCatalog.Load().sourceHash);
            var factoryLoot=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot")??throw new InvalidOperationException("Нет каталога исходного лута завода.");
            inputs.Add("Content/FactoryLoot",factoryLoot.sourceHash+"|"+FactoryContainerLoot.Version+"|"+
                factoryLoot.baseDifficulty.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+
                factoryLoot.depthDifficulty.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+factoryLoot.gameStage);
            inputs.Add(CosmeticCatalog.Resource,CosmeticCatalog.Current.Fingerprint);
            inputs.Add(ArmorProtectionCatalog.Resource,ArmorProtectionCatalog.Current.Fingerprint);
            inputs.Add("Content/damage-types",Remains.Domain.DamageTypes.Fingerprint);
            inputs.Add("Rules/typed-armor","v2|electric-air-half-before-armor|dry-room-contact-v1|resistance-before-flat|physical-energy-channels|full-condition-base-grade|coverage-fnv32-avalanche-v1");
            inputs.Add("Presentation/visual-equipment",WearableRenderCatalog.ContentFingerprint);
            inputs.Add(FootSupportCatalog.Resource,FootSupportCatalog.Fingerprint);
            inputs.Add(HazardCatalog.Resource,HazardCatalog.Json);
            inputs.Add(SpikeCatalog.Resource,SpikeCatalog.Json);
            inputs.Add("Rules/spikes","trap-as-v1|fall>8px-frame|massa=bodyMass/50|danger=half-floor|shared-box-cooldown");
            inputs.Add("Rules/actor-body-support","sampled-centres-v1");
            inputs.Add("Rules/grenade-flight","fixed-120hz-v2|contacts-in-feet-space|body-tops-excluded");
            inputs.Add("Rules/active-reload","v1|one-attempt|miss-restarts-without-window|owner-local-timing");
            inputs.Add("Rules/revival","v2|body-centre-visibility|continuous-player-npc-path|canonical-host-door-platforms");
            inputs.Add("Rules/prop-impacts","multi-victim-v3|level-clock|live-impulse-epoch|canonical-admission-v2|axis-swept-step-path|transient-source-history");
            inputs.Add("Rules/player-edge-assist","v1|descending|0.2m|max-step-height|jump-gesture-until-support");
            inputs.Add("Rules/factory-enemy-scaling","floor-v3|unit:hp=.11,damage=.07,protection=.05|turret:hp=.20,damage=.12,protection=.10|mine:after10=.10|saved-baseline-v1");
            foreach(string path in new[]{"Content/anatomy","Content/movement","Content/telekinesis","Content/active-reload",ProgressionCatalog.Resource,"Content/standing-edge-poses",SlopePoseCatalog.Resource,"Original/Training/artwork","Original/Pony/pony","Original/Pony/motion-frames"})
            {
                var data=GameAssets.Load<TextAsset>(path);
                if(data==null) throw new InvalidOperationException($"Нет данных игрового манифеста: {path}.");
                inputs.Add(path,data.text);
            }
            inputs.Add("Content/prototype-room",Remains.Serialization.StateJson.ToJson(RoomAuthoring.Load("factory:0").CreateLayout(includeArtwork:false)));
            inputs.Add("Content/prototype-hub",Remains.Serialization.StateJson.ToJson(RoomAuthoring.Load("hub").CreateLayout(includeArtwork:false)));
            inputs.Add("Content/hub-training",Remains.Serialization.StateJson.ToJson(HubTrainingContent.ReadLayout()));
            foreach(var entry in RoomCatalogAsset.Load().Entries)
            {
                inputs.Add("Content/rooms/"+entry.id,Remains.Serialization.StateJson.ToJson(entry.room.CreateLayout(includeArtwork:false)));
                inputs.Add("Content/room-objects/"+entry.id,Remains.Serialization.StateJson.ToJson(RoomContentBatch.Read(entry.room,entry.id)));
            }
            foreach(string level in new[]{"hub","factory:0"})
            {
                var doors=RoomDoorContent.Read(RoomAuthoring.Load(level),level);
                if(doors!=null) inputs.Add("Content/doors/"+level,Remains.Serialization.StateJson.ToJson(doors));
                var physical=RoomPhysicalContent.Read(RoomAuthoring.Load(level),level);
                if(physical!=null) inputs.Add("Content/physical/"+level,Remains.Serialization.StateJson.ToJson(physical));
                var npcs=RoomNpcContent.Read(RoomAuthoring.Load(level),level);
                if(npcs!=null) inputs.Add("Content/npcs/"+level,Remains.Serialization.StateJson.ToJson(npcs));
            }
            var entities=EntityAssetCatalog.Load();
            inputs.Add("Content/actors",entities.ActorsJson());inputs.Add("Content/props",entities.PropsJson());
            inputs.Add("Original/Weapons/artwork",WeaponRigs.ManifestJson());
            foreach(string key in entities.CreateActors().Where(a=>a.presentation=="atlas").Select(a=>a.artwork).Distinct(StringComparer.Ordinal))
                inputs.Add(key,JsonUtility.ToJson(AtlasAnimationData.Get(key)));
            var complete=GameplayContentManifest.Compose(loaded.manifest,inputs);
            definitions=loaded.definitions;
            ammunition=Remains.Domain.WeaponAmmunition.CatalogIds(definitions.Values);
            HazardCatalog.ValidateWeapons();
            manifest=complete;Rules=rules;
            ModFingerprint=complete.fingerprint;ModDescription=loaded.description+"\nГеометрия, анатомия и позы: "+inputs.Count+" набора данных";
        }
    }
}

