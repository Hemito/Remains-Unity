using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Remains.Serialization;

namespace Remains.Content
{
    public sealed class LoadedWeaponCatalog
    {
        public readonly Dictionary<string,WeaponDefinition> definitions=new();
        public string fingerprint,description;
#if UNITY_EDITOR
        public readonly List<LoadedCodeMod> codeMods=new();
        public readonly List<LoadedCosmeticPack> cosmetics=new();
#endif
        public readonly ContentManifest manifest=new();
    }
    public static class WeaponCatalogLoader
    {
        private const string BaseVersion="prototype-content-v2";
        public static LoadedWeaponCatalog LoadBuiltIn(string baseJson)
        {
            var result=ReadBase(baseJson,new Dictionary<string,string>(),false);
            return Finish(result,BaseVersion+baseJson,"Базовый контент v2");
        }
        private static LoadedWeaponCatalog ReadBase(string baseJson,Dictionary<string,string> sources,bool deferDamageTypeReferences)
        {
            var result=new LoadedWeaponCatalog();
            Apply(result,sources,baseJson,"base",Array.Empty<WeaponOverride>(),deferDamageTypeReferences);
            result.manifest.packs.Add(new ContentPackRecord {id="base",version=BaseVersion,fingerprint=Hash(baseJson),dependencies=Array.Empty<string>()});
            return result;
        }
        private static LoadedWeaponCatalog Finish(LoadedWeaponCatalog result,string signature,string description)
        {
            result.fingerprint=Hash(signature);
            result.manifest.fingerprint=result.fingerprint;
            result.description=description;
            return result;
        }
        private static string Hash(string text)
        {using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");}

#if UNITY_EDITOR
        // Explicit editor checks only. Normal startup uses LoadBuiltIn even in Play Mode.
        public static LoadedWeaponCatalog Load(string baseJson,string modRoot,bool deferDamageTypeReferences=false)
        {
            var sources=new Dictionary<string,string>();
            var result=ReadBase(baseJson,sources,deferDamageTypeReferences);
            string root=Path.GetFullPath(modRoot),orderPath=Path.Combine(root,"load-order.json");
            var signature=new StringBuilder(BaseVersion).Append(baseJson);
            var description=new StringBuilder("Базовый контент v2");var loaded=new HashSet<string>();
            if(File.Exists(orderPath))
            {
                string orderJson=File.ReadAllText(orderPath);signature.Append(orderJson);
                var order=StateJson.FromJson<ModOrder>(orderJson);
                if(order?.mods==null) throw new InvalidDataException("В load-order.json отсутствует массив mods.");
                for(int index=0;index<order.mods.Length;index++)
                {
                    string folder=order.mods[index],source="не прочитан";
                    try
                    {
                        if(string.IsNullOrWhiteSpace(folder)) throw new InvalidDataException("Пустая папка мода.");
                        string directory=Path.GetFullPath(Path.Combine(root,folder));
                        if(!directory.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Папка находится вне Mods.");
                        string manifestJson=File.ReadAllText(Path.Combine(directory,"manifest.json"));
                        var manifest=StateJson.FromJson<ModManifest>(manifestJson);
                        source=manifest?.id;
                        if(manifest==null || string.IsNullOrWhiteSpace(source) || source=="base" || loaded.Contains(source) || string.IsNullOrWhiteSpace(manifest.version))
                            throw new InvalidDataException("Некорректный/повторный ID или отсутствует версия мода.");
                        foreach(string dependency in manifest.dependencies??Array.Empty<string>())
                            if(dependency==null || !loaded.Contains(dependency))
                                throw new InvalidDataException($"Требуется более ранняя загрузка зависимости {dependency}.");
                        string path=Path.Combine(directory,"weapons.json");
                        string data=File.Exists(path)?File.ReadAllText(path):"{\"weapons\":[]}";
                        Apply(result,sources,data,source,manifest.weaponOverrides??Array.Empty<WeaponOverride>(),deferDamageTypeReferences);
                        string codeHash="";
                        string cosmeticSignature="";
                        if(manifest.cosmetics!=null)
                        {
                            var declaration=manifest.cosmetics;
                            string cosmeticData=File.ReadAllText(PackFile(directory,declaration.definitions,"cosmetics.definitions"));
                            // Pure validation; applying the pack to the startup registry happens after all manifests are read.
                            var cosmeticShape=StateJson.FromJson<CosmeticPackShape>(cosmeticData);
                            if(cosmeticShape==null || cosmeticShape.schema!=1 || cosmeticShape.slots==null || cosmeticShape.items==null)
                                throw new InvalidDataException("Некорректные данные cosmetics.definitions: нужны schema=1, slots, items.");
                            byte[] visualBytes=declaration.visuals==null?null:File.ReadAllBytes(PackFile(directory,declaration.visuals,"cosmetics.visuals"));
                            string texts=declaration.texts==null?null:File.ReadAllText(PackFile(directory,declaration.texts,"cosmetics.texts"));
                            if(texts!=null) _=new ItemTextCatalog(texts); // Pure validation before touching the live presentation catalogs.
                            cosmeticSignature="\ncosmetics-definitions:\n"+cosmeticData;
                            if(texts!=null) cosmeticSignature+="\ncosmetics-texts:\n"+texts;
                            if(visualBytes!=null) cosmeticSignature+="\ncosmetics-visuals-sha256:"+Hash(visualBytes);
                            result.cosmetics.Add(new LoadedCosmeticPack {id=source,position=index+1,data=cosmeticData,texts=texts,visuals=visualBytes});
                        }
                        if(manifest.code!=null)
                        {
                            var code=manifest.code;
                            if(code.apiVersion!=GameplayCodeMods.ApiVersion || string.IsNullOrWhiteSpace(code.entryType) ||
                                string.IsNullOrWhiteSpace(code.replacesRulesFrom) || string.IsNullOrWhiteSpace(code.assembly) ||
                                Path.GetFileName(code.assembly)!=code.assembly || !code.assembly.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Некорректное объявление code: API, DLL, entryType или replacesRulesFrom.");
                            byte[] bytes=File.ReadAllBytes(Path.Combine(directory,code.assembly));
                            using var codeDigest=SHA256.Create();
                            codeHash=BitConverter.ToString(codeDigest.ComputeHash(bytes)).Replace("-","");
                            result.codeMods.Add(new LoadedCodeMod {id=source,position=index+1,entry=code,assembly=bytes});
                        }
                        loaded.Add(source);signature.Append('\n').Append(manifestJson).Append('\n').Append(data);
                        signature.Append(cosmeticSignature);
                        if(manifest.code!=null) signature.Append("\ncode-sha256:").Append(codeHash);
                        result.manifest.packs.Add(new ContentPackRecord {id=source,version=manifest.version,
                            fingerprint=Hash(manifestJson+"\n"+data+cosmeticSignature+(manifest.code==null?"":"\ncode-sha256:"+codeHash)),dependencies=manifest.dependencies??Array.Empty<string>()});
                        description.Append('\n').Append(index+1).Append(". ").Append(source).Append(" · ").Append(manifest.version);
                        foreach(var replacement in manifest.weaponOverrides??Array.Empty<WeaponOverride>())
                            description.Append("; замена ").Append(replacement.id).Append(" из ").Append(replacement.source);
                    }
                    catch(Exception failure) when(failure is IOException || failure is InvalidDataException || failure is ArgumentException ||
                        failure is InvalidOperationException || failure is Newtonsoft.Json.JsonException)
                    {throw new InvalidDataException($"Ошибка загрузки мода: позиция={index+1}, папка={folder}, id={source}. {failure.Message}",failure);}
                }
            }
            return Finish(result,signature.ToString(),description.ToString());
        }
        private static string Hash(byte[] bytes)
        {using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");}
        [Serializable] private sealed class CosmeticPackShape {public int schema;public string[] slots;public object[] items;}
        private static string PackFile(string directory,string path,string field)
        {
            if(string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path)) throw new InvalidDataException("Не задан относительный файл "+field+".");
            string absolute=Path.GetFullPath(Path.Combine(directory,path));
            if(!absolute.StartsWith(directory+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Файл "+field+" находится вне папки мода: "+path);
            return absolute;
        }
#endif
        private static void Apply(LoadedWeaponCatalog result,Dictionary<string,string> sources,string json,string source,WeaponOverride[] declarations,bool deferDamageTypeReferences)
        {
            var overrides=new Dictionary<string,string>();
            foreach(var declaration in declarations)
                if(declaration==null || string.IsNullOrWhiteSpace(declaration.id) || string.IsNullOrWhiteSpace(declaration.source) || !overrides.TryAdd(declaration.id,declaration.source))
                    throw new InvalidDataException($"Некорректное/повторное объявление weaponOverrides: мод={source}.");
            var list=StateJson.FromJson<WeaponList>(json);
            if(list?.weapons==null) throw new InvalidDataException($"Нет массива weapons: источник={source}.");
            var seen=new HashSet<string>();
            foreach(var weapon in list.weapons)
            {
                if(weapon==null || string.IsNullOrWhiteSpace(weapon.id) || !seen.Add(weapon.id))
                    throw new InvalidDataException($"Пустое/повторное определение оружия в одном пакете: источник={source}, id={weapon?.id}.");
                Validate(weapon,source,deferDamageTypeReferences);
                if(sources.TryGetValue(weapon.id,out string previous))
                {
                    if(!overrides.TryGetValue(weapon.id,out string expected) || expected!=previous)
                        throw new InvalidDataException($"Конфликт оружия {weapon.id}: мод={source}, текущий источник={previous}, объявленный источник={expected??"не указан"}. Требуется явный weaponOverrides.");
                    overrides.Remove(weapon.id);
                }
                else if(overrides.ContainsKey(weapon.id)) throw new InvalidDataException($"Замена отсутствующего оружия: мод={source}, id={weapon.id}.");
                result.definitions[weapon.id]=weapon;sources[weapon.id]=source;
            }
            foreach(var id in overrides.Keys) throw new InvalidDataException($"Объявленная замена не содержит определения: мод={source}, id={id}.");
        }
        public static void Validate(WeaponDefinition weapon,string source,bool deferDamageTypeReferences=false)
        {
            try
            {
                if(string.IsNullOrWhiteSpace(weapon.damageType) || weapon.damageType!=weapon.damageType.Trim())
                    throw new InvalidOperationException("Не указан корректный ID типа урона.");
                if(!deferDamageTypeReferences) Remains.Domain.DamageTypes.Validate(weapon.damageType);
            }
            catch(InvalidOperationException error)
            {throw new InvalidDataException($"Некорректный тип урона: источник={source}, weapon={weapon.id}, damageType={weapon.damageType}. "+error.Message,error);}
            WeaponRecoilProfile.ValidateForWeapon(weapon,$"источник={source}");
            if(weapon.throwableLight!=null && (weapon.throwableLight.Configured || weapon.throwableLight.width!=0 || weapon.throwableLight.contactProjectile))
                weapon.throwableLight.Validate(weapon,source);
            if(!float.IsFinite(weapon.blastKnockback) || weapon.blastKnockback<0 ||
                !float.IsFinite(weapon.blastBurnDamage) || weapon.blastBurnDamage<0 ||
                (weapon.directedBlast || weapon.blastKnockback>0 || weapon.blastBurnDamage>0) && !weapon.explosive ||
                weapon.blastBurnDamage>0 && !(weapon.igniteChance>0 && weapon.igniteChance<=1 && weapon.damageType==Remains.Domain.DamageTypes.Fire))
                throw new InvalidDataException($"Некорректный импульс или горение взрыва: источник={source}, weapon={weapon.id}.");
            // Burning droplets only on a grenade, complete, with a break band in order (FireSplash).
            if(weapon.fire!=null && (weapon.fire.droplets>0 || weapon.fire.pulses>0) && (!weapon.IsFire ||
                !(weapon.fire.pulseDamage>=0 && weapon.fire.igniteDamage>=0 && weapon.fire.igniteSeconds>=0 && weapon.fire.spread>=0) ||
                weapon.fire.shatter && !(weapon.fire.shatterSpeed>0 && weapon.fire.sureShatterSpeed>=weapon.fire.shatterSpeed)))
                throw new InvalidDataException($"Некорректные огненные брызги: источник={source}, weapon={weapon.id}.");
            bool usesHoldingArea=weapon.meleeMotion!=null || weapon.id is "spear" or "crowbar" || weapon.IsGrenade;
            if(usesHoldingArea) weapon.holdingArea.Validate($"источник={source}, weapon={weapon.id}");
            else if(!weapon.holdingArea.Inapplicable)
                throw new InvalidDataException($"Двумерная область удержания неприменима к огнестрельному определению: источник={source}, weapon={weapon.id}.");
            if((weapon.meleeAroundHold || weapon.meleeAimOffset!=UnityEngine.Vector2.zero) && weapon.meleeMotion==null)
                throw new InvalidDataException($"Удерживаемая точка взмаха задана без траектории: источник={source}, id={weapon.id}.");
            if(weapon.meleeAroundHold)
            {
                // Around the held point the swing is closed: it ends in the pose it starts from, every key a blade pose.
                var keys=weapon.meleeMotion;
                if(keys.Length<2 || keys.Any(key=>key==null) || keys[0].time!=0 || keys[^1].time!=1 || keys.Any(key=>key.rest) ||
                    keys[0].angle!=keys[^1].angle || keys[0].reach!=keys[^1].reach ||
                    !float.IsFinite(weapon.meleeAimOffset.x) || !float.IsFinite(weapon.meleeAimOffset.y))
                    throw new InvalidDataException($"Взмах вокруг удерживаемой точки должен быть замкнутым и без ключей покоя: источник={source}, id={weapon.id}.");
                float previous=-1;
                foreach(var key in keys)
                {
                    if(!float.IsFinite(key.time) || key.time<=previous || key.time>1 || !float.IsFinite(key.angle) ||
                        !float.IsFinite(key.reach) || key.reach<0 || key.reach>10)
                        throw new InvalidDataException($"Некорректный ключ взмаха: источник={source}, id={weapon.id}.");
                    previous=key.time;
                }
            }
            else if(weapon.meleeMotion!=null || weapon.id is "spear" or "crowbar")
            {
                var keys=weapon.meleeMotion;
                if(keys==null || keys.Length<2 || keys[0]==null || keys[^1]==null || keys[0].time!=0 || keys[^1].time!=1 ||
                    !keys[0].rest || !keys[^1].rest || keys[0].angle!=0 || keys[^1].angle!=0)
                    throw new InvalidDataException($"Траектория должна начинаться и заканчиваться в покое: источник={source}, id={weapon.id}.");
                float previous=-1;
                foreach(var key in keys)
                {
                    if(key==null || !float.IsFinite(key.time) || key.time<=previous || key.time>1 ||
                        !float.IsFinite(key.angle) || !float.IsFinite(key.reach) || key.reach<0 || key.reach>1)
                        throw new InvalidDataException($"Некорректный ключ траектории: источник={source}, id={weapon.id}.");
                    previous=key.time;
                }
            }
            if(!float.IsFinite(weapon.meleeContactStart) || !float.IsFinite(weapon.meleeContactEnd) ||
                weapon.meleeContactStart<0 || weapon.meleeContactEnd>1 || weapon.meleeContactStart>=weapon.meleeContactEnd)
                throw new InvalidDataException($"Некорректное окно контакта ближнего оружия: источник={source}, id={weapon.id}.");
            if(!float.IsFinite(weapon.wallBlockDamage) || weapon.wallBlockDamage<0 ||
                weapon.wallBlockDamage>0 && !(weapon.explosive && !weapon.IsFire && weapon.range>0 ||
                    !weapon.explosive && (weapon.projectileSpeed>0 || weapon.meleeMotion is {Length:>0} || weapon.strike?.Configured==true) && weapon.stopAtTerrain && !weapon.IsThrowableLight))
                throw new InvalidDataException($"Урон по блокам требует взрыва либо останавливаемого преградой снаряда или замаха: источник={source}, id={weapon.id}, урон={weapon.wallBlockDamage}.");
            foreach(float value in new[]{weapon.flightGravity,weapon.flightAcceleration,weapon.preparationSeconds,weapon.damage,weapon.speedDamage,weapon.maxSpeedDamage,weapon.range,weapon.cooldown,weapon.manaCost,weapon.manaHealthCost,weapon.reloadSeconds,weapon.projectileSpeed,weapon.projectileSpeedVariation,weapon.projectileLifetime})
                if(!float.IsFinite(value) || value<0) throw new InvalidDataException($"Некорректное число оружия: источник={source}, id={weapon.id}.");
            if(weapon.CastFromHorn && (weapon.projectileSpeed<=0 || weapon.UsesMagazine ||
                weapon.magazineSize!=0 || weapon.meleeMotion!=null || weapon.explosive))
                throw new InvalidDataException($"Для магии с рога нужен снаряд без магазина: источник={source}, id={weapon.id}.");
            if(weapon.unlimitedReserve && (!string.IsNullOrEmpty(weapon.ammo) || weapon.magazineSize<=0 || weapon.ammoPerShot<=0 || weapon.ammoPerShot>weapon.magazineSize || weapon.reloadSeconds<=0))
                throw new InvalidDataException($"Бесконечный запас требует магазин без патронов: источник={source}, weapon={weapon.id}.");
            if(!float.IsFinite(weapon.rechargeSeconds) || weapon.rechargeSeconds<0 || weapon.rechargeSeconds>0 &&
                (!string.IsNullOrEmpty(weapon.ammo) || weapon.unlimitedReserve || weapon.magazineSize<=0 || weapon.ammoPerShot<=0 || weapon.ammoPerShot>weapon.magazineSize))
                throw new InvalidDataException($"Самоподзарядка требует магазин без патронов и без ручной перезарядки: источник={source}, weapon={weapon.id}.");
            if(weapon.pellets<0 || weapon.pellets>20 || weapon.pellets>1 && weapon.projectileSpeed<=0)
                throw new InvalidDataException($"Некорректное число снарядов залпа: источник={source}, weapon={weapon.id}, pellets={weapon.pellets}. Допустимо 0–20, только для снарядов.");
            var speeds=weapon.ProjectileSpeedRange;
            if(!float.IsFinite(weapon.shotSpreadHalfAngleDegrees) || weapon.shotSpreadHalfAngleDegrees<0 ||
                weapon.shotSpreadHalfAngleDegrees>90 || (weapon.shotSpreadHalfAngleDegrees>0 && weapon.projectileSpeed<=0))
                throw new InvalidDataException($"Некорректная полуширина разброса выстрела: источник={source}, weapon={weapon.id}, degrees={weapon.shotSpreadHalfAngleDegrees}. Допустимо 0–90° только для снарядов.");
            if(!float.IsFinite(weapon.grenadeSpinRate) || weapon.grenadeSpinRate<0 ||
                !float.IsFinite(weapon.grenadeAngularRetention) || weapon.grenadeAngularRetention<0 || weapon.grenadeAngularRetention>1)
                throw new InvalidDataException($"Некорректные параметры вращения гранаты: источник={source}, id={weapon.id}.");
            if(!float.IsFinite(weapon.grenadeMaxLaunchSpeed) || weapon.grenadeMaxLaunchSpeed<0 ||
                !float.IsFinite(weapon.grenadeFullEffortDistance) || weapon.grenadeFullEffortDistance<0 ||
                !float.IsFinite(weapon.grenadeAimLift) || weapon.grenadeAimLift<0 || weapon.grenadeAimLift>1 ||
                (weapon.IsGrenade && (weapon.grenadeMaxLaunchSpeed<=0 || weapon.grenadeFullEffortDistance<=0)))
                throw new InvalidDataException($"Некорректные параметры броска гранаты: источник={source}, id={weapon.id}.");
            if(!float.IsFinite(weapon.grenadeFuseSeconds) || weapon.grenadeFuseSeconds<0 ||
                !float.IsFinite(weapon.grenadeGravity) || weapon.grenadeGravity<0 ||
                !float.IsFinite(weapon.grenadeRestitution) || weapon.grenadeRestitution<0 || weapon.grenadeRestitution>1 ||
                !float.IsFinite(weapon.grenadeGroundRetention) || weapon.grenadeGroundRetention<0 || weapon.grenadeGroundRetention>1 ||
                (weapon.id=="grenade" && !weapon.IsGrenade) || (weapon.IsGrenade && weapon.grenadeGravity<=0))
                throw new InvalidDataException($"Некорректный запал или отскок гранаты: источник={source}, id={weapon.id}.");
            if(weapon.projectileSpeedVariation>=1 || (weapon.projectileSpeedVariation>0 && weapon.projectileSpeed<=0) ||
                !float.IsFinite(speeds.y) || (weapon.projectileSpeed>0 && speeds.x<=0))
                throw new InvalidDataException($"Некорректный диапазон скорости снаряда: источник={source}, id={weapon.id}.");
            if((weapon.projectileLifetime>0 && weapon.projectileSpeed<=0) || !float.IsFinite(weapon.FlightRange(speeds.y)))
                throw new InvalidDataException($"Некорректное время или длина полёта: источник={source}, id={weapon.id}.");
            if(weapon.mine!=null && weapon.mine.Configured)
            {
                var mine=weapon.mine;
                if(!weapon.explosive || !float.IsFinite(mine.sensitivity) || mine.sensitivity<0 || !float.IsFinite(mine.delaySeconds) || mine.delaySeconds<=0 ||
                    !float.IsFinite(mine.health) || mine.health<=0 ||
                    !float.IsFinite(mine.visibility) || mine.visibility<=0 || !float.IsFinite(mine.width) || mine.width<=0 ||
                    !float.IsFinite(mine.height) || mine.height<=0 || !float.IsFinite(mine.mass) || mine.mass<=0 || string.IsNullOrEmpty(mine.artwork) || string.IsNullOrEmpty(mine.beepSound) ||
                    string.IsNullOrEmpty(mine.defuseSound))
                    throw new InvalidDataException($"Некорректный профиль мины: источник={source}, id={weapon.id}. Нужны взрывное оружие, положительные зона/задержка/видимость/размер, графика и звуки.");
            }
            if(weapon.strike!=null && weapon.strike.Configured)
            {
                var strike=weapon.strike;
                if(weapon.meleeMotion!=null || weapon.projectileSpeed>0 || weapon.explosive || !string.IsNullOrEmpty(weapon.ammo) || weapon.manaCost>0 ||
                    !float.IsFinite(strike.near) || !float.IsFinite(strike.far) || strike.near<0 || strike.far<=strike.near || strike.far>weapon.range+.0001f ||
                    !float.IsFinite(strike.contact) || strike.contact<=0 || strike.contact>1 || strike.heights.Any(h=>!float.IsFinite(h) || h<0 || h>5))
                    throw new InvalidDataException($"Некорректный удар телом: источник={source}, id={weapon.id}. Нужны отрезки near < far ≤ range, контакт в (0; 1], высоты 0–5 м, без траектории, снаряда, патронов и маны.");
            }
            if(weapon.range<=0 || weapon.cooldown<=0 || (!string.IsNullOrEmpty(weapon.ammo) &&
                (weapon.magazineSize<=0 || weapon.ammoPerShot<=0 || weapon.ammoPerShot>weapon.magazineSize || weapon.reloadSeconds<=0)))
                throw new InvalidDataException($"Некорректная дальность, задержка или боезапас: источник={source}, id={weapon.id}.");
        }
    }
}
