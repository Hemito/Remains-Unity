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
        public static void RunFish()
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
            AddFish(rows,resources,owned,entries,rules);
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(entries,owned,partial:true);
            catalog.Configure(catalog.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(entries).ToArray(),
                rules.ToArray(),catalog.Gaps.Where(g=>g.sourceId!="fish").ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        static void AddFish(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules)
        {
            var types=new[]{"fish1","fish2","fish3"};
            foreach(string id in types)
            {
                string error=Select(id,"UnitFish",rows,resources,out var source,NpcCreatureBehaviours.Fish);
                if(error!=null)throw new InvalidDataException(id+" — "+error);
                entries.Add(Generate(source,ContentPackage.Directory,owned));
            }
            rules.RemoveAll(r=>r.objectId=="fish");
            rules.Add(new CreatureObjectRule{objectId="fish",actorTypes=types});
        }
    }
}
