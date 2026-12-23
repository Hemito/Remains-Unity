using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEditor;

namespace Remains.Editor
{
    public static partial class CreatureAuthoring
    {
        public static void RunBloatKing()=>GenerateTrialCreatures(false);
        public static void RunUndeadWaves()=>GenerateTrialCreatures(true);

        static void GenerateTrialCreatures(bool waves)
        {
            ExportedContentAuthoring.AppendMissingUnits();
            var source=JObject.Parse(File.ReadAllText(ContentPackage.Catalog));
            var rows=source["definitions"].OfType<JObject>().ToArray();
            var resources=source["resources"].OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            IndexSounds(resources.Values);
            var catalog=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath);
            var owned=catalog.Creatures.Select(c=>c.actorType).ToHashSet(StringComparer.Ordinal);
            var entries=new List<CreatureEntry>();
            var rules=catalog.Objects.ToList();
            if(waves)AddUndeadWaves(rows,resources,owned,entries,rules);
            else AddBloatKing(rows,resources,owned,entries,rules);
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(entries,owned,partial:true);
            catalog.Configure(catalog.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(entries).ToArray(),
                rules.ToArray(),catalog.Gaps.ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        static void AddUndeadWaves(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules)
        {
            void Add(string group,string id,string cls)
            {
                string error=Select(id,cls,rows,resources,out var source);
                if(error!=null)throw new InvalidDataException(id+" — "+error);
                entries.Add(Generate(source,ContentPackage.Directory,owned));
                var rule=rules.SingleOrDefault(r=>r.objectId==group);
                if(rule==null)rules.Add(new CreatureObjectRule{objectId=group,actorTypes=new[]{id}});
                else if(!rule.actorTypes.Contains(id))rule.actorTypes=rule.actorTypes.Append(id).ToArray();
            }
            Add("bloat","bloat5","UnitBloat");
            Add("bloat","bloat6","UnitBloat");
            Add("bloodwing","bloodwing2","UnitBat");
            Add("scorp3","scorp3","UnitMonstrik");
        }

        static void AddBloatKing(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules)
        {
            var rule=rules.Single(r=>r.objectId=="bloat");
            var authored=rule.actorTypes.Where(t=>!BloatFamily.Royal(t)).ToList();
            foreach(int variant in Enumerable.Range(7,4))
            {
                string id="bloat"+variant;
                string error=Select(id,"UnitBloat",rows,resources,out var source);
                if(error!=null)throw new InvalidDataException(id+" — "+error);
                entries.Add(Generate(source,ContentPackage.Directory,owned));
                authored.Add(id);
            }
            rule.actorTypes=authored.ToArray();
        }
    }
}
