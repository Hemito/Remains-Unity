using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Remains.Editor
{
    // Which original creatures the game's levels need, resolved as the original creates them: a room template holds an
    // object (AllData obj, tip="unit"); Unit.create builds its class (cl) with the obj's cid, and the class picks the unit
    // definition — the cid itself, the object's id, a random variant (UnitMonstrik: scorp → scorp1|scorp2) or the class
    // default when there is no cid (UnitTrap → mtrap). The content import and the creature authoring share this list.
    public static class CreatureSources
    {
        public const string TemplateFolder="Assets/Remains/Rooms/Original/plant";
        public const string ObjectPrefix="remains:obj:";
        // Classes with their own world systems, not actors (Mine: world.mines).
        private static readonly HashSet<string> separate=new(StringComparer.Ordinal) {"Mine"};
        private static readonly Dictionary<string,string> classDefaults=new(StringComparer.Ordinal) {{"UnitTrap","mtrap"},{"UnitDamager","damshot"}};
        // Classes whose constructor sets the unit id itself (UnitRobobrain: id = "robobrain"; obj robot's unit robot is
        // only a category).
        private static readonly Dictionary<string,string> classUnits=new(StringComparer.Ordinal) {{"UnitRobobrain","robobrain"}};
        // UnitTurret: id = "turret" + turrettip, the tip chosen by the obj's cid (land 1, wall 2, arm 3, combat 4, boss 5;
        // any other — floor, hidden, hidden2 — 0).
        public const string TurretClass="UnitTurret";
        public static string TurretUnit(string cid)=>"turret"+(cid switch {"land"=>1,"wall"=>2,"arm"=>3,"combat"=>4,"boss"=>5,_=>0});
        private static readonly Dictionary<string,string[]> randomVariants=new(StringComparer.Ordinal) {{"scorp",new[]{"scorp1","scorp2"}},
            {"bloat",new[]{"bloat0","bloat1","bloat2","bloat3","bloat4"}},   // UnitBloat: tr = floor(random × 5) without a parameter
            // UnitRaider: tr = the cid (Location.randomCid by danger) or floor(random × kolTrs 9 + 1); id = "raider" + tr.
            {"raider",new[]{"raider1","raider2","raider3","raider4","raider5","raider6","raider7","raider8","raider9"}},
            // UnitZombie: tr = the cid (Location.randomCid by danger and biome); id = "zombie" + tr.
            {"zombie",new[]{"zombie0","zombie1","zombie2","zombie3","zombie4","zombie5","zombie6","zombie7","zombie8","zombie9"}}};

        public sealed class TemplateObject
        {
            public string objectId,className;
            public string[] units=Array.Empty<string>();   // unit definitions it may become (more than one: random variant)
            public string problem;                          // why it resolves to no unit definition
        }

        public static IReadOnlyList<TemplateObject> FactoryObjects(JObject catalog)
        {
            var rows=((JArray)catalog["definitions"]).OfType<JObject>().ToArray();
            var units=new HashSet<string>(rows.Where(r=>(string)r["category"]=="unit").Select(r=>(string)r["id"]),StringComparer.Ordinal);
            var objects=rows.Where(r=>(string)r["category"]=="obj").ToDictionary(r=>(string)r["id"],r=>XElement.Parse((string)r["rawXml"]),StringComparer.Ordinal);
            var used=new SortedSet<string>(StringComparer.Ordinal);
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..",TemplateFolder));
            foreach(string file in Directory.GetFiles(folder,"*.room.json"))
                foreach(var item in JObject.Parse(File.ReadAllText(file))["objects"] as JArray ?? new JArray())
                {
                    string type=(string)item["type"];
                    if(type!=null && type.StartsWith(ObjectPrefix,StringComparison.Ordinal)) used.Add(type.Substring(ObjectPrefix.Length));
                }
            var result=new List<TemplateObject>();
            foreach(string id in used)
            {
                if(!objects.TryGetValue(id,out var obj) || (string)obj.Attribute("tip")!="unit") continue;
                string cls=(string)obj.Attribute("cl")??"";
                if(separate.Contains(cls) || cls=="") continue;
                string cid=(string)obj.Attribute("cid");
                var entry=new TemplateObject {objectId=id,className=cls};
                if(cls==TurretClass && units.Contains(TurretUnit(cid))) entry.units=new[]{TurretUnit(cid)};
                else if(cid!=null && units.Contains(cid)) entry.units=new[]{cid};
                else if(randomVariants.TryGetValue(cid??id,out var variants) && variants.All(units.Contains)) entry.units=variants;
                else if(classUnits.TryGetValue(cls,out string own) && units.Contains(own)) entry.units=new[]{own};
                else if(cid==null && units.Contains(id)) entry.units=new[]{id};
                else if(cid==null && classDefaults.TryGetValue(cls,out string fallback) && units.Contains(fallback)) entry.units=new[]{fallback};
                else if(units.Contains(id)) entry.units=new[]{id};
                else entry.problem=$"не найдено определение существа (obj {id}, cid {cid ?? "—"}, класс {cls})";
                result.Add(entry);
            }
            if(result.Count==0) throw new InvalidDataException("В шаблонах завода не найдено ни одного существа: "+folder);
            return result;
        }
        // With their parents: a unit reads its parent's values and sounds first (Unit.getXmlParam; bloat0 → bloat).
        public static HashSet<string> FactoryUnitIds(JObject catalog)
        {
            var parents=((JArray)catalog["definitions"]).OfType<JObject>().Where(r=>(string)r["category"]=="unit" && (string)r["parent"]!=null)
                .ToDictionary(r=>(string)r["id"],r=>(string)r["parent"],StringComparer.Ordinal);
            var result=FactoryObjects(catalog).SelectMany(o=>o.units).ToHashSet(StringComparer.Ordinal);
            result.UnionWith(Enumerable.Range(5,6).Select(n=>"bloat"+n));
            result.UnionWith(new[]{"bloodwing2","scorp3"});
            result.UnionWith(Enumerable.Range(1,6).Select(n=>"slaver"+n));
            result.UnionWith(Enumerable.Range(1,5).Select(n=>"zebra"+n));
            result.UnionWith(Enumerable.Range(1,4).Select(n=>"encl"+n));
            result.UnionWith(Enumerable.Range(1,5).Select(n=>"merc"+n));
            result.UnionWith(new[]{"necros","fish1","fish2","fish3","ranger1","ranger2","ranger3","alicorn1","alicorn2","alicorn3","bossalicorn","bossraider","bossnecr","bossultra","bossencl","bossdron","dron1","dron2","dron3","dront","hellhound1","roller2","thunderhead","destr1","scythe","transmitter"});
            result.UnionWith(new[]{"ant1","ant2","ant3","turret2","turret4","turret5","eant","ebloat","protect","protect1","eqd","gutsy","gutsy1","sentinel","cryoslime","pinkslime","trigcans","trigplate","trigridge","damgren","damshot","vortex"});
            foreach(string id in result.ToArray()) if(parents.TryGetValue(id,out string parent)) result.Add(parent);
            return result;
        }

        // Units that are fixed hazards (HazardAuthoring, world.hazards), not creatures: UnitTrap, and UnitDamager with
        // un tip 3 (an explosive charge; UnitDamager.getXmlParam reads tipDamager from un@tip, default 1 — a turret that
        // shoots, still a creature gap).
        public const string TrapClass="UnitTrap",DamagerClass="UnitDamager";
        public static string HazardKind(string className,XElement unit)=>className=="UnitTrigger" && (string)unit?.Attribute("id")=="trigcans" &&
            (string)unit.Element("un")?.Attribute("res")=="noise"?Remains.Domain.HazardRules.Chime:
            className==TrapClass?Remains.Domain.HazardRules.Trap:
            className==DamagerClass && (string)unit?.Element("un")?.Attribute("tip")=="3"?Remains.Domain.HazardRules.Charge:null;
        public static XElement UnitXml(JObject catalog,string id)=>((JArray)catalog["definitions"]).OfType<JObject>()
            .Where(r=>(string)r["category"]=="unit" && (string)r["id"]==id).Select(r=>XElement.Parse((string)r["rawXml"])).FirstOrDefault();

        // Original sounds the creature families play by name (Unit.udarUnit by damage type, Bullet.sound by material,
        // UnitTrap): imported with the content package and referenced as "exported:<resource>".
        public static readonly string[] Sounds={"fang_hit1","fang_hit2","fang_hit3","acid","hit_flesh","hit_slime","electro","hit_necr","trap_a","trap_reload"};

        // A unit's bindings that the pipeline imports: raster animation sheets, the class constructors' own vis symbol
        // (flat frame animation) and sounds. A vclass appearance animates through nested clips the export does not
        // flatten yet; it is listed, not imported.
        // Turrets (CatalogBuilder.Parts): the base appearance and its moving parts are imported as frames.
        public static bool Imported(JObject binding,bool sound)=>sound || (string)binding["role"]=="animation-sheet" ||
            ((string)binding["rule"]??"").Contains("Res.getVis") || ((string)binding["role"]??"").StartsWith("part:",StringComparison.Ordinal);
        public static bool Imported(JObject binding,JObject definition)=>Imported(binding,false) ||
            (string)binding["role"]=="appearance" && ((JArray)definition["graphics"]).OfType<JObject>().Any(b=>((string)b["role"]??"").StartsWith("part:",StringComparison.Ordinal));
    }
}
