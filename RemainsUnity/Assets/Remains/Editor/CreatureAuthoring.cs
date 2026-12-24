using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Creatures from the original data in one pass (no per-creature hand authoring): for every unit type placed in
    // the factory templates (CreatureSources) whose behaviour family is implemented and whose artwork can be imported
    // at full quality, it writes the actor type, animation atlas (the original raster sheet, BlitAnim semantics),
    // prefab, anatomy, initial state and death voice; the rest are listed in CreatureCatalog as gaps with a reason.
    // Values come from AllData (sizes, speeds, health, damage, vision; px → m at 50 px/m, px/frame → m/s at 30 fps);
    // what the original does not define (contact geometry, timings) is the family's documented default.
    // Generated assets are owned by this tool: re-running replaces them; a hand-made asset at a generated path stops it.
    //   batch -executeMethod Remains.Editor.CreatureAuthoring.RunBatch
    public static partial class CreatureAuthoring
    {

        private const string ArtFolder="Assets/Remains/Resources/Original/Creatures";
        private const string PrefabFolder="Assets/Remains/Prefabs/Actors/Creatures";
        private const string SpawnFolder="Assets/Remains/Content/Creatures";
        private const string ActorFolder="Assets/Remains/Resources/Content/actors";
        private const string CatalogPath="Assets/Remains/Resources/"+CreatureCatalog.Resource+".asset";
        private const string AnatomyPath="Assets/Remains/Resources/Content/anatomy.json";
        private const string DeathAudioPath="Assets/Remains/Resources/"+ActorDeathAudioCatalog.Resource+".json";
        private const float PixelsPerMetre=50,FramesPerSecond=30;

        // Behaviour families implemented in Unity (original class → family). A class not listed here is a gap.
        private static readonly Dictionary<string,string> families=new(StringComparer.Ordinal)
            {{"UnitVortex",NpcCreatureBehaviours.Vortex},{"UnitMonstrik",NpcCreatureBehaviours.Crawler},{"UnitBat",NpcCreatureBehaviours.Bat},{"UnitBloat",NpcCreatureBehaviours.Bloat},{"UnitSlime",NpcCreatureBehaviours.Slime}};
        // Vector creatures drawn into animation sheets by Tools/build_creature_sheets.py (rows per state, cells at the
        // unit's registration), newest set first; the raster ones use the original blit sheets.
        private static readonly string[] VectorSheets={"../../.reference/creature-sheets-pink","../../.reference/creature-sheets-undead20-v2","../../.reference/creature-sheets-fish20","../../.reference/creature-sheets-rollers20","../../.reference/creature-sheets-spark20","../../.reference/creature-sheets-drone20","../../.reference/creature-sheets-bloat20","../../.reference/creature-sheets-chiefs","../../.reference/creature-sheets-mchavi-v1","../../.reference/creature-sheets-v9","../../.reference/creature-sheets-v6","../../.reference/creature-sheets-v5","../../.reference/creature-sheets-v4","../../.reference/creature-sheets-v3","../../.reference/creature-sheets-v2","../../.reference/creature-sheets-v1"};

        // Only the raiders (CreatureAuthoringRaiders) over the existing catalog: the other creatures, their anatomy and
        // death voices stay as the last full pass wrote them.
        //   batch -executeMethod Remains.Editor.CreatureAuthoring.RunRaidersBatch
        public static void RunRaidersBatch()
        {
            try {RunRaiders();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void RunRaiders()=>RunHumanoids("raider");
        public static void RunSlavers()=>RunHumanoids("slaver");

        public static void RunRangers()=>RunHumanoids("ranger");
        public static void RunGriffons()=>RunHumanoids("merc");
        public static void RunEnclave()=>RunHumanoids("encl");
        public static void RunZebras()=>RunHumanoids("zebra");
        static void RunHumanoids(string family)
        {
            ExportedContentAuthoring.AppendMissingUnits();
            string package=ContentPackage.Directory;
            var catalog=JObject.Parse(File.ReadAllText(Path.Combine(package,"catalog.json")));
            var rows=((JArray)catalog["definitions"]).OfType<JObject>().ToArray();
            var resources=((JArray)catalog["resources"]).OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            var previous=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath)??throw new InvalidOperationException("Нет каталога существ: сначала полная генерация.");
            var owned=new HashSet<string>(previous.Creatures.Select(c=>c.actorType),StringComparer.Ordinal);
            var template=family!="raider"?new CreatureSources.TemplateObject {objectId=family}:CreatureSources.FactoryObjects(catalog).Single(o=>o.className==RaiderClass && o.problem==null);
            var raiders=new List<CreatureEntry>();
            var rule=family=="bossraider"?Chiefs(rows,owned,raiders):Raiders(template,rows,resources,package,owned,raiders);
            var entries=previous.Creatures.Where(c=>c.family!=NpcCreatureBehaviours.Raider || !c.sourceId.StartsWith(template.objectId,StringComparison.Ordinal)).Concat(raiders).ToArray();
            var rules=previous.Objects.Where(r=>r.objectId!=template.objectId).Append(rule).ToArray();
            var gaps=previous.Gaps.Where(g=>g.sourceId!=template.objectId).ToArray();
            var generated=raiders.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(raiders,owned,partial:true);
            previous.Configure(entries,rules,gaps);EditorUtility.SetDirty(previous);AssetDatabase.SaveAssets();
            foreach(var entry in raiders) Debug.Log($"Рейдер {entry.sourceId} → {entry.actorType}: {string.Join("; ",entry.notes)}.");
            foreach(var variant in rule.variants.Where(v=>!string.IsNullOrEmpty(v.gap))) Debug.Log($"Вариант {variant.unit} не подключён: {variant.gap}");
            Debug.Log($"Рейдеры: типов {raiders.Count}, вариантов подключено {rule.variants.Count(v=>string.IsNullOrEmpty(v.gap))} из {rule.variants.Length}.");
        }

        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        private sealed class Source
        {
            public string id,family,className;public XElement unit;public JObject definition;
            public XElement vis;public XElement[] blits;public JObject sheet;public string[] dieSounds;
            public JObject vector;public string vectorFolder;   // a built vector sheet (manifest entry) instead of a blit sheet
        }

        public static void Run()
        {
            string package=ContentPackage.Directory;
            var catalog=JObject.Parse(File.ReadAllText(Path.Combine(package,"catalog.json")));
            var rows=((JArray)catalog["definitions"]).OfType<JObject>().ToArray();
            var resources=((JArray)catalog["resources"]).OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            IndexSounds(resources.Values);
            var previous=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath);
            var owned=new HashSet<string>(previous?.Creatures.Select(c=>c.actorType)??Enumerable.Empty<string>(),StringComparer.Ordinal);
            var entries=new List<CreatureEntry>();var rules=new List<CreatureObjectRule>();var gaps=new List<CreatureGap>();
            foreach(var template in CreatureSources.FactoryObjects(catalog).OrderBy(o=>o.objectId,StringComparer.Ordinal))
            {
                // Traps and charges are hazards (HazardAuthoring), neither creatures nor gaps.
                if(template.problem==null && template.units.All(u=>CreatureSources.HazardKind(template.className,CreatureSources.UnitXml(catalog,u))!=null)) continue;
                // Raiders: variants by danger and weapon (CreatureAuthoringRaiders), the rule carries their own gaps.
                if(template.problem==null && template.className==RaiderClass) {rules.Add(Raiders(template,rows,resources,package,owned,entries));continue;}
                string reason=template.problem;
                var types=new List<string>();
                if(reason==null && template.className==CreatureSources.TurretClass) reason=Turrets(template,rows,resources,package,owned,entries,types);
                else if(reason==null && template.className==SpriteBotClass) reason=SpriteBots(template,rows,owned,entries,types);
                else if(reason==null && template.className==SpiderMineClass) reason=SpiderMines(template,rows,owned,entries,types);
                else if(reason==null && template.className==RollerClass) reason=Rollers(template,rows,owned,entries,types);
                else if(reason==null && template.className==RobobrainClass) reason=Robobrains(template,rows,owned,entries,types);
                else if(reason==null && template.className==ZombieClass) {rules.Add(Zombies(template,rows,resources,owned,entries));continue;}
                else foreach(string unitId in template.units)
                {
                    if(reason!=null) break;
                    var existing=entries.FirstOrDefault(e=>e.actorType==unitId);
                    if(existing!=null) {types.Add(existing.actorType);continue;}
                    reason=Select(unitId,template.className,rows,resources,out var source);
                    if(reason==null) {var entry=Generate(source,package,owned);entries.Add(entry);types.Add(entry.actorType);}
                }
                if(reason!=null) gaps.Add(new CreatureGap {sourceId=template.objectId,reason=reason});
                else rules.Add(new CreatureObjectRule {objectId=template.objectId,actorTypes=types.ToArray()});
            }
            rules.Add(Raiders(new CreatureSources.TemplateObject {objectId="slaver"},rows,resources,package,owned,entries));
            rules.Add(Raiders(new CreatureSources.TemplateObject {objectId="ranger"},rows,resources,package,owned,entries));
            rules.Add(Raiders(new CreatureSources.TemplateObject {objectId="zebra"},rows,resources,package,owned,entries));
            rules.Add(Raiders(new CreatureSources.TemplateObject {objectId="merc"},rows,resources,package,owned,entries));
            rules.Add(Raiders(new CreatureSources.TemplateObject {objectId="encl"},rows,resources,package,owned,entries));
            rules.Add(Chiefs(rows,owned,entries));
            gaps.RemoveAll(g=>g.sourceId is "bossraider" or "ranger" or "zebra" or "encl" or "merc");
            AddNests(rows,resources,owned,entries,rules,gaps);
            AddCryoSlime(rows,resources,owned,entries,rules,gaps);
            AddPinkSlime(rows,resources,owned,entries,rules,gaps);
            AddVortex(rows,resources,owned,entries,rules,gaps);
            AddMinistryUnit("bossnecr",rows,resources,owned,entries,rules,gaps);
            AddAlicorns(rows,resources,owned,entries,rules,gaps);
            AddGroundRobots(rows,resources,owned,entries,rules,gaps);
            AddUltra(rows,owned,entries,rules,gaps);
            AddBloatKing(rows,resources,owned,entries,rules);
            AddUndeadWaves(rows,resources,owned,entries,rules);
            AddDrones(rows,resources,owned,entries,rules);
            AddMinistryUnit(NpcCreatureBehaviours.Necros,rows,resources,owned,entries,rules,gaps);
            AddFish(rows,resources,owned,entries,rules);
            AddHellhounds(rows,resources,owned,entries,rules);
            AddEnclave(rows,owned,entries,rules,gaps);
            gaps.RemoveAll(g=>g.sourceId=="megadron");
            WriteAnatomy(entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal),owned);
            WriteDeathAudio(entries,owned);
            var asset=previous??ScriptableObject.CreateInstance<CreatureCatalog>();
            asset.Configure(entries.ToArray(),rules.ToArray(),gaps.ToArray());
            if(previous==null) {Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));AssetDatabase.CreateAsset(asset,CatalogPath);}
            EditorUtility.SetDirty(asset);AssetDatabase.SaveAssets();
            foreach(var entry in entries)
                Debug.Log($"Существо {entry.sourceId} → {entry.actorType} ({entry.family}){(entry.notes.Length==0?"":": "+string.Join("; ",entry.notes))}.");
            foreach(var rule in rules) Debug.Log($"Объект {rule.objectId} → {string.Join(" | ",rule.actorTypes)}.");
            foreach(var variant in rules.SelectMany(r=>r.variants).Where(v=>!string.IsNullOrEmpty(v.gap))) Debug.Log($"Вариант {variant.unit} не подключён: {variant.gap}");
            foreach(var gap in gaps) Debug.Log($"Объект {gap.sourceId} не подключён: {gap.reason}");
            Debug.Log($"Существа завода: типов {entries.Count}, объектов подключено {rules.Count}, ещё нет {gaps.Count}.");
        }

        // familyOverride: a family generated by its own pass (zombies) reads its unit and sheet the same way.
        private static string Select(string id,string cls,JObject[] rows,Dictionary<string,JObject> resources,out Source source,string familyOverride=null)
        {
            source=null;
            var unit=rows.FirstOrDefault(r=>(string)r["category"]=="unit" && (string)r["id"]==id);
            if(unit==null) return "нет определения unit "+id+" в выгрузке";
            string family=familyOverride;
            if(family==null && !families.TryGetValue(cls,out family)) return $"поведение класса оригинала {cls} ещё не реализовано";
            // Unit.getXmlParam reads the parent unit first (UnitBloat: "bloat"), then the unit's own values over it.
            // UnitBloat.getXmlParam always loads bloat, even for variants 7–9 with no XML parent attribute.
            string parentId=BloatFamily.Royal(id)?"bloat":(string)unit["parent"];
            var parentRow=parentId==null?null:rows.Single(r=>(string)r["category"]=="unit" && (string)r["id"]==parentId);
            var xml=Inherit(XElement.Parse((string)unit["rawXml"]),parentRow==null?null:XElement.Parse((string)parentRow["rawXml"]));
            var dies=new[]{unit,parentRow}.Where(r=>r!=null).SelectMany(r=>((JArray)r["sounds"]).OfType<JObject>())
                .Where(s=>((string)s["role"]??"").StartsWith("die",StringComparison.Ordinal))
                .Select(s=>(string)s["resource"]).Distinct().ToArray();
            if(dies.Any(string.IsNullOrWhiteSpace))
                Debug.LogWarning($"Не найден ID звука гибели unit:{id}, die={xml.Element("snd")?.Attribute("die")?.Value}. Вариант пропущен.");
            dies=dies.Where(key=>!string.IsNullOrWhiteSpace(key)).Select(key=>AudioClipSource.ExportedPrefix+key).ToArray();
            source=new Source {id=id,family=family,className=cls,unit=xml,definition=unit,dieSounds=dies};
            var sheet=((JArray)unit["graphics"]).OfType<JObject>().FirstOrDefault(g=>(string)g["role"]=="animation-sheet");
            if(sheet!=null)
            {
                var meta=XElement.Parse("<m>"+(string)sheet["metadataXml"]+"</m>");
                if(!resources.TryGetValue((string)sheet["resource"],out var resource)) return "нет ресурса листа "+sheet["resource"];
                // A variant inherits its parent's vis too (zombie): the sheet's parameters are on the one with sprX.
                source.vis=meta.Elements("vis").LastOrDefault(v=>v.Attribute("sprX")!=null)??meta.Element("vis");source.blits=meta.Elements("blit").ToArray();source.sheet=resource;
                return null;
            }
            if(family is NpcCreatureBehaviours.Nest or NpcCreatureBehaviours.Vortex)
            {
                var image=unit["graphics"].Single(g=>(string)g["role"]=="appearance");
                source.sheet=resources[(string)image["resource"]];
                return null;
            }
            // UnitDron(100) uses visualMegaDron at 150%, with separate dront stats.
            var built=VectorSheet(id=="dront"?"bossdron":id,out string sheets);
            if(built==null) {source=null;return "векторный вид не собран в лист (Tools/build_creature_sheets.py)";}
            source.vector=built;source.vectorFolder=sheets;
            return null;
        }

        private static CreatureEntry Generate(Source source,string package,HashSet<string> owned)
        {
            string id=source.id;var notes=new List<string>();
            var phis=source.unit.Element("phis");var move=source.unit.Element("move");var comb=source.unit.Element("comb");
            float width=Num(phis,"sX")/PixelsPerMetre,height=Num(phis,"sY")/PixelsPerMetre,mass=Num(phis,"massa",1);
            float hp=Num(comb,"hp"),damage=Num(comb,"damage"),vision=Num(comb,"vision",1);
            bool vortex=source.family==NpcCreatureBehaviours.Vortex;
            bool nest=source.family==NpcCreatureBehaviours.Nest,ground=source.family is NpcCreatureBehaviours.Crawler or NpcCreatureBehaviours.Ant;
            float walk=nest?0:Num(move,"speed")*FramesPerSecond/PixelsPerMetre,run=nest?0:Num(move,"run",Num(move,"speed"))*FramesPerSecond/PixelsPerMetre;
            if(width<=0 || height<=0 || hp<=0 || damage<0 || (!nest && run<=0)) throw new InvalidDataException($"Существо {id}: неполные размеры, здоровье или скорость в AllData.");

            // Sheet: the original raster or the built vector sheet, hash-checked, as its own texture.
            string input,expected;
            if(source.vector!=null) {input=Path.Combine(source.vectorFolder,(string)source.vector["sheet"]);expected=(string)source.vector["sheetSha256"];}
            else
            {
                var file=((JArray)source.sheet["files"]).OfType<JObject>().Single(f=>Path.GetExtension((string)f["path"]).ToLowerInvariant()==".png");
                input=Path.GetFullPath(Path.Combine(package,(string)file["path"]));expected=(string)file["sha256"];
            }
            var texture=CopySheet(id,input,expected,source.vector!=null || nest || vortex,owned);
            int cellX,cellY;float dx,dy,pixelsPerUnit;bool lyingFrame;AtlasActorClip[] clips;
            if(source.vector!=null)
            {
                cellX=(int)source.vector["cellWidth"];cellY=(int)source.vector["cellHeight"];
                dx=(float)source.vector["registrationX"];dy=(float)source.vector["registrationY"];
                pixelsPerUnit=PixelsPerMetre*(float)source.vector["pixelsPerSourcePixel"]/(id=="dront"?1.5f:1);
                clips=VectorClips(source,notes,out lyingFrame);
            }
            else if(nest || vortex)
            {
                var frame=source.sheet["files"].Single(f=>Path.GetExtension((string)f["path"])==".png");
                float zoom=(float)frame["zoom"];
                cellX=texture.width;cellY=texture.height;dx=(float)frame["originX"]*zoom;dy=(float)frame["originY"]*zoom;
                pixelsPerUnit=PixelsPerMetre*zoom;lyingFrame=false;
                clips=(vortex?new[]{"idle","walk","run","jump","attack","down"}:new[]{"idle","walk","run","jump","down"}).Select(pose=>new AtlasActorClip {pose=pose,count=1,framesPerSecond=1}).ToArray();
            }
            else
            {
                cellX=(int)Num(source.vis,"sprX");cellY=(int)Num(source.vis,"sprY",cellX);
                dx=Num(source.vis,"sprDX",-1);dy=Num(source.vis,"sprDY",-1);
                // Unit.initBlit: the bitmap is offset by sprDX/sprDY (defaults: half width, height − 10).
                if(dx<0) dx=cellX*.5f;if(dy<0) dy=cellY-10;
                pixelsPerUnit=PixelsPerMetre;clips=Clips(source,notes,out lyingFrame);
            }
            if(texture.width%cellX!=0 || texture.height%cellY!=0) throw new InvalidDataException($"Существо {id}: лист {texture.width}×{texture.height} не делится на клетки {cellX}×{cellY}.");
            var art=new AtlasActorArtwork {resource=ArtFolder.Substring("Assets/Remains/Resources/".Length)+"/"+id+"/sheet",width=texture.width,height=texture.height,
                cellWidth=cellX,cellHeight=cellY,pixelsPerUnit=pixelsPerUnit,pivotX=dx/cellX,pivotY=1-dy/cellY,facesLeft=false,clips=clips};
            var atlas=SaveAtlas(id,texture,art,owned);

            var definition=new ActorTypeDefinition
            {
                id=id,presentation="atlas",artwork=art.resource.Substring(0,art.resource.Length-"sheet".Length)+"artwork",
                combatAi=true,hasWeapon=false,alicorn=source.family==NpcCreatureBehaviours.Alicorn,bodyInventory=!BloatFamily.Vanishes(id) && !NpcCreatureBehaviours.DropsLootOnDeath(source.family),canUseDoors=false,bodyMassKg=mass,telekinesisMovable=!nest,
                // Unit vision: a target is noticed within vision × 1000 px (Unit.as); close range and timings: crawler family.
                perception=new NpcPerceptionSettings {sightDistance=vision*1000/PixelsPerMetre,closeDistance=source.family==NpcCreatureBehaviours.Hellhound?8:width*2,recognitionSeconds=.3f,
                    // Unit.findCel / look. Обзор во все стороны сохраняет проверку света, дистанции и стен.
                    weaponConeDegrees=id=="bossnecr" && Num(source.unit.Element("param"),"overlook",0)>0?360:0,
                    memorySeconds=4,hearingDistance=(vortex?Num(comb,"ear"):1)*vision*1000/PixelsPerMetre,eyeHeight=height*(vortex?.5f:.67f),targetHeight=.25f},
                naturalAttack=ground
                    // Bite geometry scaled from the crawler family (CRAWLER_SPEC, radroach); damage and speed are AllData.
                    ?new NaturalAttackDefinition {damageType=DamageTypes.FromOriginal((int)Num(comb,"tipdam",2)),approachSpeed=run,beginDistance=width*1.5f,verticalDistance=Mathf.Max(.65f,height*2.2f),
                        preparationSeconds=.3f,recoverySeconds=1,damage=damage,originX=width*.33f,originY=height*.53f,reach=width*1.25f,radius=Mathf.Max(.08f,height*.4f)}
                    // Touch (attKorp → udarUnit): no preparation; the pause is the victim's 30-frame window between touches.
                    :new NaturalAttackDefinition {damageType=DamageTypes.FromOriginal((int)Num(comb,"tipdam",2)),approachSpeed=walk,beginDistance=width*.5f+.4f,verticalDistance=height+1f,
                        preparationSeconds=0,recoverySeconds=1,damage=damage,bypassDodge=id==DroneCombat.Boss?1:0,originX=0,originY=height*.5f,reach=width*.5f+.3f,radius=Mathf.Max(.1f,height*.4f)},
                behavior=source.family==NpcCreatureBehaviours.Crawler?null:source.family,
                activateTrap=(int)Num(source.unit.Element("param"),"acttrap",2),
                hitProtection=id is "dron3" or "dront"?0:vortex || source.family==NpcCreatureBehaviours.Drone?Num(comb,"armor"):id=="ant3" || id is "scorp3" or "bloat6" or "bloat8" or "bloat9" or "bloat10"?Num(comb,"skin"):0,
                damageFactors=source.family==NpcCreatureBehaviours.Drone || id is "pinkslime" or "ant3" or "bossnecr" or "necros" or "bloat5" or "bloat6" or "bloodwing2" or "scorp3" || BloatFamily.Royal(id) || source.family==NpcCreatureBehaviours.Alicorn?DamageFactors(source.unit):null,
                hitMaterial=MetalClasses.Contains(source.className)?"metal":source.className=="UnitSlime"?"slime":"flesh",
                attackSounds=TouchSounds(Num(comb,"tipdam",0)),
                motion=ground || nest?null:Motion(source,walk)
            };
            if(!nest && walk<=0) notes.Add("нет скорости шага");
            string actorPath=ActorFolder+"/"+id+".asset";Guard(actorPath,id,owned);
            var type=AssetDatabase.LoadAssetAtPath<ActorTypeAsset>(actorPath);
            bool created=type==null;if(created) type=ScriptableObject.CreateInstance<ActorTypeAsset>();
            type.SetDefinition(definition);

            type.SetPrefab(SavePrefab(id,texture,atlas,lyingFrame,owned));
            if(created) AssetDatabase.CreateAsset(type,actorPath);
            EditorUtility.SetDirty(type);
            var entities=EntityAssetCatalog.Load();entities.AddActor(type);EditorUtility.SetDirty(entities);

            Directory.CreateDirectory(SpawnFolder);
            string spawnPath=SpawnFolder+"/"+id+"-spawn.asset";Guard(spawnPath,id,owned);
            var spawn=AssetDatabase.LoadAssetAtPath<NpcSpawnAsset>(spawnPath);
            if(spawn==null) {spawn=ScriptableObject.CreateInstance<NpcSpawnAsset>();spawn.Configure(id,id,hp,null);AssetDatabase.CreateAsset(spawn,spawnPath);}
            else spawn.Configure(id,id,hp,null);
            EditorUtility.SetDirty(spawn);
            string inventoryPath=SpawnFolder+"/"+id+"-inventory.asset";Guard(inventoryPath,id,owned);
            if(definition.bodyInventory) CreatureLootAuthoring.Install(inventoryPath,id,source.unit,spawn);
            if(source.dieSounds.Length==0) notes.Add(source.unit.Element("snd")?.Attribute("die") is {} death
                ?$"звук гибели {death.Value} не найден в банках Snd":"нет голоса смерти в AllData");
            pendingAnatomy[id]=Anatomy(id,art,width,height);
            if(source.family==NpcCreatureBehaviours.Hellhound)
                pendingAnatomy[id].crouchingMovement=new MovementHull {
                    width=Num(phis,"sitX",width*PixelsPerMetre)/PixelsPerMetre,height=Num(phis,"sitY")/PixelsPerMetre};
            sounds[id]=source.dieSounds;
            var generated=new CreatureEntry {sourceId=id,actorType=id,family=source.family,spawn=spawn,
                deathLoot=definition.bodyInventory?null:CreatureDeathLootAuthoring.Install(id,source.unit),deathLootHeight=definition.bodyInventory?0:height,notes=notes.ToArray()};
            CreatureDeathLootAuthoring.StoryDrops(generated,source.unit);
            return generated;
        }

        // The sheet (the original raster or a built vector sheet), hash-checked, as the creature's own texture.
        private static Texture2D CopySheet(string id,string input,string expected,bool smooth,HashSet<string> owned)
        {
            if(Hash(input)!=expected) throw new InvalidDataException($"Существо {id}: лист {input} не совпадает с SHA256 источника.");
            string folder=ArtFolder+"/"+id;Directory.CreateDirectory(folder);
            string texturePath=folder+"/sheet.png";
            Guard(texturePath,id,owned);
            File.Copy(input,texturePath,true);AssetDatabase.ImportAsset(texturePath,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.textureType=TextureImporterType.Default;importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.npotScale=TextureImporterNPOTScale.None;importer.mipmapEnabled=false;importer.filterMode=smooth?FilterMode.Bilinear:FilterMode.Point;
            importer.alphaIsTransparency=true;importer.maxTextureSize=8192;importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        }
        private static AtlasSpriteAsset SaveAtlas(string id,Texture2D texture,AtlasActorArtwork art,HashSet<string> owned)
        {
            string atlasPath=ArtFolder+"/"+id+"/artwork.asset";Guard(atlasPath,id,owned);
            var atlas=AssetDatabase.LoadAssetAtPath<AtlasSpriteAsset>(atlasPath);
            if(atlas==null) {atlas=ScriptableObject.CreateInstance<AtlasSpriteAsset>();atlas.Configure(texture,art);AssetDatabase.CreateAsset(atlas,atlasPath);}
            else atlas.Configure(texture,art);
            AtlasSpriteAssetEditor.Rebuild(atlas);
            return atlas;
        }
        private static AtlasActorVisual SavePrefab(string id,Texture2D texture,AtlasSpriteAsset atlas,bool lyingFrame,HashSet<string> owned,bool rolls=false)
        {
            Directory.CreateDirectory(PrefabFolder);
            string prefabPath=PrefabFolder+"/"+id+".prefab",materialPath=PrefabFolder+"/"+id+".mat";Guard(prefabPath,id,owned);Guard(materialPath,id,owned);
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null) {material=WorldArtworkMaterial.Create(texture);AssetDatabase.CreateAsset(material,materialPath);}
            var root=new GameObject(id);
            try
            {
                var renderer=root.AddComponent<SpriteRenderer>();renderer.sprite=atlas.Frames("idle")[0];renderer.sortingOrder=20;renderer.sharedMaterial=material;
                var visual=root.AddComponent<AtlasActorVisual>();visual.SetRenderer(renderer);
                ShieldAuthoring.Attach(id,visual,renderer);
                if(id=="thunderhead")ThunderBatteryAuthoring.Attach(visual,renderer);
                // A lying pose that is the standing frame (no die/death row) is drawn turned over and greyed, as the radroach.
                visual.ConfigureDeadPresentation(lyingFrame,0);visual.ConfigureRolling(rolls);
                return PrefabUtility.SaveAsPrefabAsset(root,prefabPath).GetComponent<AtlasActorVisual>();
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
        // A built vector sheet of a unit (manifest entry) and its folder, from the newest sheet set that has it.
        private static JObject VectorSheet(string id,out string folder)
        {
            foreach(string set in VectorSheets)
            {
                folder=Path.GetFullPath(Path.Combine(Application.dataPath,set));
                string manifest=Path.Combine(folder,"manifest.json");
                if(File.Exists(manifest) && JObject.Parse(File.ReadAllText(manifest))["units"]?[id] is JObject built) return built;
            }
            folder=null;return null;
        }

        // Unit classes that set mat = 1 (metal) in their constructors; UnitSlime sets 12.
        private static readonly HashSet<string> MetalClasses=new(StringComparer.Ordinal) {"UnitVortex","UnitMsp","UnitDamager","UnitAIRobot","UnitDestr","UnitBossDron","UnitDron"};
        // Unit.udarUnit: the touch sound by the attacker's damage type.
        private static string[] TouchSounds(float damageType)
        {
            string[] names=damageType switch {14=>new[]{"fang_hit1","fang_hit2","fang_hit3"},10=>new[]{"acid"},9=>new[]{"electro"},16=>new[]{"hit_necr"},_=>new[]{"hit_flesh"}};
            return names.Select(name=>"exported:"+(soundIds.TryGetValue(name,out string id)?id:throw new InvalidDataException("Нет исходного звука "+name))).ToArray();
        }
        private static readonly Dictionary<string,string> soundIds=new(StringComparer.Ordinal);
        // The export's sound resources by their original names (TouchSounds).
        private static void IndexSounds(IEnumerable<JObject> resources)
        {
            soundIds.Clear();
            foreach(var resource in resources.Where(r=>(string)r["kind"]=="sound"))
                foreach(var name in ((JArray)resource["names"]).Select(n=>(string)n)) soundIds.TryAdd(name,(string)resource["id"]);
        }
        private static CreatureMotionSettings Motion(Source source,float walk)
        {
            var move=source.unit.Element("move");var un=source.unit.Element("un");
            float run=source.family==NpcCreatureBehaviours.Vortex?walk*3:move?.Attribute("run")!=null?Num(move,"run")*FramesPerSecond/PixelsPerMetre:walk*2;   // UnitBat/UnitBloat: runSpeed = 2 × speed
            return new CreatureMotionSettings {jumpSpeed=(source.family is NpcCreatureBehaviours.Fish or NpcCreatureBehaviours.Hellhound || source.family==NpcCreatureBehaviours.Alicorn && source.id!="bossalicorn")?Num(move,"jump")*FramesPerSecond/PixelsPerMetre:0,walkSpeed=walk,runSpeed=Mathf.Max(run,walk),acceleration=Num(move,"accel",1)*FramesPerSecond*FramesPerSecond/PixelsPerMetre,
                dashRange=Num(un,"attr",400)/PixelsPerMetre,dashChance=Num(un,"attch",.4f)};
        }
        private static XElement Inherit(XElement unit,XElement parent)
        {
            if(parent==null) return unit;
            var merged=new XElement(parent);
            foreach(var own in unit.Elements())
            {
                var target=merged.Element(own.Name);
                if(target==null) {merged.Add(new XElement(own));continue;}
                foreach(var attribute in own.Attributes()) target.SetAttributeValue(attribute.Name,attribute.Value);
            }
            foreach(var attribute in unit.Attributes()) merged.SetAttributeValue(attribute.Name,attribute.Value);
            return merged;
        }
        // Vector sheets: a row per state clip (stay/fly/attack/die) or one looping row (the clip's own frames), 30 fps.
        private static AtlasActorClip[] VectorClips(Source source,List<string> notes,out bool lyingFrame)
        {
            var rows=((JArray)source.vector["rows"]).OfType<JObject>().Select((r,i)=>(label:(string)r["label"],frames:(int)r["frames"],row:i)).ToList();
            AtlasActorClip Clip(string pose,(string label,int frames,int row) r,bool loop)=>new() {pose=pose,row=r.row,column=0,count=r.frames,
                framesPerSecond=FramesPerSecond,loop=loop && r.frames>1,loopStartFrame=0};
            var byLabel=rows.ToDictionary(r=>r.label,StringComparer.Ordinal);
            lyingFrame=false;
            if(source.id=="bossnecr")
                return new[]{Clip("idle",(label:"stay",frames:1,row:byLabel["stay"].row),false),Clip("walk",byLabel["walk"],true),
                    Clip("run",byLabel["run"],true),Clip("jump",byLabel["jump"],false),Clip("attack",byLabel["punch"],false),Clip("down",byLabel["die"],false)};
            if(source.family==NpcCreatureBehaviours.Fish)
                return new[]{Clip("idle",byLabel["plav"],true),Clip("walk",byLabel["plav"],true),
                    Clip("run",byLabel["run"],true),Clip("jump",byLabel["stay"],false),
                    Clip("attack",byLabel["attack"],true),Clip("down",byLabel["die"],false)};
            if(byLabel.TryGetValue("fly",out var fly))
            {
                var stay=byLabel.TryGetValue("stay",out var s)?s:fly;
                var attack=byLabel.TryGetValue("attack",out var a)?a:fly;
                var result=new List<AtlasActorClip> {Clip("idle",stay,true),Clip("walk",fly,true),Clip("run",fly,true),Clip("jump",fly,true),Clip("attack",attack,true)};
                if(byLabel.TryGetValue("die",out var die)) result.Add(Clip("down",die,false));
                else {lyingFrame=true;result.Add(Clip("down",(stay.label,1,stay.row),false));notes.Add("нет анимации смерти — лежит стоящий кадр");}
                return result.ToArray();
            }
            if(rows.Count!=1) throw new InvalidDataException($"Существо {source.id}: ряды листа без метки fly не разобраны: {string.Join(", ",rows.Select(r=>r.label))}.");
            var only=rows[0];lyingFrame=true;
            notes.Add("одна анимация на все позы; смерть — стоящий кадр перевёрнут");
            return new[]{Clip("idle",only,true),Clip("walk",only,true),Clip("run",only,true),Clip("jump",only,true),Clip("attack",only,true),Clip("down",(only.label,1,only.row),false)};
        }

        // BlitAnim (serv/BlitAnim.as): row y, frames ff…ff+len−1 stepped by df per 30 fps tick, replay from rf.
        private static AtlasActorClip[] Clips(Source source,List<string> notes,out bool lyingFrame)
        {
            var blits=source.blits.ToDictionary(b=>(string)b.Attribute("id"),StringComparer.Ordinal);
            AtlasActorClip Clip(string pose,XElement blit,bool? loop=null)=>BlitClip(pose,blit,loop);
            if(!blits.TryGetValue("stay",out var stay)) throw new InvalidDataException($"Существо {source.id}: нет анимации stay.");
            if(source.family==NpcCreatureBehaviours.Necros)
            {
                lyingFrame=false;
                return new[]{"idle","walk","run","jump","attack","down"}.Select(pose=>Clip(pose,stay,true)).ToArray();
            }
            if(source.family==NpcCreatureBehaviours.Alicorn)
            {
                lyingFrame=false;
                var flight=blits["fly"];
                var stride=source.id=="bossalicorn"?flight:blits["walk"];
                return new[]{Clip("idle",stay),Clip("walk",stride),Clip("run",stride),Clip("jump",flight),Clip("attack",flight),Clip("down",blits["die"],false)};
            }
            var clips=new List<AtlasActorClip> {Clip("idle",stay,false)};
            if(source.family==NpcCreatureBehaviours.Hellhound)
            {
                clips.Add(Clip("climb",blits["laz"]));
                clips.Add(Clip("crawl",blits["polz"]));
                clips.Add(Clip("crouch",blits["sit"],false));
            }
            clips.Add(blits.TryGetValue("walk",out var walk)?Clip("walk",walk):Rename(Clip("idle",stay,false),"walk",notes,"шаг"));
            clips.Add(blits.TryGetValue("run",out var run)?Clip("run",run):Rename(clips[1],"run",notes,"бег"));
            clips.Add(blits.TryGetValue("jump",out var jump)?Clip("jump",jump,false):Rename(clips[0],"jump",notes,"прыжок"));
            // Lying: the dying animation holding its last frame, else the static dead frame, else the standing frame.
            lyingFrame=false;
            if(blits.TryGetValue("die",out var die)) clips.Add(Clip("down",die,false));
            else if(blits.TryGetValue("death",out var death)) clips.Add(Clip("down",death,false));
            else {lyingFrame=true;clips.Add(Rename(clips[0],"down",notes,"лежачая поза (стоящий кадр перевёрнут)"));}
            return clips.ToArray();
        }
        // BlitAnim (serv/BlitAnim.as): row y, frames ff…ff+len−1 stepped by df per 30 fps tick, replay from rf.
        private static AtlasActorClip BlitClip(string pose,XElement blit,bool? loop=null)
        {
            int first=(int)Num(blit,"ff",0),count=(int)Num(blit,"len",1);
            bool replay=loop??blit.Attribute("rep")!=null;
            int restart=(int)Num(blit,"rf",first);
            return new AtlasActorClip {pose=pose,row=(int)Num(blit,"y",0),column=first,count=count,framesPerSecond=FramesPerSecond*Num(blit,"df",1),
                loop=replay && count>1,loopStartFrame=replay && count>1?Mathf.Clamp(restart-first,0,count-1):0};
        }
        private static AtlasActorClip Rename(AtlasActorClip clip,string pose,List<string> notes,string what)
        {
            notes.Add($"в листе нет анимации «{what}» — взят кадр {clip.pose}");
            return new AtlasActorClip {pose=pose,row=clip.row,column=clip.column,count=clip.count,framesPerSecond=clip.framesPerSecond,loop=clip.loop,loopStartFrame=clip.loopStartFrame};
        }

        // The movement hull is the original sX × sY; hit circles: a head at the front and the body (one circle when short).
        private static readonly Dictionary<string,AnatomyDefinition> pendingAnatomy=new(StringComparer.Ordinal);
        private static AnatomyDefinition Anatomy(string id,AtlasActorArtwork art,float width,float height)
        {
            var regions=new List<HitRegionDefinition>();
            float headRadius=height*.53f;
            if(width>=height*1.5f) regions.Add(new HitRegionDefinition {id="head",x=width*.5f-headRadius*.5f,y=height*.6f,radius=headRadius});
            regions.Add(new HitRegionDefinition {id="torso",x=width>=height*1.5f?-width*.12f:0,y=height*.5f,radius=Mathf.Max(height*.5f,width*.3f)});
            foreach(var region in regions)
                region.poses=art.clips.Select(clip=>new HitRegionPose {pose=clip.pose,
                    centers=Enumerable.Repeat(new Vector2(region.x,clip.pose=="down"?Mathf.Min(region.y,height*.4f):region.y),clip.count).ToArray()}).ToArray();
            return new AnatomyDefinition {id=id,atlasArtwork=art.resource.Substring(0,art.resource.Length-"sheet".Length)+"artwork",
                movement=new MovementHull {width=width,height=height},regions=regions.ToArray()};
        }
        // scope: the generated entries this run replaces (null: every generated one, the full pass).
        private static void WriteAnatomy(HashSet<string> generated,HashSet<string> owned,HashSet<string> scope=null)
        {
            var json=JObject.Parse(File.ReadAllText(AnatomyPath));var list=(JArray)json["anatomies"];
            foreach(var item in list.OfType<JObject>().ToArray())
            {
                string id=(string)item["id"];
                if(!generated.Contains(id) && (scope!=null || !owned.Contains(id))) continue;
                if(!owned.Contains(id)) throw new InvalidOperationException($"Анатомия {id} уже есть и создана не генератором существ; она не заменена.");
                item.Remove();
            }
            foreach(string id in generated.OrderBy(v=>v,StringComparer.Ordinal))
                list.Add(JObject.Parse(Remains.Serialization.StateJson.ToJson(pendingAnatomy[id])));
            File.WriteAllText(AnatomyPath,json.ToString(Newtonsoft.Json.Formatting.Indented)+"\n");
            AssetDatabase.ImportAsset(AnatomyPath,ImportAssetOptions.ForceUpdate);
            pendingAnatomy.Clear();
        }
        private static void WriteDeathAudio(List<CreatureEntry> entries,HashSet<string> owned,bool partial=false)
        {
            var json=JObject.Parse(File.ReadAllText(DeathAudioPath));var list=(JArray)json["entries"];
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            foreach(var item in list.OfType<JObject>().ToArray())
            {
                string type=(string)item["actorType"];
                if(!generated.Contains(type) && (partial || !owned.Contains(type))) continue;
                if(!owned.Contains(type)) throw new InvalidOperationException($"Голос смерти {type} задан вручную; он не заменён.");
                item.Remove();
            }
            foreach(var entry in entries)
            {
                var source=sounds.TryGetValue(entry.sourceId,out var clips)?clips:null;
                if(source==null || source.Length==0) continue;
                list.Add(new JObject {["actorType"]=entry.actorType,["sourceBank"]="unit:"+entry.sourceId,["clips"]=new JArray(source),["gain"]=1});
            }
            File.WriteAllText(DeathAudioPath,json.ToString(Newtonsoft.Json.Formatting.Indented)+"\n");
            AssetDatabase.ImportAsset(DeathAudioPath,ImportAssetOptions.ForceUpdate);
        }
        private static readonly Dictionary<string,string[]> sounds=new(StringComparer.Ordinal);

        private static void Guard(string path,string id,HashSet<string> owned)
        {
            if(AssetDatabase.LoadMainAssetAtPath(path)!=null && !owned.Contains(id))
                throw new InvalidOperationException($"Существо {id}: {path} уже существует и создано не генератором; оно не заменено.");
        }
        static ActorTypeDefinition.DamageFactor[] DamageFactors(XElement unit)
        {
            var node=unit.Element("vulner")??throw new InvalidDataException($"Нет уязвимостей существа {unit.Attribute("id")}.");
            // UnitNecros дополняет таблицу иммунитетом к некротическому урону.
            if((string)unit.Attribute("id")=="necros")
                node=new XElement(node.Name,node.Attributes(),new XAttribute("necro",0));
            return node.Attributes().Select(attr=>new ActorTypeDefinition.DamageFactor
            {
                type=attr.Name.LocalName switch {"phis"=>DamageTypes.Physical,"necro"=>DamageTypes.Necrotic,"bul"=>DamageTypes.Bullet,"spark"=>DamageTypes.Electric,"expl"=>DamageTypes.Explosion,_=>attr.Name.LocalName},
                factor=(float)attr
            }).ToArray();
        }
        private static float Num(XElement element,string name,float? fallback=null)
        {
            string value=(string)element?.Attribute(name);
            if(value!=null) return float.Parse(value,CultureInfo.InvariantCulture);
            return fallback??throw new InvalidDataException($"Нет атрибута {name} в {element?.Name}.");
        }
        private static string Hash(string path) {using var stream=File.OpenRead(path);using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
    }
}
