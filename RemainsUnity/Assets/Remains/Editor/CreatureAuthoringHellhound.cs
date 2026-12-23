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
        public static void RunHellhounds()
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
            AddHellhounds(rows,resources,owned,entries,rules);
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(entries,owned,partial:true);
            catalog.Configure(catalog.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(entries).ToArray(),
                rules.ToArray(),catalog.Gaps.Where(g=>g.sourceId!="hellhound").ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        static void AddHellhounds(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules)
        {
            const string id="hellhound1";
            string error=Select(id,"UnitHellhound",rows,resources,out var source,NpcCreatureBehaviours.Hellhound);
            if(error!=null)throw new InvalidDataException(id+" — "+error);
            // AllData lists 25 cells at 200px for these two rows. sprHellhound has 24 (4800px).
            // Preserve the introductory cell and the 24-tick loop without sampling past the sheet.
            foreach(var clip in source.blits.Where(b=>(string)b.Attribute("id") is "walk" or "polz"))
            {
                if((int)clip.Attribute("len")!=25 || (int)clip.Attribute("rf")!=1)
                    throw new InvalidDataException("Изменена разметка sprHellhound для "+clip);
                clip.SetAttributeValue("len",24);
                clip.SetAttributeValue("df",23d/24);
            }
            UnityEngine.Debug.LogWarning("hellhound1, sprHellhound, walk/polz. В AllData 25 кадров, на листе 24. Цикл из 23 кадров за 24 такта.");
            entries.Add(Generate(source,ContentPackage.Directory,owned));
            rules.RemoveAll(r=>r.objectId=="hellhound");
            rules.Add(new CreatureObjectRule {objectId="hellhound",actorTypes=new[]{id}});
        }
    }
}
