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
        public static void RunFireAntAndWallTurrets()
        {
            ExportedContentAuthoring.AppendMissingUnits();
            FirearmAuthoring.ImportAntFire();
            AppendCreatures(AddTrialEnemies);
        }

        static void AddTrialEnemies(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            string error=Select("ant3","UnitAnt",rows,resources,out var source,NpcCreatureBehaviours.Ant);
            if(error!=null)throw new InvalidDataException("ant3: "+error);
            entries.Add(Generate(source,ContentPackage.Directory,owned));
            var types=new List<string>();
            var template=new CreatureSources.TemplateObject {className="UnitTurret",objectId="wturret",units=new[]{"turret2"}};
            error=Turrets(template,rows,resources,ContentPackage.Directory,owned,entries,types);
            if(error!=null)throw new InvalidDataException("wturret: "+error);
            rules.RemoveAll(r=>r.objectId is "ant3" or "wturret");
            rules.Add(new CreatureObjectRule {objectId="ant3",actorTypes=new[]{"ant3"}});
            rules.Add(new CreatureObjectRule {objectId="wturret",actorTypes=types.ToArray()});
            gaps.RemoveAll(g=>g.sourceId is "ant3" or "wturret" or "turret2");
        }

        public static void RunNests()=>AppendCreatures(AddNests);
        public static void RunVortex()
        {
            ExportedContentAuthoring.AppendMissingUnits();
            AppendCreatures(AddVortex);
        }
        static void AddVortex(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            const string id="vortex";
            string error=Select(id,"UnitVortex",rows,resources,out var source);
            if(error!=null)throw new InvalidDataException(id+": "+error);
            entries.Add(Generate(source,ContentPackage.Directory,owned));
            rules.RemoveAll(r=>r.objectId==id);
            rules.Add(new CreatureObjectRule {objectId=id,actorTypes=new[]{id}});
            gaps.RemoveAll(g=>g.sourceId==id);
        }

        public static void RunCryoSlime()
        {
            ExportedContentAuthoring.AppendMissingUnits();
            AppendCreatures(AddCryoSlime);
        }

        public static void RunPinkSlime()
        {
            ExportedContentAuthoring.AppendMissingUnits();
            AppendCreatures(AddPinkSlime);
        }

        static void AddPinkSlime(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
            =>AddSlime("pinkslime",rows,resources,owned,entries,rules,gaps);

        static void AddCryoSlime(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
            =>AddSlime("cryoslime",rows,resources,owned,entries,rules,gaps);

        static void AddSlime(string id,JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            string error=Select(id,"UnitSlime",rows,resources,out var source);
            if(error!=null)throw new InvalidDataException(id+": "+error);
            entries.Add(Generate(source,ContentPackage.Directory,owned));
            // Separate rule for explicitly placed variants. Ordinary slime rolls stay unchanged.
            rules.RemoveAll(r=>r.objectId==id);
            rules.Add(new CreatureObjectRule {objectId=id,actorTypes=new[]{id}});
            gaps.RemoveAll(g=>g.sourceId==id);
        }

        static void AppendCreatures(Action<JObject[],Dictionary<string,JObject>,HashSet<string>,
            List<CreatureEntry>,List<CreatureObjectRule>,List<CreatureGap>> generate)
        {
            var catalog=JObject.Parse(File.ReadAllText(ContentPackage.Catalog));
            var rows=catalog["definitions"].OfType<JObject>().ToArray();
            var resources=catalog["resources"].OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            IndexSounds(resources.Values);
            var previous=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath);
            var owned=previous.Creatures.Select(c=>c.actorType).ToHashSet(StringComparer.Ordinal);
            var made=new List<CreatureEntry>();
            var rules=previous.Objects.ToList();
            var gaps=previous.Gaps.ToList();
            generate(rows,resources,owned,made,rules,gaps);
            var generated=made.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(made,owned,partial:true);
            previous.Configure(previous.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(made).ToArray(),rules.ToArray(),gaps.ToArray());
            EditorUtility.SetDirty(previous);
            AssetDatabase.SaveAssets();
        }

        static void AddNests(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            Add("eant","eant");
            Add("ebloat","ebloat");
            Add("ant","ant1","ant2");
            void Add(string key,params string[] types)
            {
                bool ant=key=="ant";
                foreach(string id in types)
                {
                    if(entries.Any(e=>e.actorType==id))continue;
                    string error=Select(id,ant?"UnitAnt":"UnitBloatEmitter",rows,resources,out var source,
                        ant?NpcCreatureBehaviours.Ant:NpcCreatureBehaviours.Nest);
                    if(error!=null)throw new InvalidDataException(id+": "+error);
                    entries.Add(Generate(source,ContentPackage.Directory,owned));
                }
                gaps.RemoveAll(g=>g.sourceId==key);
                rules.RemoveAll(r=>r.objectId==key);
                rules.Add(new CreatureObjectRule {objectId=key,actorTypes=types});
            }
        }
    }
}
