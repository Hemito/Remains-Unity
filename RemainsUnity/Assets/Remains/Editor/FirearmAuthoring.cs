using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // The original's weapons from the export in one pass (melee, tip 1: FirearmAuthoringMelee). Firearms and energy
    // weapons (AllData weapon tip 2/3), no per-weapon
    // hand authoring: every grade with its own item image becomes a working WeaponCatalog definition whose ID is the
    // formal item ID (weapon:<id>:grade:<n>), with
    //   numbers   Weapon.getCharParam/getPhisParam/getAmmoParam (grade elements over the base): damage, rapid → cooldown,
    //             ammo holder/reload/rashod, phis speed (px/frame → m/s), deviation (±deviation/2°), Bullet.liv 100
    //             frames, speed ×0.8–1.2 (Weapon.shoot), recoil scaled from the pistol's calibration by recoil/5;
    //   artwork   the appearance symbol: frame 1 at rest, the "shoot" label's frames as the shot, the "reload" label's
    //             frames as the reload, the "emit" socket as the muzzle; the projectile symbol as the trace (stretched
    //             as Bullet: native length × speed / 100) with impact frames, a beam (spring 2+) or a native flight loop (spring 0 + bulanim);
    //             the casing symbol when vis shell is set;
    //   sounds    snd shoot and reload through the combat sound table.
    // Kinds the generic projectile does not cover yet are listed as gaps: explosive shells (damexpl), several pellets
    // (kol), arcing shots (grav), flames, spin-up (prep). The hand-made pistol (p10mm) and laser pistol (lasp) keep
    // their grade 0. Generated assets live in "Original" folders and are replaced on every run.
    //   batch -executeMethod Remains.Editor.FirearmAuthoring.RunBatch
    public static partial class FirearmAuthoring
    {
        private const string WeaponFolder="Assets/Remains/Resources/Content/weapons/Original";
        private const string PrefabFolder="Assets/Remains/Prefabs/Weapons/Original";
        private const string ShotFolder="Assets/Remains/Resources/Presentation/Shots/Original";
        private const string CasingFolder="Assets/Remains/Prefabs/Weapons/ShotEffects/Original";
        private const string CombatAudioPath="Assets/Remains/Resources/Presentation/combat-audio.json";
        private const float PixelsPerMetre=50,FramesPerSecond=30,BulletLifeFrames=100,SpeedVariation=.2f,PistolRecoil=5;
        private static readonly Dictionary<string,int> handMade=new(StringComparer.Ordinal) {{"p10mm",0},{"lasp",0}};
        private static readonly HashSet<string> excluded=new(StringComparer.Ordinal) {"test"};

        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        // Reapply only the material rule to existing assets: leave prefab/clip/domain authoring untouched.
        public static void RegenerateSpriteMaterials()
        {
            int count=0;
            foreach(string path in Directory.GetFiles(PrefabFolder,"*.mat",SearchOption.TopDirectoryOnly).Select(path=>path.Replace('\\','/')))
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(material==null || material.shader==null || material.shader.name!="Remains/WorldLit")
                    throw new InvalidOperationException("Не подготовлен материал оружия WorldLit: "+path);
                material.mainTexture=null;EditorUtility.SetDirty(material);count++;
            }
            if(count==0) throw new InvalidOperationException("Не найдены материалы оружия: "+PrefabFolder);
            AssetDatabase.SaveAssets();
            Debug.Log($"Материалы оружия: восстановлено {count}; _MainTex задаёт SpriteRenderer, ссылки на PNG убраны.");
        }

        private sealed class Shot {public string resource;public bool beam,animatedFlight;public float speed,length;public readonly List<string> weapons=new();}

        public static void Run()=>GenerateCatalog(false);

        public static void ImportCrafted()
        {
            MineContentAuthoring.ImportCrafted();
            GenerateCatalog(true);
        }

        public static void ImportSlimeDrops()
        {
            GenerateCatalog(true,spellsOnly:true,singleSpell:"slime");
            GenerateCatalog(true,spellsOnly:true,singleSpell:"pinkslime");
        }
        public static void ImportPhoenix()=>GenerateCatalog(true,spellsOnly:true,singleSpell:"phoenix");
        public static void ImportSentinelRocket()=>GenerateCatalog(true,spellsOnly:true,singleSpell:"robomlau");
        public static void ImportCreatureSpells()=>GenerateCatalog(true,spellsOnly:true);
        public static void ImportThunderGuns()=>GenerateCatalog(true,thunderOnly:true);
        internal static void ImportWorkshopGun()=>GenerateCatalog(true,workshopOnly:true);
        public static void ImportUltraGuns()=>GenerateCatalog(true,ultraOnly:true);
        public static void ImportAntFire()=>GenerateCatalog(true,antOnly:true);
        public static void ImportRegionalRobots()=>GenerateCatalog(true,true);

        public static void ImportTrialEquipment()=>GenerateCatalog(true,trialOnly:true);

        private static readonly HashSet<string> ItemRanged=new(StringComparer.Ordinal) {"a_expl","aglau","bel","cflamer","glau","glau1","incin","mlau","gatl","gatp","minigun"};
        private static readonly HashSet<string> ItemMelee=new(StringComparer.Ordinal) {"autoaxe","bsaw","ripper","elsword","kosa","lsword","mspear","a_melee"};
        private static readonly string[] ExtraGrenades={"gasgr","impgr","exc4"};

        private static readonly HashSet<string> HornProjectiles=new(StringComparer.Ordinal) {"telebul","udar","blades","fireball","mbul","lightning","skybolt","mray","eclipse","a_magic"};

        public static void ImportMagicBatch()
        {
            try {GenerateCatalog(true,magicOnly:true);EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        public static void ImportItemsBatch()
        {
            try {MineContentAuthoring.ImportItems();GenerateCatalog(true,itemSprint:true);EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        private static void GenerateCatalog(bool craftedOnly,bool regionalRobots=false,bool trialOnly=false,bool itemSprint=false,bool magicOnly=false,bool antOnly=false,bool ultraOnly=false,bool spellsOnly=false,bool thunderOnly=false,string singleSpell=null,bool workshopOnly=false)
        {
            var catalog=JObject.Parse(File.ReadAllText(ContentPackage.Catalog));
            var resources=((JArray)catalog["resources"]).OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            var exported=ExportedContentCatalog.Load();
            var weapons=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(MineContentAuthoring.CatalogAsset)??throw new InvalidOperationException("Нет каталога оружия.");
            foreach(string folder in new[]{WeaponFolder,PrefabFolder,ShotFolder,CasingFolder}) EnsureFolder(folder);
            var serialized=new SerializedObject(weapons);var list=serialized.FindProperty("weapons");
            var shots=new Dictionary<string,Shot>(StringComparer.Ordinal);var casings=new Dictionary<string,CasingEffectProfile>(StringComparer.Ordinal);
            var audio=new List<JObject>();var generated=new List<string>();var gaps=new List<string>();var assets=new HashSet<string>(StringComparer.Ordinal);
            int melee=0;

            foreach(var row in ((JArray)catalog["definitions"]).OfType<JObject>().Where(r=>(string)r["category"]=="weapon").OrderBy(r=>(string)r["id"],StringComparer.Ordinal))
            {
                string wid=(string)row["id"];var root=XElement.Parse((string)row["rawXml"]);
                if(workshopOnly || antOnly || spellsOnly || ultraOnly || thunderOnly)break;
                if(magicOnly?!HornProjectiles.Contains(wid):itemSprint?!ItemRanged.Contains(wid):trialOnly?wid is not ("flamer" or "wquest1"):regionalRobots || craftedOnly && wid is not ("arson" or "bfg")) continue;
                if(excluded.Contains(wid) || ((string)root.Attribute("tip") is not ("2" or "3") &&
                    !(HornProjectiles.Contains(wid) && (string)root.Attribute("tip")=="5"))) continue;
                var graphics=((JArray)row["graphics"]).OfType<JObject>().ToArray();var sounds=((JArray)row["sounds"]).OfType<JObject>().ToArray();
                int grades=Math.Max(1,root.Elements("char").Count());
                for(int grade=0;grade<grades;grade++)
                {
                    if(handMade.TryGetValue(wid,out int kept) && kept==grade) continue;
                    string id=$"weapon:{wid}:grade:{grade}";
                    string reason=Generate(id,wid,grade,root,graphics,sounds,resources,exported,list,shots,casings,audio,assets);
                    if(reason==null) generated.Add(id);else gaps.Add($"{id}: {reason}");
                }
            }

            // Melee weapons (tip 1, WClub).
            foreach(var row in ((JArray)catalog["definitions"]).OfType<JObject>().Where(r=>(string)r["category"]=="weapon").OrderBy(r=>(string)r["id"],StringComparer.Ordinal))
            {
                string wid=(string)row["id"];var root=XElement.Parse((string)row["rawXml"]);
                if((itemSprint?!ItemMelee.Contains(wid):craftedOnly) || (string)root.Attribute("tip")!="1" || excluded.Contains(wid)) continue;
                var graphics=((JArray)row["graphics"]).OfType<JObject>().ToArray();var sounds=((JArray)row["sounds"]).OfType<JObject>().ToArray();
                int grades=Math.Max(1,root.Elements("char").Count());
                for(int grade=0;grade<grades;grade++)
                {
                    if(OriginalWeaponIds.HandMade(wid,grade)!=null) continue;
                    string id=$"weapon:{wid}:grade:{grade}";
                    string reason=Melee(id,wid,grade,root,graphics,sounds,exported,list,audio,assets);
                    if(reason==null) {generated.Add(id);melee++;}else gaps.Add($"{id}: {reason}");
                }
            }

            // Hand grenades with a plain blast (tip 4, FirearmAuthoringGrenades).
            var baseGrenade=weapons.AllAssets().Single(a=>a.Id=="grenade").CreateDefinition();int grenades=0;
            foreach(string wid in workshopOnly || singleSpell!=null?Array.Empty<string>():spellsOnly?new[]{"drongr","mercgr","roboplagr"}:itemSprint?ExtraGrenades:antOnly || ultraOnly || thunderOnly || regionalRobots || trialOnly || magicOnly?Array.Empty<string>():craftedOnly?CraftedGrenades:PlainGrenades.Concat(FireGrenades).Concat(CraftedGrenades).Concat(ExtraGrenades).Append("drongr").Append("mercgr").Append("roboplagr"))
            {
                var row=((JArray)catalog["definitions"]).OfType<JObject>().Single(r=>(string)r["category"]=="weapon" && (string)r["id"]==wid);
                string reason=Grenade(wid,XElement.Parse((string)row["rawXml"]),((JArray)row["graphics"]).OfType<JObject>().ToArray(),exported,baseGrenade,list,audio,assets);
                if(reason==null) {generated.Add("item:"+wid);grenades++;}else if(wid is "drongr" or "mercgr" or "roboplagr")throw new InvalidDataException(wid+": "+reason);else gaps.Add($"item:{wid}: {reason}");
            }

            // Turret guns: the gun art is the turrets' shared part "puha" (CatalogBuilder.Parts).
            string puha=((JArray)catalog["definitions"]).OfType<JObject>().Where(r=>(string)r["category"]=="unit")
                .SelectMany(r=>((JArray)r["graphics"]).OfType<JObject>()).FirstOrDefault(g=>(string)g["role"]=="part:puha")?["resource"]?.ToString();
            foreach(var row in ((JArray)catalog["definitions"]).OfType<JObject>().Where(r=>(string)r["category"]=="weapon").OrderBy(r=>(string)r["id"],StringComparer.Ordinal))
            {
                string wid=(string)row["id"];var root=XElement.Parse((string)row["rawXml"]);
                if(craftedOnly && (!workshopOnly || wid!="turret10") || (string)root.Attribute("tip")!="0" ||
                    !wid.StartsWith("turret",StringComparison.Ordinal) || wid!="turret10" && (string)root.Element("vis")?.Attribute("vweap")!="viswturret") continue;
                string id=$"weapon:{wid}:grade:0";
                string reason=puha==null?"нет части puha у турелей в выгрузке":TurretGun(wid,root,((JArray)row["graphics"]).OfType<JObject>().ToArray(),
                    ((JArray)row["sounds"]).OfType<JObject>().ToArray(),puha,resources,exported,list,shots,audio,assets);
                if(reason==null) generated.Add(id);else gaps.Add($"{id}: {reason}");
            }
            // Guns of creatures with a picture of their own (tip 0, CreatureGuns).
            if(!craftedOnly || regionalRobots || antOnly || spellsOnly || ultraOnly || thunderOnly) foreach(string wid in singleSpell!=null?new[]{singleSpell}:thunderOnly?ThunderGuns:spellsOnly?CreatureSpells:ultraOnly?UltraGuns:antOnly?new[]{"antfire","robofire"}:regionalRobots?RegionalGuns:CreatureGuns)
            {
                var row=((JArray)catalog["definitions"]).OfType<JObject>().Single(r=>(string)r["category"]=="weapon" && (string)r["id"]==wid);
                string id=$"weapon:{wid}:grade:0";
                string reason=CreatureGun(wid,XElement.Parse((string)row["rawXml"]),((JArray)row["graphics"]).OfType<JObject>().ToArray(),
                    ((JArray)row["sounds"]).OfType<JObject>().ToArray(),resources,exported,list,shots,audio,assets);
                if(reason==null) generated.Add(id);else gaps.Add($"{id}: {reason}");
            }

            // Shot artwork per projectile symbol, beam and trace speed (the trace length follows the speed, as Bullet).
            foreach(var shot in shots.Values)
            {
                string name=Safe(shot.resource)+(shot.beam?"-beam":"-"+Mathf.RoundToInt(shot.speed));
                string path=ShotFolder+"/"+name+".asset";assets.Add(path);
                var frames=Frames(exported,shot.resource);
                CatalogSpriteReference traceReference;
                if(shot.animatedFlight) traceReference=CatalogSpriteAuthoring.Reference(frames[0]);
                else
                {
                    var trace=Sprite.Create(frames[0].texture,frames[0].rect,new Vector2(.5f,.5f),frames[0].pixelsPerUnit,0,SpriteMeshType.FullRect);
                    try {traceReference=CatalogSpriteAuthoring.Reference(trace);}
                    finally {UnityEngine.Object.DestroyImmediate(trace);}
                }
                var artwork=AssetDatabase.LoadAssetAtPath<ShotArtwork>(path);bool created=artwork==null;
                if(created) artwork=ScriptableObject.CreateInstance<ShotArtwork>();
                artwork.weapons=craftedOnly && !created?artwork.weapons.Union(shot.weapons).ToArray():shot.weapons.ToArray();artwork.beam=shot.beam;artwork.animatedFlight=shot.animatedFlight;
                artwork.speed=shot.speed;artwork.length=shot.length;artwork.lifetime=4f/FramesPerSecond;artwork.impactFramesPerSecond=FramesPerSecond;
                artwork.ConfigureReferences(traceReference,
                    (shot.beam?Array.Empty<Sprite>():frames.Skip(1).ToArray()).Select(CatalogSpriteAuthoring.Reference).ToArray());
                artwork.Validate();
                if(created) AssetDatabase.CreateAsset(artwork,path);else EditorUtility.SetDirty(artwork);
            }
            // Generated assets of weapons that are no longer generated are removed (the folders belong to this tool).
            if(!craftedOnly) foreach(string folder in new[]{WeaponFolder,PrefabFolder,ShotFolder,CasingFolder})
                foreach(string guid in AssetDatabase.FindAssets("",new[]{folder}))
                {
                    string path=AssetDatabase.GUIDToAssetPath(guid);
                    if(!AssetDatabase.IsValidFolder(path) && !assets.Contains(path)) AssetDatabase.DeleteAsset(path);
                }
            for(int i=list.arraySize-1;i>=0;i--) if(list.GetArrayElementAtIndex(i).objectReferenceValue==null) list.DeleteArrayElementAtIndex(i);
            serialized.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(weapons);
            AssetDatabase.SaveAssets();
            var effects=new List<string>();
            if(!workshopOnly && !antOnly && !spellsOnly && !thunderOnly && !ultraOnly && !regionalRobots && !trialOnly && !itemSprint && !magicOnly)effects.AddRange(new[]{"cryomine","balemine","bfg-blast"});
            if(magicOnly || spellsOnly || thunderOnly)
                effects.AddRange(weapons.AllAssets().Where(a=>generated.Contains(a.Id))
                    .Select(a=>a.CreateDefinition().impactBlast).Where(id=>!string.IsNullOrEmpty(id)).Distinct());
            if(itemSprint || !craftedOnly)
            {
                effects.AddRange(MineContentAuthoring.ExtraMines);
                effects.AddRange(weapons.AllAssets().Select(a=>a.CreateDefinition().impactBlast)
                    .Where(id=>id!=null && id.StartsWith("impact-",StringComparison.Ordinal)).Distinct());
            }
            foreach(string effect in effects)
            {
                string clip=effect switch {
                    "impact-fireball-0" or "impact-fireball-1"=>AudioClipSource.ExportedPrefix+"sound:60",
                    "impact-zombiacid-0"=>AudioClipSource.ExportedPrefix+"sound:106",
                    "impact-zombivenom-0" or "impact-zombipink-0" or "impact-robogas-0"=>AudioClipSource.ExportedPrefix+"sound:56",
                    _=>"grenade-explosion"};
                audio.Add(new JObject {["weapon"]=effect,["clip"]=clip,["kind"]="explosion",["minGain"]=1,["maxGain"]=1});
            }
            WriteAudio(audio,craftedOnly);
            if(craftedOnly && gaps.Count>0) throw new InvalidDataException(string.Join(", ",gaps));
            foreach(string gap in gaps) Debug.Log("Оружие не подключено: "+gap);
            Debug.Log($"Оружие оригинала: подключено {generated.Count} определений ({generated.Select(g=>g.Split(':')[1]).Distinct().Count()} моделей, ближнего боя {melee}, гранат {grenades}), "+
                $"не подключено {gaps.Count}; графика выстрелов {shots.Count}, гильз {casings.Count}.");
        }

        private static string Generate(string id,string wid,int grade,XElement root,JObject[] graphics,JObject[] sounds,Dictionary<string,JObject> resources,
            ExportedContentCatalog exported,SerializedProperty list,Dictionary<string,Shot> shots,Dictionary<string,CasingEffectProfile> casings,List<JObject> audio,HashSet<string> assets)
        {
            XElement Merged(string name)=>FirearmAuthoring.Merged(root,name,grade);
            var character=Merged("char");var phis=Merged("phis");var vis=Merged("vis");var ammoNode=Merged("ammo");var snd=Merged("snd");
            if(!ItemRanged.Contains(wid) && wid is not ("bfg" or "eclipse" or "fireball") && Num(character,"damexpl",0)>0) return "взрывающийся снаряд (damexpl)";
            if(!ItemRanged.Contains(wid) && phis.Attribute("grav")!=null) return "навесной снаряд (grav)";
            if(!ItemRanged.Contains(wid) && wid is not ("arson" or "flamer") && phis.Attribute("flame")!=null) return "огнемёт (flame)";
            if(!ItemRanged.Contains(wid) && wid is not ("bfg" or "mray") && character.Attribute("prep")!=null) return "раскрутка перед стрельбой (prep)";
            bool magic=(string)root.Attribute("tip")=="5";
            string ammo=((string)root.Element("a"))?.Trim();
            if(!magic && (string.IsNullOrEmpty(ammo) || ammoNode.Attribute("holder")==null || ammoNode.Attribute("reload")==null)) return "нет патронов или магазина (a, ammo holder/reload)";
            bool suitMagazine=!magic && (string)root.Attribute("alicorn")=="1" && ammo=="not";
            if(!magic && !suitMagazine && !exported.TryItem("item:"+ammo,out _)) return "патрон "+ammo+" не импортирован";
            string Binding(JObject[] bindings,string role)=>bindings.FirstOrDefault(b=>(string)b["role"]==role)?["resource"]?.ToString();
            string appearance=Binding(graphics,"appearance-grade-"+grade),projectile=Binding(graphics,"projectile-grade-"+grade)??Binding(graphics,"projectile-grade-0");
            // Horn spells derive their inventory frame from the casting clip, including those with no loot drawing.
            if(appearance==null || !magic && Binding(graphics,"item-image-grade-"+grade)==null && wid!="wquest1") return "нет вида или изображения предмета этого грейда";
            if(projectile==null) return "нет вида снаряда";
            if(!exported.TryItem(id,out _)) return "предмет не импортирован";
            string casingResource=vis.Attribute("shell")!=null?Binding(graphics,"casing-grade-"+grade)??Binding(graphics,"casing-grade-0"):null;
            Sprite[] frames,projectileFrames,casingFrames=null;
            try {frames=Frames(exported,appearance);projectileFrames=Frames(exported,projectile);if(casingResource!=null) casingFrames=Frames(exported,casingResource);}
            catch(InvalidDataException error) {return error.Message;}
            var source=resources[appearance];
            var emit=((JArray)source["weaponSockets"]??new JArray()).OfType<JObject>().FirstOrDefault(s=>(int)s["frame"]==1 && (string)s["name"]=="emit");
            if(!magic && emit==null) return "нет точки вылета (emit) у вида "+appearance;
            string shootSound=Binding(sounds,wid is "arson" or "flamer" or "cflamer" or "gatl" or "gatp" or "minigun" or "mray"?"prep":"shoot"),reloadSound=Binding(sounds,"reload");
            if(shootSound==null) return "нет звука выстрела";

            float speed=Num(phis,"speed")*FramesPerSecond/PixelsPerMetre,lifetime=BulletLifeFrames/FramesPerSecond;
            float recoil=Num(phis,"recoil",0)/PistolRecoil;
            var definition=new WeaponDefinition
            {
                id=id,damageType=DamageTypes.FromOriginal((int)Num(character,"tipdam",0)),damage=Num(character,"damage",0),cooldown=Num(character,"rapid")/FramesPerSecond,
                unlimitedReserve=suitMagazine,ammo=magic || suitMagazine || Num(ammoNode,"recharg",0)>0?null:"item:"+ammo,
                manaCost=magic?Num(ammoNode,"magic")/10f:0,manaHealthCost=magic?Num(ammoNode,"mana"):0,
                rechargeSeconds=Num(ammoNode,"recharg",0)/FramesPerSecond,
                magazineSize=magic?0:(int)Num(ammoNode,"holder"),ammoPerShot=magic?0:(int)Num(ammoNode,"rashod",1),reloadSeconds=magic?0:Mathf.Max(1,Num(ammoNode,"reload"))/FramesPerSecond,   // reload 0 (buckshot): one frame, the shortest the rules allow
                projectileSpeed=speed,projectileSpeedVariation=phis.Attribute("volna")!=null?0:SpeedVariation,projectileLifetime=lifetime,range=speed*lifetime,
                shotSpreadHalfAngleDegrees=Mathf.Min(90,Num(phis,"deviation",0)*.5f),
                recoil=recoil>0?Scaled(WeaponRecoilProfile.PistolCalibration(),recoil):WeaponRecoilProfile.Disabled(),
                holdingArea=new HoldingArea(),stopAtFirstActor=true,stopAtTerrain=true,pellets=(int)Num(character,"kol",1)
            };
            // Bullet hits a tile directly only when it has no explosion radius.
            if(magic && Num(character,"expl",0)==0)definition.wallBlockDamage=Num(character,"destroy");
            if(wid is "arson" or "flamer" or "cflamer" or "incin") definition.igniteChance=Num(Merged("dop"),"ch");
            definition.preparationSeconds=Num(character,"prep",0)/FramesPerSecond;
            definition.continuousPreparation=wid is "minigun" or "mray";
            if(wid=="mlau") definition.flightAcceleration=Num(phis,"accel")*FramesPerSecond*FramesPerSecond/PixelsPerMetre;
            definition.flightGravity=Num(phis,"grav",0)*FramesPerSecond*FramesPerSecond/PixelsPerMetre;
            if(Num(character,"damexpl",0)>0)
            {
                definition.impactBlast=wid=="bfg"?"bfg-blast":"impact-"+Safe(wid)+"-"+grade;
                var extra=Merged("dop");
                bool burns=magic && (string)extra.Attribute("effect")=="igni";
                MineContentAuthoring.Store(new WeaponDefinition {id=definition.impactBlast,explosive=true,
                    directedBlast=magic && Num(character,"expltip",1)==1,
                    blastKnockback=magic?Num(character,"knock",0):0,
                    igniteChance=burns?Num(extra,"ch"):0,blastBurnDamage=burns?Num(extra,"damage"):0,
                    damageType=definition.damageType,damage=Num(character,"damexpl"),range=Num(character,"expl")/PixelsPerMetre,
                    wallBlockDamage=Num(character,"destroy"),
                    cooldown=1,holdingArea=new HoldingArea()},list);
            }
            if((definition.damage<=0 && string.IsNullOrEmpty(definition.impactBlast)) || definition.cooldown<=0 || (magic?!definition.CastFromHorn:definition.magazineSize<=0) || speed<=0) return "нет урона, темпа, магазина или скорости снаряда";

            // Presentation: prefab with the rest frame and the muzzle at the emit socket (source px, y down).
            string file=Safe(wid)+"-"+grade;
            var rest=frames[0];
            var view=magic?Prefab(id,file,rest,null,0,assets,true):Prefab(id,file,rest,(float)emit["x"],(float)emit["y"],assets);
            if(!view.ReadRig().HasMuzzle) return "точка вылета позади рукояти";

            // The appearance's labels: a clip runs from its label to the next one (or the last frame).
            var labels=((JObject)source["labels"]??new JObject()).Properties().ToDictionary(p=>p.Name,p=>(int)p.Value,StringComparer.Ordinal);
            int count=(int)source["frameCount"];
            Sprite[] Range(string label)
            {
                if(!labels.TryGetValue(label,out int first)) return null;
                int next=labels.Values.Where(v=>v>first).DefaultIfEmpty(count+1).Min();
                return frames.Skip(first-1).Take(next-first).ToArray();
            }
            WeaponShotClip shotClip=null;WeaponReloadClip reloadClip=null;
            Rect iconUv=default;
            if(Range("shoot") is {Length:>0} shotFrames)
            {
                string path=PrefabFolder+"/"+file+"-shot.asset";assets.Add(path);
                shotClip=AssetDatabase.LoadAssetAtPath<WeaponShotClip>(path);bool created=shotClip==null;
                if(created) shotClip=ScriptableObject.CreateInstance<WeaponShotClip>();
                shotClip.ConfigureDeferred(FramesPerSecond,FramePaths(exported,appearance,shotFrames,frames),rest.pixelsPerUnit);
                if(definition.CastFromHorn)iconUv=SpellIconUv(shotFrames[0]);
                if(created) AssetDatabase.CreateAsset(shotClip,path);else EditorUtility.SetDirty(shotClip);
            }
            if(!magic && definition.rechargeSeconds<=0 && Range("reload") is {Length:>0} reloadFrames)
            {
                string path=PrefabFolder+"/"+file+"-reload.asset";assets.Add(path);
                reloadClip=AssetDatabase.LoadAssetAtPath<WeaponReloadClip>(path);bool created=reloadClip==null;
                if(created) reloadClip=ScriptableObject.CreateInstance<WeaponReloadClip>();
                reloadClip.ConfigureDeferred(FramePaths(exported,appearance,reloadFrames,frames),rest.pixelsPerUnit);
                if(created) AssetDatabase.CreateAsset(reloadClip,path);else EditorUtility.SetDirty(reloadClip);
            }
            CasingEffectProfile casing=null;
            if(casingResource!=null)
            {
                if(!casings.TryGetValue(casingResource,out casing))
                {
                    string path=CasingFolder+"/"+Safe(casingResource)+".asset";
                    casing=AssetDatabase.LoadAssetAtPath<CasingEffectProfile>(path);bool created=casing==null;
                    if(created) casing=ScriptableObject.CreateInstance<CasingEffectProfile>();
                    casing.Configure(casingFrames[0],Vector2.zero);
                    casing.ConfigureReference(CatalogSpriteAuthoring.Reference(casingFrames[0]));
                    if(created) AssetDatabase.CreateAsset(casing,path);else EditorUtility.SetDirty(casing);
                    casings.Add(casingResource,casing);
                }
                assets.Add(AssetDatabase.GetAssetPath(casing));
            }

            RegisterShot(shots,id,projectile,projectileFrames[0],vis,phis,speed);

            string assetPath=WeaponFolder+"/"+file+".asset";assets.Add(assetPath);
            var asset=AssetDatabase.LoadAssetAtPath<WeaponAsset>(assetPath);bool fresh=asset==null;
            if(fresh) asset=ScriptableObject.CreateInstance<WeaponAsset>();
            asset.SetDefinition(definition);asset.SetPresentation(view);asset.SetShotAnimation(shotClip,iconUv);asset.SetReloadAnimation(reloadClip);asset.SetCasingProfile(casing);
            if(fresh) AssetDatabase.CreateAsset(asset,assetPath);else EditorUtility.SetDirty(asset);
            shotClip?.ValidateAgainst(rest);reloadClip?.ValidateAgainst(rest);
            bool listed=false;
            for(int i=0;i<list.arraySize;i++) listed|=list.GetArrayElementAtIndex(i).objectReferenceValue==asset;
            if(!listed) {list.arraySize++;list.GetArrayElementAtIndex(list.arraySize-1).objectReferenceValue=asset;}

            audio.Add(new JObject {["weapon"]=id,["clip"]=AudioClipSource.ExportedPrefix+shootSound,["kind"]="shot",["minGain"]=1,["maxGain"]=1});
            if(reloadSound!=null) audio.Add(new JObject {["weapon"]=id,["clip"]=AudioClipSource.ExportedPrefix+reloadSound,["kind"]="reload",["minGain"]=1,["maxGain"]=1});
            return null;
        }

        // Weapon.getXmlParam: each element of the grade over the base one.
        private static XElement Merged(XElement root,string name,int grade)
        {
            var all=root.Elements(name).ToArray();if(all.Length==0) return new XElement(name);
            var merged=new XElement(all[0]);
            if(grade>0 && grade<all.Length) foreach(var attribute in all[grade].Attributes()) merged.SetAttributeValue(attribute.Name,attribute.Value);
            return merged;
        }
        // A weapon prefab: the rest frame and the muzzle at the emit socket (source px from the registration, y down);
        // a melee weapon has no muzzle.
        private static WeaponView Prefab(string id,string file,Sprite rest,float? emitX,float emitY,HashSet<string> assets,bool rootEmitter=false)
        {
            string materialPath=PrefabFolder+"/"+file+".mat",prefabPath=PrefabFolder+"/"+file+".prefab";assets.Add(materialPath);assets.Add(prefabPath);
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null) {material=WorldArtworkMaterial.CreateForSpriteRenderer();AssetDatabase.CreateAsset(material,materialPath);}
            else {material.mainTexture=null;EditorUtility.SetDirty(material);}
            var node=new GameObject(id);
            try
            {
                var renderer=node.AddComponent<SpriteRenderer>();renderer.sprite=rest;renderer.sharedMaterial=material;renderer.sortingOrder=100;
                Transform muzzle=rootEmitter?node.transform:null;
                if(emitX.HasValue)
                {
                    muzzle=new GameObject("Дуло").transform;muzzle.SetParent(node.transform,false);
                    muzzle.localPosition=new Vector3(emitX.Value/PixelsPerMetre,-emitY/PixelsPerMetre,0);
                }
                var component=node.AddComponent<WeaponView>();component.Configure(id,renderer,muzzle);
                component.ConfigureRest(CatalogSpriteAuthoring.Reference(rest));
                return PrefabUtility.SaveAsPrefabAsset(node,prefabPath).GetComponent<WeaponView>();
            }
            finally {UnityEngine.Object.DestroyImmediate(node);}
        }

        // Turret guns (UnitTurret: new Weapon(this, "turret" + tr), tip 0, vweap viswturret — an invisible clip that
        // marks only the emit point): no ammunition; the gun drawn is frame tr of the turrets' part "puha", turned by the
        // turret to its aim. Numbers as the firearms'.
        private static void RegisterShot(Dictionary<string,Shot> shots,string id,string projectile,Sprite first,XElement vis,XElement phis,float speed)
        {
            float spring=Num(vis,"spring",1);
            bool beam=spring>=2,animatedFlight=spring==0 && Num(vis,"bulanim",0)>0;
            float length=first.rect.width/first.pixelsPerUnit*(animatedFlight?1:Num(phis,"speed")/100);
            string key=projectile+"|"+beam+"|"+(beam?0:Mathf.RoundToInt(speed));
            if(!shots.TryGetValue(key,out var shot))
                shots.Add(key,shot=new Shot {resource=projectile,beam=beam,animatedFlight=animatedFlight,speed=speed,length=length});
            else if(shot.animatedFlight!=animatedFlight)
                throw new InvalidDataException($"Разные режимы анимации для одного ресурса {key}, оружие {id}.");
            shot.weapons.Add(id);
        }

        private static string TurretGun(string wid,XElement root,JObject[] graphics,JObject[] sounds,string puha,Dictionary<string,JObject> resources,
            ExportedContentCatalog exported,SerializedProperty list,Dictionary<string,Shot> shots,List<JObject> audio,HashSet<string> assets)
        {
            if(!int.TryParse(wid.Substring("turret".Length),out int tr) || tr<1) return "не номер оружия турели";
            var ammoNode=root.Element("ammo");
            if(ammoNode?.Attribute("holder")==null || ammoNode.Attribute("reload")==null) return "нет магазина (ammo holder/reload)";
            Sprite[] guns;
            try {guns=Frames(exported,puha);}
            catch(InvalidDataException error) {return error.Message;}
            if(tr>guns.Length) return $"у части puha нет кадра {tr}";
            return Gun(wid,root,graphics,sounds,guns[tr-1],resources,exported,list,shots,audio,assets);
        }

        // Guns that creatures hold with a picture of their own (vweap: the drawn gun with its emit point): UnitSpriteBot's
        // new Weapon(this, "robolaser"), the robobrain's robolaser or robospark (getXmlWeapon). Tip 0, no ammunition: it fires at its rapid for as long as its holder lives.
        private static readonly string[] RegionalGuns={"robogatl","robominigun","roboplasma","roboplasma2","robolaser2","robospark2","robonova","robosparkl","roboplam"};
        private static readonly string[] CreatureSpells={"phoenix","alilight","alilight2","aliblade","alipsy","alipsy2","alimray","necrbullet","zombinecro","zombiacid","zombivenom","zombipink","bloat","pinkbloat","slime","pinkslime","dronmlau","dronlaser","dronplasma","dronpspark","robomlau","robomlau2","robogas"};
        private static readonly string[] ThunderGuns={"ttweap1","ttweap2","ttweap3","ttweap4","ttweap5","ttweap6"};
        private static readonly string[] UltraGuns={"robogatp","robogatp2"};
        internal static readonly string[] CreatureGuns=new[]{"robolaser","robospark","antfire","robofire"}.Concat(RegionalGuns).Concat(UltraGuns).Concat(ThunderGuns).Concat(CreatureSpells).ToArray();
        private static string CreatureGun(string wid,XElement root,JObject[] graphics,JObject[] sounds,Dictionary<string,JObject> resources,
            ExportedContentCatalog exported,SerializedProperty list,Dictionary<string,Shot> shots,List<JObject> audio,HashSet<string> assets)
        {
            if((string)root.Attribute("tip")!="0" || root.Element("ammo")!=null && !ThunderGuns.Contains(wid) && wid is not ("robofire" or "phoenix" or "dronlaser" or "dronplasma" or "dronpspark")) return "ожидалось оружие существа без патронов (tip 0, нет ammo)";
            if(wid is "antfire" or "robofire" || CreatureSpells.Contains(wid))return Gun(wid,root,graphics,sounds,null,resources,exported,list,shots,audio,assets);
            string picture=Binding(graphics,"appearance-grade-0");
            if(picture==null) return "нет вида оружия (vweap)";
            Sprite[] frames;
            try {frames=Frames(exported,picture);}
            catch(InvalidDataException error) {return error.Message;}
            return Gun(wid,root,graphics,sounds,frames[0],resources,exported,list,shots,audio,assets);
        }
        private static string Binding(JObject[] bindings,string role)=>bindings.FirstOrDefault(b=>(string)b["role"]==role)?["resource"]?.ToString();

        // A creature's gun (turret or creature gun): numbers as the firearms', the given picture with the emit point of the
        // vweap symbol; a magazine with an endless supply when AllData gives ammo, else no magazine at all.
        private static string Gun(string wid,XElement root,JObject[] graphics,JObject[] sounds,Sprite picture,Dictionary<string,JObject> resources,
            ExportedContentCatalog exported,SerializedProperty list,Dictionary<string,Shot> shots,List<JObject> audio,HashSet<string> assets)
        {
            var character=root.Element("char");var phis=root.Element("phis");var vis=root.Element("vis");
            if(character==null || phis==null || vis==null) return "нет char, phis или vis";
            bool gas=wid is "zombiacid" or "zombivenom" or "zombipink" or "robogas";
            bool battery=ThunderGuns.Contains(wid);
            float pixels=PixelsPerMetre;
            bool rocket=wid is "dronmlau" or "robomlau" or "robomlau2" or "robogas" or "ttweap4" or "ttweap5";
            bool drop=wid is "slime" or "pinkslime";
            if(!gas && !rocket && Num(character,"damexpl",0)>0 || Num(character,"kol",1)!=(wid is "ttweap2" or "zombinecro"?5:1) || !drop && phis.Attribute("grav")!=null) return "взрыв, дробь или навесной снаряд";
            bool breath=wid is "antfire" or "robofire",spell=CreatureSpells.Contains(wid);
            bool innate=breath || spell;
            // UnitBossAlicorn alipsy2 has an empty snd tag. Weapon.getSndParam ignores dop@shoot.
            bool silent=(drop || gas || wid is "alipsy2" or "bloat" or "pinkbloat") && root.Element("snd")?.Attribute("shoot")==null;
            string marker=Binding(graphics,"appearance-grade-0"),projectile=Binding(graphics,"projectile-grade-0"),shoot=Binding(sounds,breath || wid=="phoenix" || wid=="dronlaser" || wid=="alimray" || wid=="robominigun" || UltraGuns.Contains(wid)?"prep":"shoot");
            // UnitTurret.setWeaponPos and Weapon.getBulXY fire turret10 from the swivel. It has no vweap.
            bool pivotShot=wid=="turret10" && marker==null;
            if(!innate && !pivotShot && marker==null || projectile==null || !silent && shoot==null) return "нет маркера дула (vweap), снаряда или звука";
            var emit=innate || pivotShot?null:((JArray)resources[marker]["weaponSockets"]??new JArray()).OfType<JObject>().FirstOrDefault(s=>(int)s["frame"]==1 && (string)s["name"]=="emit");
            if(!innate && !pivotShot && emit==null) return "нет точки вылета у "+marker;
            Sprite[] projectileFrames;
            try {projectileFrames=Frames(exported,projectile);}
            catch(InvalidDataException error) {return error.Message;}
            var ammoNode=root.Element("ammo");
            string id=$"weapon:{wid}:grade:0";
            float speed=Num(phis,"speed")*FramesPerSecond/pixels,lifetime=BulletLifeFrames/FramesPerSecond;
            var definition=new WeaponDefinition
            {
                id=id,damageType=DamageTypes.FromOriginal((int)Num(character,"tipdam",0)),damage=Num(character,"damage"),cooldown=Num(character,"rapid")/FramesPerSecond,
                pellets=battery || wid=="zombinecro"?(int)Num(character,"kol",1):0,
                projectileSpeed=speed,projectileSpeedVariation=drop || wid=="ttweap2"?0:SpeedVariation,projectileLifetime=lifetime,range=speed*lifetime,
                shotSpreadHalfAngleDegrees=Mathf.Min(90,Num(phis,"deviation",0)*.5f),recoil=WeaponRecoilProfile.Disabled(),
                holdingArea=new HoldingArea(),stopAtFirstActor=true,stopAtTerrain=true
            };
            // UnitTurret: currentWeapon.hold = holder; it reloads (ammo reload) from an endless supply.
            if(ammoNode!=null)
            {definition.magazineSize=(int)Num(ammoNode,"holder");definition.ammoPerShot=1;definition.reloadSeconds=Mathf.Max(1,Num(ammoNode,"reload"))/FramesPerSecond;definition.unlimitedReserve=true;}
            if(wid is "pinkbloat" or "turret10")definition.wallBlockDamage=Num(character,"destroy");
            if(UltraGuns.Contains(wid))
            {
                definition.magazineSize=(int)Num(character,"holder");definition.ammoPerShot=1;
                definition.reloadSeconds=Num(character,"reload")/FramesPerSecond;definition.unlimitedReserve=true;
                definition.wallBlockDamage=Num(character,"destroy");
            }
            if(breath)
            {
                definition.igniteChance=Num(root.Element("dop"),"ch");
                definition.wallBlockDamage=Num(character,"destroy");
            }
            if(spell)definition.wallBlockDamage=Num(character,"destroy");
            if(drop)definition.flightGravity=Num(phis,"grav")*FramesPerSecond*FramesPerSecond/pixels;
            if(wid=="phoenix")
            {
                if(Num(phis,"flame")!=2 || Num(character,"pier")!=5)
                    throw new InvalidDataException("Изменены пламя или пробивание жар-феникса.");
                definition.preparationSeconds=Num(character,"prep")/FramesPerSecond;
                definition.projectileLifetime=20/FramesPerSecond;
                definition.range=definition.projectileLifetime*definition.projectileSpeed;
            }
            if(rocket || battery)definition.flightAcceleration=Num(phis,"accel",battery?0:(float?)null)*FramesPerSecond*FramesPerSecond/pixels;
            if(gas || rocket)
            {
                bool acid=wid=="zombiacid";
                if(gas && (Num(character,"explkol")!=12 || Num(character,"expltip")!=(acid?3:2)))
                    throw new InvalidDataException("Изменился профиль облака "+wid);
                definition.impactBlast="impact-"+wid+"-0";
                MineContentAuthoring.Store(new WeaponDefinition {id=definition.impactBlast,explosive=true,
                    damageType=definition.damageType,damage=Num(character,"damexpl"),range=Num(character,"expl")/pixels,
                    wallBlockDamage=Num(character,"destroy",battery?0:(float?)null),cooldown=1,holdingArea=new HoldingArea()},list);
            }
            var view=innate || pivotShot?Prefab(id,Safe(wid),pivotShot?picture:projectileFrames[0],null,0,assets,true):Prefab(id,Safe(wid),picture,(float)emit["x"]*PixelsPerMetre/pixels,(float)emit["y"]*PixelsPerMetre/pixels,assets);
            RegisterShot(shots,id,projectile,projectileFrames[0],vis,phis,speed);
            string assetPath=WeaponFolder+"/"+Safe(wid)+".asset";assets.Add(assetPath);
            var asset=AssetDatabase.LoadAssetAtPath<WeaponAsset>(assetPath);bool fresh=asset==null;
            if(fresh) asset=ScriptableObject.CreateInstance<WeaponAsset>();
            asset.SetDefinition(definition);asset.SetPresentation(view);asset.SetShotAnimation(null);asset.SetReloadAnimation(null);asset.SetCasingProfile(null);
            if(fresh) AssetDatabase.CreateAsset(asset,assetPath);else EditorUtility.SetDirty(asset);
            bool listed=false;
            for(int i=0;i<list.arraySize;i++) listed|=list.GetArrayElementAtIndex(i).objectReferenceValue==asset;
            if(!listed) {list.arraySize++;list.GetArrayElementAtIndex(list.arraySize-1).objectReferenceValue=asset;}
            if(!silent)audio.Add(new JObject {["weapon"]=id,["clip"]=AudioClipSource.ExportedPrefix+shoot,["kind"]="shot",["minGain"]=1,["maxGain"]=1});
            if(UltraGuns.Contains(wid))
            {
                string reload=Binding(sounds,"reload");
                if(string.IsNullOrEmpty(reload))throw new InvalidDataException("Нет звука перезарядки "+wid);
                audio.Add(new JObject {["weapon"]=id,["clip"]=AudioClipSource.ExportedPrefix+reload,["kind"]="reload",["minGain"]=1,["maxGain"]=1});
            }
            return null;
        }

        private static WeaponRecoilProfile Scaled(WeaponRecoilProfile profile,float factor)
        {
            factor=Mathf.Clamp(factor,.1f,3);
            profile.horizontalPeak*=factor;profile.anglePeakDegrees*=factor;profile.maxHorizontal*=factor;profile.maxAngleDegrees*=factor;
            return profile;
        }
        // The exported frames of a symbol in order, as the imported sprites (pivot = the symbol's registration point).
        private static Sprite[] Frames(ExportedContentCatalog exported,string resource)
        {
            var frames=exported.Resource(resource).frames?.OrderBy(f=>f.frame).ToArray()??Array.Empty<ExportedFrame>();
            var sprites=frames.Select(exported.FrameSprite).ToArray();
            if(sprites.Length==0 || sprites.Any(s=>s==null)) throw new InvalidDataException($"Нет импортированных кадров символа {resource}.");
            return sprites;
        }
        // The runtime vector renderer rasterizes the same canvas at the player's zoom.
        internal static Rect SpellIconUv(Sprite frame)
        {
            var bounds=SpriteOpaqueBoundsBaker.Read(frame);
            var min=frame.pivot+bounds.min*frame.pixelsPerUnit;
            var max=frame.pivot+bounds.max*frame.pixelsPerUnit;
            var size=frame.rect.size;
            return Rect.MinMaxRect(Mathf.Round(min.x)/size.x,Mathf.Round(min.y)/size.y,
                Mathf.Round(max.x)/size.x,Mathf.Round(max.y)/size.y);
        }

        // The Resources paths of a symbol's frames (the deferred clips name them, not reference them).
        private static string[] FramePaths(ExportedContentCatalog exported,string resource,Sprite[] wanted,Sprite[] all)
        {
            var frames=exported.Resource(resource).frames.OrderBy(f=>f.frame).ToArray();
            return wanted.Select(sprite=>frames[Array.IndexOf(all,sprite)].spriteResource).ToArray();
        }
        private static void WriteAudio(List<JObject> generated,bool partialUpdate)
        {
            var json=JObject.Parse(File.ReadAllText(CombatAudioPath));var entries=(JArray)json["entries"];
            // Earlier generated entries are replaced as a whole (weapon IDs of the export, and the grenades' item IDs).
            var ids=generated.Select(e=>(string)e["weapon"]).ToHashSet(StringComparer.Ordinal);
            var kept=entries.OfType<JObject>().Where(e=>(partialUpdate || !((string)e["weapon"]).StartsWith("weapon:",StringComparison.Ordinal)) && !ids.Contains((string)e["weapon"])).ToList();
            var lines=kept.Concat(generated).Select(e=>"    "+e.ToString(Newtonsoft.Json.Formatting.None));
            string output="{\n  \"entries\": [\n"+string.Join(",\n",lines)+"\n  ]\n}\n";
            GameplayAudio.ValidateCatalog(output);
            File.WriteAllText(CombatAudioPath,output);
            AssetDatabase.ImportAsset(CombatAudioPath,ImportAssetOptions.ForceUpdate);
        }
        private static string Safe(string value)=>new string(value.Select(c=>char.IsLetterOrDigit(c) || c=='-' || c=='_'?c:'-').ToArray());
        private static float Num(XElement element,string name,float? fallback=null)
        {
            string value=(string)element?.Attribute(name);
            if(value!=null) return float.Parse(value,CultureInfo.InvariantCulture);
            return fallback??throw new InvalidDataException($"Нет атрибута {name} в {element?.Name}.");
        }
        private static void EnsureFolder(string path)
        {
            string[] parts=path.Split('/');string current=parts[0];
            for(int i=1;i<parts.Length;i++) {string next=current+"/"+parts[i];if(!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current,parts[i]);current=next;}
        }
    }
}
