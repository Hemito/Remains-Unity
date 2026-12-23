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
        public static void RunDrones()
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
            AddDrones(rows,resources,owned,entries,rules);
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(entries,owned,partial:true);
            catalog.Configure(catalog.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(entries).ToArray(),
                rules.ToArray(),catalog.Gaps.Where(g=>g.sourceId!="megadron").ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        static void AddDrones(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules)
        {
            foreach(string id in new[]{"bossdron","dron1","dron2","dron3","dront"})
            {
                string error=Select(id,id=="bossdron"?"UnitBossDron":"UnitDron",rows,resources,out var source,NpcCreatureBehaviours.Drone);
                if(error!=null)throw new InvalidDataException(id+" — "+error);
                entries.Add(Generate(source,ContentPackage.Directory,owned));
            }
            rules.RemoveAll(r=>r.objectId is "megadron" or "dron");
            rules.Add(new CreatureObjectRule {objectId="dron",actorTypes=new[]{"dron1","dron2","dron3"}});
            rules.Add(new CreatureObjectRule {objectId="megadron",actorTypes=new[]{"bossdron"}});
        }
    }
}
