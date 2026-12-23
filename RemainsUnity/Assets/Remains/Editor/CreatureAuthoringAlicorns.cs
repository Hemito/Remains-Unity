using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static partial class CreatureAuthoring
    {
        public static void RunAlicorns()=>RunStoryFamily(NpcCreatureBehaviours.Alicorn);
        public static void RunNecromancer()=>RunStoryFamily("bossnecr");
        public static void RunNecros()
        {
            ExportedContentAuthoring.AppendMissingUnits();
            RunStoryFamily(NpcCreatureBehaviours.Necros);
        }
        static void RunStoryFamily(string family)
        {
            var data=JObject.Parse(File.ReadAllText(ContentPackage.Catalog));
            var resources=data["resources"].OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            IndexSounds(resources.Values);
            var catalog=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath);
            var owned=catalog.Creatures.Select(c=>c.actorType).ToHashSet(StringComparer.Ordinal);
            bool Match(CreatureEntry c)=>family=="bossnecr"?c.actorType==family:c.family==family;
            var entries=catalog.Creatures.Where(c=>!Match(c)).ToList();
            var rules=catalog.Objects.ToList();
            var gaps=catalog.Gaps.ToList();
            if(family is "bossnecr" or NpcCreatureBehaviours.Necros)AddMinistryUnit(family,data["definitions"].OfType<JObject>().ToArray(),resources,owned,entries,rules,gaps);
            else AddAlicorns(data["definitions"].OfType<JObject>().ToArray(),resources,owned,entries,rules,gaps);
            var added=entries.Where(Match).ToList();
            var generated=added.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(added,owned,partial:true);
            catalog.Configure(entries.ToArray(),rules.ToArray(),gaps.ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"Кампания {family}. Создано типов {added.Count}.");
        }

        static void AddMinistryUnit(string id,JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            bool boss=id=="bossnecr";
            var error=Select(id,boss?"UnitBossNecr":"UnitNecros",rows,resources,out var source,
                boss?NpcCreatureBehaviours.Crawler:NpcCreatureBehaviours.Necros);
            if(error!=null)throw new InvalidDataException($"Министерство Стиля, {id}. {error}");
            entries.Add(Generate(source,ContentPackage.Directory,owned));
            rules.RemoveAll(r=>r.objectId==id);
            gaps.RemoveAll(g=>g.sourceId==id);
            rules.Add(new CreatureObjectRule{objectId=id,actorTypes=new[]{id}});
        }

        static void AddAlicorns(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            foreach(var kind in new[]{"alicorn","bossalicorn"})
            {
                var ids=kind=="alicorn"?new[]{"alicorn1","alicorn2","alicorn3"}:new[]{"bossalicorn"};
                foreach(var id in ids)
                {
                    var error=Select(id,kind=="alicorn"?"UnitAlicorn":"UnitBossAlicorn",rows,resources,out var source,NpcCreatureBehaviours.Alicorn);
                    if(error!=null)throw new InvalidDataException($"Башня МТН, {id}. {error}");
                    entries.Add(Generate(source,ContentPackage.Directory,owned));
                }
                rules.RemoveAll(r=>r.objectId==kind);
                gaps.RemoveAll(g=>g.sourceId==kind);
                rules.Add(new CreatureObjectRule{objectId=kind,actorTypes=ids});
            }
        }
    }
}
