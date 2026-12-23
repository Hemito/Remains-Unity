using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Zombies (UnitZombie, stage 1) in the creature pass: the object zombie becomes zombieN by the danger of its room
    // (Location.randomCid, biome 0 — the factory: 0–4), each on ZombieBrain over the raiders' mind. Values are AllData
    // (unit zombie and its variant: phis, move speed/run/jump/accel, comb hp/damage/armor/raddamage, un ss/glow) on the
    // original raster sheet sprZombieN (BlitAnim rows: stay, trot, run, jump by vertical speed, die, dig, walk). The
    // glowing ghoul (ss 5) radiates (radioactiv 1 within 120 px, its flare 20 within 1200 px). Variants 5 and 6 are placed explicitly in trials and
    // other biomes.
    public static partial class CreatureAuthoring
    {
        private const string ZombieClass="UnitZombie";
        private static readonly int[] FactoryZombies={0,1,2,3,4,5,6,7,8,9};
        // UnitZombie.jump stab: frame = (dy × 0.6 + 8) / 16 of 16, dy in px a frame down — vy 8 m/s up is the first frame.
        private static readonly MotionFramePoint[] ZombieJumpFrames={new() {velocity=-8,frame=15},new() {velocity=8,frame=0}};

        //   batch -executeMethod Remains.Editor.CreatureAuthoring.RunZombiesBatch
        public static void RunZombiesBatch()
        {
            try {RunZombies();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void RunZombies()=>GenerateZombies(null);
        public static void RunTrialZombies()=>GenerateZombies(id=>id is "zombie5" or "zombie6");
        public static void RunCanterZombies()=>GenerateZombies(id=>id is "zombie7" or "zombie8" or "zombie9");
        static void GenerateZombies(Predicate<string> replace)
        {
            ExportedContentAuthoring.AppendMissingUnits();
            var catalog=JObject.Parse(File.ReadAllText(ContentPackage.Catalog));
            var rows=((JArray)catalog["definitions"]).OfType<JObject>().ToArray();
            var resources=((JArray)catalog["resources"]).OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            IndexSounds(resources.Values);
            var previous=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath)??throw new InvalidOperationException("Нет каталога существ: сначала полная генерация.");
            var owned=new HashSet<string>(previous.Creatures.Select(c=>c.actorType),StringComparer.Ordinal);
            var template=CreatureSources.FactoryObjects(catalog).Single(o=>o.className==ZombieClass && o.problem==null);
            var made=new List<CreatureEntry>();
            if(replace!=null)made.AddRange(previous.Creatures.Where(c=>c.family==NpcCreatureBehaviours.Zombie && !replace(c.sourceId)));
            var rule=Zombies(template,rows,resources,owned,made);
            var entries=previous.Creatures.Where(c=>c.family!=NpcCreatureBehaviours.Zombie).Concat(made).ToArray();
            var rules=previous.Objects.Where(r=>r.objectId!=template.objectId).Append(rule).ToArray();
            var gaps=previous.Gaps.Where(g=>g.sourceId!=template.objectId).ToArray();
            if(replace!=null)made.RemoveAll(c=>!replace(c.sourceId));
            var generated=made.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(made,owned,partial:true);
            previous.Configure(entries,rules,gaps);EditorUtility.SetDirty(previous);AssetDatabase.SaveAssets();
            foreach(var entry in made) Debug.Log($"Зомби {entry.actorType}: {string.Join("; ",entry.notes)}.");
            foreach(var variant in rule.variants.Where(v=>!string.IsNullOrEmpty(v.gap))) Debug.Log($"Вариант {variant.unit} не подключён: {variant.gap}");
        }

        private static CreatureObjectRule Zombies(CreatureSources.TemplateObject template,JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,List<CreatureEntry> entries)
        {
            var variants=new List<CreatureVariant>();
            foreach(string unitId in template.units)
            {
                int cid=int.Parse(unitId.Substring("zombie".Length));
                var variant=new CreatureVariant {unit=unitId,cid=cid};variants.Add(variant);
                if(!FactoryZombies.Contains(cid)) {variant.gap="неизвестный вариант зомби";continue;}
                var made=entries.FirstOrDefault(e=>e.sourceId==unitId);
                if(made!=null) {variant.actorType=made.actorType;continue;}
                string reason=Select(unitId,ZombieClass,rows,resources,out var source,NpcCreatureBehaviours.Zombie);
                if(reason!=null) {variant.gap=reason;continue;}
                var entry=GenerateZombie(source,owned);
                entries.Add(entry);variant.actorType=entry.actorType;
            }
            return new CreatureObjectRule {objectId=template.objectId,actorTypes=variants.Where(v=>v.actorType!=null).Select(v=>v.actorType).ToArray(),
                variantRule=CreatureObjectRule.ZombieVariants,variants=variants.ToArray()};
        }

        private static AtlasActorClip[] ZombieClips(string id,IEnumerable<XElement> rows)
        {
            var blits=rows.ToDictionary(b=>(string)b.Attribute("id"),StringComparer.Ordinal);
            XElement Blit(string name)=>blits.TryGetValue(name,out var blit)?blit:throw new InvalidDataException($"Зомби {id}: нет анимации {name}.");
            var jump=BlitClip("jump",Blit("jump"),false);jump.verticalFrames=ZombieJumpFrames;
            var clips=new List<AtlasActorClip>{BlitClip("idle",Blit("stay"),false),BlitClip("walk",Blit("walk")),BlitClip("trot",Blit("trot")),BlitClip("run",Blit("run")),jump,
                BlitClip("down",Blit("die"),false),BlitClip(ZombieBrain.EmergingMode,Blit("dig"),false)};
            foreach(string name in new[]{"pre","super"})
                if(blits.TryGetValue(name,out var action))clips.Add(BlitClip(name,action));
            return clips.ToArray();
        }

        // Refresh the atlas and matching hit regions. Existing prefab references and spawn settings stay intact.
        public static void RefreshZombieActions()
        {
            var anatomy=JObject.Parse(File.ReadAllText(AnatomyPath));
            var actors=((JArray)anatomy["anatomies"]).OfType<JObject>().ToDictionary(r=>(string)r["id"]);
            var definitions=((JArray)JObject.Parse(File.ReadAllText(ContentPackage.Catalog))["definitions"]).OfType<JObject>();
            foreach(var row in definitions.Where(r=>(string)r["category"]=="unit" && ((string)r["id"]).StartsWith("zombie",StringComparison.Ordinal)))
            {
                string id=(string)row["id"];
                if(id=="zombie")continue;
                var sheet=((JArray)row["graphics"]).OfType<JObject>().Single(g=>(string)g["role"]=="animation-sheet");
                var clips=ZombieClips(id,XElement.Parse("<m>"+(string)sheet["metadataXml"]+"</m>").Elements("blit"));
                if(!clips.Any(c=>c.pose is "pre" or "super"))continue;
                string path=ArtFolder+"/"+id+"/artwork.asset";
                var atlas=AssetDatabase.LoadAssetAtPath<AtlasSpriteAsset>(path)??throw new InvalidDataException("Нет атласа "+path);
                var art=atlas.CreateDefinition();
                var old=art.clips.SelectMany(c=>atlas.Frames(c.pose)).ToArray();
                art.clips=clips;
                atlas.Configure(atlas.Texture,art);
                AtlasSpriteAssetEditor.Rebuild(atlas);
                EmpaluAtlas.Find(art)?.Verify(atlas);
                if(!old.SequenceEqual(clips.SelectMany(c=>atlas.Frames(c.pose)).Take(old.Length)))
                    throw new InvalidDataException("Изменились ссылки на кадры "+path);
                var body=actors[id];
                var movement=body["movement"];
                var regenerated=Anatomy(id,art,(float)movement["width"],(float)movement["height"]);
                var regions=(JArray)body["regions"];
                foreach(var region in regenerated.regions)
                {
                    var poses=(JArray)regions.Single(r=>(string)r["id"]==region.id)["poses"];
                    foreach(var pose in region.poses.Where(p=>p.pose is "pre" or "super"))
                    {
                        var replacement=JObject.Parse(Remains.Serialization.StateJson.ToJson(pose));
                        var prior=poses.SingleOrDefault(p=>(string)p["pose"]==pose.pose);
                        if(prior==null)poses.Add(replacement);
                        else prior.Replace(replacement);
                    }
                }
                Debug.Log($"ZombieAction PASS {id} {clips.Last().pose} × {clips.Last().count}");
            }
            File.WriteAllText(AnatomyPath,anatomy.ToString(Newtonsoft.Json.Formatting.Indented)+"\n");
            AssetDatabase.ImportAsset(AnatomyPath,ImportAssetOptions.ForceUpdate);
        }

        private static CreatureEntry GenerateZombie(Source source,HashSet<string> owned)
        {
            string id=source.id;string package=ContentPackage.Directory;
            var phis=source.unit.Element("phis");var move=source.unit.Element("move");var comb=source.unit.Element("comb");var un=source.unit.Element("un");
            float width=Num(phis,"sX")/PixelsPerMetre,height=Num(phis,"sY")/PixelsPerMetre,mass=Num(phis,"massa",1);
            float hp=Num(comb,"hp"),damage=Num(comb,"damage"),armor=Num(comb,"armor",0),vision=Num(comb,"vision",1),ear=Num(comb,"ear",1);
            float Speed(string name)=>Num(move,name)*FramesPerSecond/PixelsPerMetre;
            int super=(int)Num(un,"ss",0);

            var file=((JArray)source.sheet["files"]).OfType<JObject>().Single(f=>Path.GetExtension((string)f["path"]).ToLowerInvariant()==".png");
            var texture=CopySheet(id,Path.GetFullPath(Path.Combine(package,(string)file["path"])),(string)file["sha256"],false,owned);
            int cellX=(int)Num(source.vis,"sprX"),cellY=(int)Num(source.vis,"sprY",cellX);
            float dx=Num(source.vis,"sprDX",-1),dy=Num(source.vis,"sprDY",-1);
            if(dx<0) dx=cellX*.5f;if(dy<0) dy=cellY-10;
            var clips=ZombieClips(id,source.blits);
            if(texture.width%cellX!=0 || texture.height%cellY!=0) throw new InvalidDataException($"Зомби {id}: лист {texture.width}×{texture.height} не делится на клетки {cellX}×{cellY}.");
            var art=new AtlasActorArtwork {resource=ArtFolder.Substring("Assets/Remains/Resources/".Length)+"/"+id+"/sheet",width=texture.width,height=texture.height,
                cellWidth=cellX,cellHeight=cellY,pixelsPerUnit=PixelsPerMetre,pivotX=dx/cellX,pivotY=1-dy/cellY,facesLeft=false,clips=clips};
            var atlas=SaveAtlas(id,texture,art,owned);

            float tipdam=Num(comb,"tipdam",2);
            var raider=new RaiderSettings
            {
                attacker=RaiderAttacker.Teeth,zombie=true,resurrects=source.unit.Element("un")?.Attribute("res")!=null,walkSpeed=Speed("speed"),zombieRun=Speed("run"),jumpSpeed=Speed("jump"),
                acceleration=Num(move,"accel",5)*FramesPerSecond/PixelsPerMetre,holdDistance=0,weaponInTeeth=false,stroll=true,climbsLadders=false,slowness=0,
                attackReach=(super==7?400:200)/PixelsPerMetre,zombieSuper=super,
                // UnitZombie.setSuper: venom, acid, radiation and pink cloud.
                angerFrames=super switch {1=>90,9=>75,3 or 4=>150,5=>140,6=>220,_=>120},prepareFrames=super switch {2 or 7=>10,6=>15,3 or 4 or 8=>18,_=>30},
                superFrames=super switch {1 or 9=>20,3 or 4 or 8=>10,5 or 6=>45,2 or 7=>50,_=>75},
                bodyHit=new NaturalAttackDefinition {damageType=DamageTypes.FromOriginal((int)tipdam),approachSpeed=Speed("speed"),beginDistance=width*.5f+.4f,verticalDistance=height+1f,
                    preparationSeconds=0,recoverySeconds=1,damage=damage,originX=0,originY=height*.5f,reach=width*.5f+.3f,radius=Mathf.Max(.1f,height*.4f)}
            };
            // UnitZombie.dropLoot calls Unit.explosion with explKol=15, a cloud at the feet.
            if(super==8)
            {
                var weapons=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(MineContentAuthoring.CatalogAsset)
                    ??throw new InvalidOperationException("Нет каталога оружия для Розового Облака гуля.");
                var serialized=new SerializedObject(weapons);
                MineContentAuthoring.Store(new WeaponDefinition {id=GasPulse.DeathPink,damageType=DamageTypes.Pink,explosive=true,
                    damage=damage*.4f,range=150/PixelsPerMetre,cooldown=1,holdingArea=new HoldingArea()},serialized.FindProperty("weapons"));
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(weapons);
                HazardAuthoring.WriteAudio(new List<JObject> {new() {["weapon"]=GasPulse.DeathPink,["clip"]=AudioClipSource.ExportedPrefix+"sound:56",
                    ["kind"]="explosion",["minGain"]=1,["maxGain"]=1}});
            }
            var definition=new ActorTypeDefinition
            {
                id=id,presentation="atlas",artwork=art.resource.Substring(0,art.resource.Length-"sheet".Length)+"artwork",
                combatAi=true,hasWeapon=false,bodyInventory=true,canUseDoors=false,bodyMassKg=mass,telekinesisMovable=true,
                // Unit vision and ear × 1000 px (defaults 1); an unalarmed zombie looks with 0.7 of it (not carried over).
                perception=new NpcPerceptionSettings {sightDistance=vision*1000/PixelsPerMetre,closeDistance=80/PixelsPerMetre,recognitionSeconds=.3f,memorySeconds=4,
                    hearingDistance=ear*1000/PixelsPerMetre,eyeHeight=height*.64f,targetHeight=.7f},
                damageFactors=id is "zombie7" or "zombie8" or "zombie9"?DamageFactors(source.unit):null,
                deathExplosion=super==8?GasPulse.DeathPink:null,
                behavior=NpcCreatureBehaviours.Zombie,raider=raider,hitMaterial="flesh",hitProtection=armor,attackSounds=TouchSounds(tipdam),
                activateTrap=(int)Num(source.unit.Element("param"),"acttrap",2),radiationHit=Num(comb,"raddamage",0),
                // setSuper 5: radioactiv 1 within 120 px; the flare 20 within 1200 px.
                radiationAura=super==5?new RadiationAura {strength=1,radius=120/PixelsPerMetre,flareStrength=20,flareRadius=1200/PixelsPerMetre}:null
            };
            string actorPath=ActorFolder+"/"+id+".asset";Guard(actorPath,id,owned);
            var type=AssetDatabase.LoadAssetAtPath<ActorTypeAsset>(actorPath);bool created=type==null;
            if(created) type=ScriptableObject.CreateInstance<ActorTypeAsset>();
            type.SetDefinition(definition);type.SetPrefab(SavePrefab(id,texture,atlas,false,owned));
            if(created) AssetDatabase.CreateAsset(type,actorPath);
            EditorUtility.SetDirty(type);
            var entities=EntityAssetCatalog.Load();entities.AddActor(type);EditorUtility.SetDirty(entities);

            Directory.CreateDirectory(SpawnFolder);
            string spawnPath=SpawnFolder+"/"+id+"-spawn.asset";Guard(spawnPath,id,owned);
            var spawn=AssetDatabase.LoadAssetAtPath<NpcSpawnAsset>(spawnPath);bool newSpawn=spawn==null;
            if(newSpawn) spawn=ScriptableObject.CreateInstance<NpcSpawnAsset>();
            spawn.Configure(id,id,hp,null);
            if(newSpawn) AssetDatabase.CreateAsset(spawn,spawnPath);else EditorUtility.SetDirty(spawn);
            string inventoryPath=SpawnFolder+"/"+id+"-inventory.asset";Guard(inventoryPath,id,owned);
            CreatureLootAuthoring.Install(inventoryPath,id,source.unit,spawn);

            pendingAnatomy[id]=Anatomy(id,art,width,height);
            sounds[id]=source.dieSounds;
            var notes=new List<string>{"этап 1: общее поведение, закопанные, удар корпусом"};
            if(super==5) notes.Add("светящийся: радиация вокруг и лечебная вспышка");
            return new CreatureEntry {sourceId=id,actorType=id,family=NpcCreatureBehaviours.Zombie,spawn=spawn,notes=notes.ToArray()};
        }
    }
}
