using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class ArmorProtectionAuthoring
    {
        private const string Output="Assets/Remains/Resources/Content/armor-protection.json";
        private const string Wardrobe="Assets/Remains/Resources/Content/cosmetic-equipment.json";
        [Serializable] private sealed class WardrobeManifest {public WardrobeEntry[] items;}
        [Serializable] private sealed class WardrobeEntry {public string id,slot;}
        [Serializable] private sealed class ProtectionManifest {public int schema;public string sourceHash;public ProtectionEntry[] items;}
        [Serializable] private sealed class ProtectionEntry
        {
            public string id;
            public float physical,energy,quality,sneak,radiationResistance,dexterity,criticalChance;
            public float oxygenUse=1f;
            public float meleeMultiplier,gunsMultiplier,magicMultiplier;
            public int maximumDurability,repairParts,upgradeCost;
            public string repairPart;
            public bool indestructible;
            public ResistanceEntry[] resistances;
        }
        [Serializable] private sealed class ResistanceEntry {public string type;public float value;}
        private static readonly (string attribute,int type)[] Resistances={
            ("bul",0),("blade",1),("phis",2),("fire",3),("expl",4),("laser",5),("plasma",6),
            ("venom",7),("spark",9),("acid",10),("cryo",11),("fang",14),("necro",16)};

        [MenuItem("Remains/Снаряжение/Подготовить защиту брони")]
        public static void Build()
        {
            string sourcePath=Path.GetFullPath("../.reference/original/dlc-ui/scripts/fe/AllData.as");
            string source=File.ReadAllText(sourcePath);
            var definitions=Regex.Matches(source,@"<armor\b[^>]*>[\s\S]*?</armor>").Cast<Match>()
                .Select(match=>XElement.Parse(match.Value)).ToDictionary(element=>(string)element.Attribute("id"),StringComparer.Ordinal);
            var wardrobe=StateJson.FromJson<WardrobeManifest>(File.ReadAllText(Wardrobe));
            if(wardrobe?.items==null) throw new InvalidDataException("Нет подготовленных определений гардероба.");
            var profiles=new List<ProtectionEntry>();
            foreach(var item in wardrobe.items.Where(item=>item.slot is "armor.body" or "armor.amulet").OrderBy(item=>item.id,StringComparer.Ordinal))
            {
                if(!item.id.StartsWith("armor.",StringComparison.Ordinal) || !definitions.TryGetValue(item.id.Substring(6),out var armor))
                    throw new InvalidDataException("Нет исходной защиты надетого комплекта: definition="+item.id+".");
                var updates=armor.Elements("upd").ToArray();
                if(updates.Length==0) throw new InvalidDataException("Нет исходной базовой ступени брони: "+item.id);
                for(int grade=0;grade<updates.Length;grade++)
                {
                var update=updates[grade];
                var resistance=new Dictionary<string,float>(StringComparer.Ordinal);
                foreach(var (attribute,type) in Resistances) resistance.Add(DamageTypes.FromOriginal(type),Read(update,attribute));
                // Armor constructor applies this vulnerability to all body armor, including ordinary clothing.
                bool amulet=item.slot=="armor.amulet";
                if(Read(armor,"tip",1)!=(amulet?3:1))throw new InvalidDataException("Слот не соответствует типу брони "+item.id);
                if(!amulet)resistance.Add(DamageTypes.FromOriginal(19),-.5f);
                bool repairable=armor.Attribute("norep")==null && armor.Attribute("und")==null;
                var profile=new ArmorProtectionProfile(ArmorProtectionCatalog.Key(item.id,grade),Read(update,"armor"),Read(update,"marmor"),Read(update,"qual"),
                    resistance,Read(update,"sneak"),Read(update,"radx"),Read(update,"dexter"),Read(armor,"crit"),
                    Read(armor,"melee",1f),Read(armor,"guns",1f),Read(armor,"magic",1f),
                    (int?)armor.Attribute("hp")??100,armor.Attribute("und")!=null,
                    repairable?"item:"+((string)armor.Attribute("comp")??item.id.Substring(6)+"_comp"):null,
                    repairable?((int?)armor.Attribute("kolcomp")??1):0,Read(armor,"h2o",1f));
                profiles.Add(new ProtectionEntry {id=profile.Id,upgradeCost=grade==0?0:(int)update.Attribute("kol"),physical=profile.Physical,energy=profile.Energy,quality=profile.Quality,sneak=profile.Sneak,
                    radiationResistance=profile.RadiationResistance,oxygenUse=profile.OxygenUse,
                    dexterity=profile.Dexterity,criticalChance=profile.CriticalChance,
                    meleeMultiplier=profile.MeleeMultiplier,gunsMultiplier=profile.GunsMultiplier,magicMultiplier=profile.MagicMultiplier,
                    maximumDurability=profile.MaximumDurability,repairParts=profile.RepairParts,repairPart=profile.RepairPart,indestructible=profile.Indestructible,
                    resistances=profile.Resistances.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
                        .Select(pair=>new ResistanceEntry {type=pair.Key,value=pair.Value}).ToArray()});
                }
            }
            if(profiles.Count==0 || profiles.Select(profile=>profile.id).Distinct().Count()!=profiles.Count)
                throw new InvalidDataException("Пустой или повторяющийся каталог защиты брони.");
            string json=StateJson.ToJson(new ProtectionManifest {schema=1,
                sourceHash=Remains.Persistence.RecoverySnapshot.Fingerprint(source),items=profiles.ToArray()});
            var parsed=new ArmorProtectionCatalog(json);
            if(parsed.Count!=profiles.Count) throw new InvalidDataException("Изменилось количество определений защиты при проверке.");
            foreach(var entry in profiles)
            {
                if(parsed.Get(entry.id).Sneak!=entry.sneak ||
                    !Mathf.Approximately(Remains.Gameplay.NpcSenses.MovementReveal(7f,0f,entry.sneak),200f*(1f-entry.sneak)))
                    throw new InvalidDataException("Не совпала засветка движения для брони: "+entry.id);
                if(parsed.Get(entry.id).OxygenUse!=entry.oxygenUse)
                    throw new InvalidDataException("Не совпал расход воздуха для брони: "+entry.id);
                if(parsed.Get(entry.id).RadiationResistance!=entry.radiationResistance)
                    throw new InvalidDataException("Не совпало сопротивление радиации для брони: "+entry.id);
                if(parsed.Get(entry.id).Dexterity!=entry.dexterity || parsed.Get(entry.id).CriticalChance!=entry.criticalChance)
                    throw new InvalidDataException("Не совпало влияние брони на уклонение или критический удар: "+entry.id);
            }
            var progression=ProgressionCatalog.Original;
            if(!Mathf.Approximately(progression.WeaponAttackMultiplier(null,"knife",parsed.Get("armor.polic")),1.1f) ||
                !Mathf.Approximately(progression.WeaponAttackMultiplier(null,"p10mm",parsed.Get("armor.assault")),1.2f) ||
                !Mathf.Approximately(progression.WeaponAttackMultiplier(null,"mbul",parsed.Get("armor.magus")),1.1f) ||
                !Mathf.Approximately(progression.WeaponAttackMultiplier(null,"p10mm",parsed.Get("armor.magus")),1f))
                throw new InvalidDataException("Не совпали исходные категории оружейных бонусов брони.");
            CheckDurability(parsed,progression);
            File.WriteAllText(Output,json,new UTF8Encoding(false));AssetDatabase.ImportAsset(Output);
            Debug.Log($"ArmorProtectionAuthoring PASS: {parsed.Count} комплектов, базовая ступень и пределы прочности; source={sourcePath}, fingerprint={parsed.Fingerprint}.");
        }

        private static void CheckDurability(ArmorProtectionCatalog catalog,ProgressionCatalog progression)
        {
            var metal=catalog.Get("armor.metal");
            var clothing=catalog.Get("armor.pip");
            var durable=new CharacterProgression();
            durable.perks["durable"]=1;
            if(metal.MaximumDurability!=5000 || metal.Indestructible || !clothing.Indestructible ||
                EquippedArmorProtection.DurabilityAfterHit(metal,100,DamageTypes.Bullet,25,
                    progression.ArmorWearMultiplier(durable),out _)!=84 ||
                EquippedArmorProtection.DurabilityAfterHit(metal,100,DamageTypes.Acid,25,1,out _)!=50 ||
                EquippedArmorProtection.DurabilityAfterHit(metal,100,DamageTypes.Pink,10,1,out _)!=55 ||
                EquippedArmorProtection.DurabilityAfterHit(metal,100,DamageTypes.Emp,100,1,out _)!=100 ||
                EquippedArmorProtection.DurabilityAfterHit(clothing,100,DamageTypes.Acid,100,1,out _)!=100 ||
                EquippedArmorProtection.DurabilityAfterHit(metal,50,DamageTypes.Acid,25,1,out bool exact)!=0 || exact ||
                EquippedArmorProtection.DurabilityAfterHit(metal,50,DamageTypes.Acid,26,1,out bool passed)!=0 || !passed ||
                !Mathf.Approximately(EquippedArmorProtection.ConditionProtection(.25f),.75f))
                throw new InvalidDataException("Не совпали параметры износа брони, исключения по типам урона или порог поломки.");
        }
        // Armor.getXmlParam initializes absent fields to zero (tip defaults to body armor=1).
        private static float Read(XElement element,string attribute,float absent=0)
        {
            var text=(string)element.Attribute(attribute);if(text==null) return absent;
            if(!float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float value) || !float.IsFinite(value))
                throw new InvalidDataException($"Некорректное поле брони: attribute={attribute}, value={text}.");
            return value;
        }
    }
}
