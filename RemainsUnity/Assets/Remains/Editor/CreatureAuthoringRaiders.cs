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
    // Raiders (UnitRaider) in the creature pass: the template object "raider" becomes raider1–9 by the room's danger
    // (Location.randomCid) and each variant's weapon by its list (Unit.getXmlWeapon). One actor type per variant and
    // weapon (as the turrets per gun): the raster sheet sprRaiderN with the walk (trot), run, jump, dying and ladder rows,
    // the weapon held at the original's attachment table of the sheet's sex (BlitAnim wPosRaider1 male 130 px cells,
    // wPosRaider2 female 120 px), RaiderBrain settings from AllData (raider + raiderN), the weapon with a full magazine.
    // The attack way is UnitRaider's attackerType: a melee weapon in the teeth (comb krep 1) only adds to the body hit, a
    // levitated one (krep 0) is swung, a firearm in the teeth shoots; every raider has the body hit (attKorp: comb damage,
    // plus half of a melee weapon's, of the weapon's damage type then). A variant is a gap when one of its weapons is
    // missing or its attack is not implemented (a levitated firearm, thrown weapons).
    public static partial class CreatureAuthoring
    {
        public const string RaiderClass="UnitRaider";
        private const int RaiderVariantCount=9;   // UnitRaider.kolTrs
        private const float MedkitChance=.3f;
        // Grenades of an ordinary raider (user 2026-11-01): sometimes one, rarely two, very rarely three — 20%, 5%, 1%.
        private static readonly float[] GrenadeChances={.2f,.25f,.2f};
        private const string BlitAnim="../../.reference/original/dlc-ui/scripts/fe/serv/BlitAnim.as";
        // The authored airborne frame curve of the raider sheets (RAIDER_SPEC 2026-10-04: +7.2 m/s → 0, 0 → 7, −7.2 → 15).
        private static readonly MotionFramePoint[] RaiderJumpFrames={new() {velocity=-7.2f,frame=15},new() {velocity=0,frame=7},new() {velocity=7.2f,frame=0}};

        private static CreatureObjectRule Raiders(CreatureSources.TemplateObject template,JObject[] rows,Dictionary<string,JObject> resources,string package,
            HashSet<string> owned,List<CreatureEntry> entries)
        {
            var weapons=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(MineContentAuthoring.CatalogAsset).AllAssets()
                .Select(a=>a.CreateDefinition()).ToDictionary(d=>d.id,StringComparer.Ordinal);
            int variantCount=template.objectId switch
            {
                "merc"=>5,"encl"=>4,"zebra"=>5,"ranger"=>3,"slaver"=>6,"raider"=>RaiderVariantCount,
                _=>throw new InvalidDataException("Нет набора бойцов "+template.objectId)
            };
            var parent=rows.Single(r=>(string)r["category"]=="unit" && (string)r["id"]==template.objectId);
            var variants=new List<CreatureVariant>();var types=new List<string>();
            for(int cid=1;cid<=variantCount;cid++)
            {
                string unitId=template.objectId+cid;
                var row=rows.SingleOrDefault(r=>(string)r["category"]=="unit" && (string)r["id"]==unitId)??throw new InvalidDataException("Нет определения "+unitId);
                var own=XElement.Parse((string)row["rawXml"]);
                var unit=Inherit(own,XElement.Parse((string)parent["rawXml"]));
                // The weapon list from the unit itself: merging with the parent would fold repeated elements.
                var list=own.Elements("w").Where(w=>template.objectId is not ("ranger" or "merc") || w.Attribute("f")==null).Select(w=>(id:(string)w.Attribute("id"),chance:Num(w,"ch",0),dif:(int)Num(w,"dif",0))).ToArray();
                var variant=new CreatureVariant {unit=unitId,cid=cid,weapons=list.Select(w=>new CreatureWeaponChoice {weapon=w.id,chance=w.chance,difficulty=w.dif}).ToArray()};
                // UnitRaider can end its equipment roll empty. That is a valid body-only spawn.
                if(unitId=="raider3")variant.weapons=variant.weapons.Append(new CreatureWeaponChoice {weapon="unarmed"}).ToArray();
                // Cold Sight is placed with an explicit LMG outside the standard random loadout.
                if(unitId=="ranger3")variant.weapons=variant.weapons.Append(new CreatureWeaponChoice {weapon="lmg",difficulty=int.MaxValue}).ToArray();
                if(unitId=="slaver2")variant.weapons=variant.weapons.Append(new CreatureWeaponChoice {weapon="wquest1",difficulty=int.MaxValue}).ToArray();
                // rooms_raiders.xml and rooms_garages.xml: explicit weapons override the unit's normal loot table (UnitRaider).
                // Never include these extra pairs in a random encounter roll.
                string[] placed=unitId switch
                {
                    "zebra1" or "zebra3" or "zebra4"=>new[]{"unarmed"},
                    "ranger1"=>new[]{"incin"},
                    "raider4"=>new[]{"hunt"},
                    "slaver2"=>new[]{"anti"},
                    "slaver5"=>new[]{"hmg","smg10","minigun"},
                    _=>Array.Empty<string>()
                };
                foreach(string gun in placed)
                    if(!variant.weapons.Any(choice=>choice.weapon==gun))
                        variant.weapons=variant.weapons.Append(new CreatureWeaponChoice {weapon=gun,difficulty=int.MaxValue}).ToArray();
                if(unitId=="merc3")variant.weapons=variant.weapons.Append(new CreatureWeaponChoice {weapon="antidrak",difficulty=int.MaxValue}).ToArray();
                variants.Add(variant);
                variant.gap=RaiderGap(unit,list.Select(w=>w.id),weapons,rows);
                if(variant.gap!=null) continue;
                var look=RaiderArt(unitId,unit,row,resources,package,owned,variant.weapons.Select(c=>RaiderTypeId(unitId,c.weapon)).ToArray());
                foreach(var choice in variant.weapons)
                {
                    var entry=GenerateRaider(unitId,unit,row,parent,choice.weapon,weapons,choice.weapon=="unarmed"?null:OriginalWeapon(rows,choice.weapon),look,owned);
                    entries.Add(entry);types.Add(entry.actorType);choice.actorType=entry.actorType;
                }
            }
            return new CreatureObjectRule {objectId=template.objectId,actorTypes=types.ToArray(),variantRule=template.objectId,variants=variants.ToArray()};
        }

        // Why a variant is not playable yet: the weapons it may get and their attack way.
        static string RaiderItem(string id)=>id switch
        {
            "unarmed"=>null,
            "molotov" or "hgren"=>"item:"+id,
            _=>OriginalWeaponIds.Runtime(id,0)
        };

        private static string RaiderGap(XElement unit,IEnumerable<string> list,Dictionary<string,WeaponDefinition> weapons,JObject[] rows)
        {
            var ids=list.ToArray();
            if(ids.Length==0) return "без оружия в списке (getXmlWeapon ничего не даёт)";
            var missing=ids.Where(id=>!weapons.ContainsKey(RaiderItem(id))).ToArray();
            if(missing.Length>0) return "нет оружия "+string.Join(", ",missing)+" (метательное или ещё не импортированное)";
            foreach(string id in ids) if(RaiderAttack(unit,OriginalWeapon(rows,id),out string reason)==null) return reason;
            return null;
        }
        // UnitRaider attackerType: tip ≤ 1 with krep 1 — 0, tip 1 with krep 0 — 1, tip 4 — 3, else 2.
        private static RaiderAttacker? RaiderAttack(XElement unit,XElement weapon,out string gap)
        {
            gap=null;
            if(weapon==null)return RaiderAttacker.Teeth;
            bool teeth=Num(unit.Element("comb"),"krep",1)==1;string tip=(string)weapon.Attribute("tip");
            if(tip=="1") return teeth?RaiderAttacker.Teeth:RaiderAttacker.Levitated;
            if(tip=="4")return RaiderAttacker.Thrower;
            return RaiderAttacker.Ranged;
        }
        private static XElement OriginalWeapon(JObject[] rows,string id)=>XElement.Parse((string)(rows.SingleOrDefault(r=>(string)r["category"]=="weapon" && (string)r["id"]==id)??
            throw new InvalidDataException("Нет оружия оригинала "+id))["rawXml"]);

        private static string RaiderTypeId(string unitId,string originalWeapon)=>unitId+"-"+originalWeapon;
        private sealed class RaiderLook {public AtlasActorArtwork art;public AtlasActorVisual prefab;public bool female;}

        // The variant's picture, once for all its weapons: the sheet (hash-checked), the atlas with the attachment
        // table, the prefab. Guarded by the variant's actor types.
        private static string SocketTable(string unitId,bool female)
        {
            if(unitId.StartsWith("ranger",StringComparison.Ordinal))return "wPosRanger1";
            if(unitId.StartsWith("merc",StringComparison.Ordinal))return "wPosGriffon1";
            if(unitId.StartsWith("encl",StringComparison.Ordinal))return "wPosEncl1";
            if(unitId.StartsWith("zebra",StringComparison.Ordinal))return "wPosZebra1";
            return female?"wPosRaider2":"wPosRaider1";
        }

        private static RaiderLook RaiderArt(string unitId,XElement unit,JObject row,Dictionary<string,JObject> resources,string package,HashSet<string> owned,string[] typeIds)
        {
            bool female=(string)unit.Element("vis").Attribute("sex")=="w";
            string guardId=typeIds[0];
            var sheet=((JArray)row["graphics"]).OfType<JObject>().Single(g=>(string)g["role"]=="animation-sheet");
            var meta=(JObject)sheet["sheet"];int cell=(int)meta["cellWidth"];
            if((int)meta["cellHeight"]!=cell) throw new InvalidDataException($"Рейдер {unitId}: клетки не квадратные.");
            var file=((JArray)resources[(string)sheet["resource"]]["files"]).OfType<JObject>().Single();
            string input=Path.GetFullPath(Path.Combine(package,(string)file["path"]));
            if(Hash(input)!=(string)file["sha256"]) throw new InvalidDataException($"Рейдер {unitId}: лист {input} не совпадает с SHA256 выгрузки.");
            string folder=ArtFolder+"/"+unitId;Directory.CreateDirectory(folder);
            var texture=RaiderTexture(input,folder,guardId,owned);
            if(texture.width%cell!=0 || texture.height%cell!=0) throw new InvalidDataException($"Рейдер {unitId}: лист {texture.width}×{texture.height} не делится на клетки {cell}.");

            var sockets=RaiderSockets(SocketTable(unitId,female),cell);
            var blits=XElement.Parse("<m>"+(string)sheet["metadataXml"]+"</m>").Elements("blit").ToDictionary(b=>(string)b.Attribute("id"),StringComparer.Ordinal);
            AtlasActorClip Clip(string pose,string blit,bool loop)
            {
                var b=blits.TryGetValue(blit,out var value)?value:throw new InvalidDataException($"Рейдер {unitId}: нет анимации {blit}.");
                int line=(int)Num(b,"y",0),count=(int)Num(b,"len",1),restart=(int)Num(b,"rf",0);
                if(sockets[line].Length<count) throw new InvalidDataException($"Рейдер {unitId}: в таблице оружия ряда {line} {sockets[line].Length} точек на {count} кадров.");
                return new AtlasActorClip {pose=pose,row=line,column=0,count=count,framesPerSecond=FramesPerSecond,loop=loop && count>1,loopStartFrame=loop?restart:0,
                    verticalFrames=blit=="jump"?RaiderJumpFrames.Select(p=>new MotionFramePoint {velocity=p.velocity,frame=p.frame}).ToArray():Array.Empty<MotionFramePoint>(),
                    weaponSockets=sockets[line].Take(count).ToArray()};
            }
            // As the hand-made raider5 atlas (RAIDER_SPEC): walk is the trot row, climbing the ladder row, lying the dying one.
            // The Enclave atlas has walk, trot and flight rows. The wings cycle in the air.
            var clips=unitId.StartsWith("merc",StringComparison.Ordinal)?
                new[]{Clip("idle","stay",true),Clip("walk","walk",true),Clip("run","walk",true),Clip("jump","fly",true),Clip("down","die",false),Clip("climb","fly",true)}:
                unitId.StartsWith("encl",StringComparison.Ordinal)?
                new[]{Clip("idle","stay",true),Clip("walk","walk",true),Clip("run","trot",true),Clip("jump","fly",true),Clip("down","die",false),Clip("climb","fly",true)}:
                new[]{Clip("idle","stay",true),Clip("walk","trot",true),Clip("run","run",true),Clip("jump","jump",false),Clip("down","die",false),Clip("climb","laz",true)};
            var art=new AtlasActorArtwork {resource=ArtFolder.Substring("Assets/Remains/Resources/".Length)+"/"+unitId+"/sheet",width=texture.width,height=texture.height,
                cellWidth=cell,cellHeight=cell,pixelsPerUnit=PixelsPerMetre,pivotX=(float)meta["originX"]/cell,pivotY=1-(float)meta["originY"]/cell,facesLeft=false,clips=clips};
            return SaveRaiderArt(unitId,guardId,owned,folder,art,texture,female);
        }

        static Texture2D RaiderTexture(string input,string folder,string guardId,HashSet<string> owned)
        {
            string texturePath=folder+"/sheet.png";Guard(texturePath,guardId,owned);
            File.Copy(input,texturePath,true);AssetDatabase.ImportAsset(texturePath,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.textureType=TextureImporterType.Default;importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.npotScale=TextureImporterNPOTScale.None;importer.mipmapEnabled=false;importer.filterMode=FilterMode.Point;
            importer.alphaIsTransparency=true;importer.maxTextureSize=8192;importer.SaveAndReimport();
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            return texture;
        }

        static RaiderLook SaveRaiderArt(string unitId,string guardId,HashSet<string> owned,string folder,AtlasActorArtwork art,Texture2D texture,bool female)
        {
            foreach(var clip in art.clips) AtlasWeaponSockets.ValidateClip(clip,unitId,required:true);
            string atlasPath=folder+"/artwork.asset";
            var atlas=AssetDatabase.LoadAssetAtPath<AtlasSpriteAsset>(atlasPath);
            if(atlas==null) {atlas=ScriptableObject.CreateInstance<AtlasSpriteAsset>();atlas.Configure(texture,art);AssetDatabase.CreateAsset(atlas,atlasPath);}
            else atlas.Configure(texture,art);
            AtlasSpriteAssetEditor.Rebuild(atlas);

            Directory.CreateDirectory(PrefabFolder);
            string prefabPath=PrefabFolder+"/"+unitId+".prefab",materialPath=PrefabFolder+"/"+unitId+".mat";Guard(prefabPath,guardId,owned);
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null) {material=WorldArtworkMaterial.Create(texture);AssetDatabase.CreateAsset(material,materialPath);}
            var root=new GameObject(unitId);
            try
            {
                var renderer=root.AddComponent<SpriteRenderer>();renderer.sprite=atlas.Frames("idle")[0];renderer.sortingOrder=20;renderer.sharedMaterial=material;
                var visual=root.AddComponent<AtlasActorVisual>();visual.SetRenderer(renderer);
                visual.ConfigureDeadPresentation(false,0);
                if(unitId.StartsWith("merc",StringComparison.Ordinal))AttachArm(unitId,folder,visual,renderer);
                return new RaiderLook {art=art,female=female,prefab=PrefabUtility.SaveAsPrefabAsset(root,prefabPath).GetComponent<AtlasActorVisual>()};
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        private static CreatureEntry GenerateRaider(string unitId,XElement unit,JObject row,JObject parent,string originalWeapon,Dictionary<string,WeaponDefinition> weapons,
            XElement source,RaiderLook look,HashSet<string> owned)
        {
            var phis=unit.Element("phis");var move=unit.Element("move");var comb=unit.Element("comb");var un=unit.Element("un");
            float width=Num(phis,"sX")/PixelsPerMetre,height=Num(phis,"sY")/PixelsPerMetre,mass=Num(phis,"massa",1);
            float hp=Num(comb,"hp"),armor=Num(comb,"armor",0),vision=Num(comb,"vision",1);
            bool griffon=unitId.StartsWith("merc",StringComparison.Ordinal);
            if(griffon)vision*=1.5f;
            bool chief=(string)unit.Attribute("id")=="bossraider";
            var art=look.art;bool female=look.female;
            string id=RaiderTypeId(unitId,originalWeapon),weapon=unitId=="ranger3" && originalWeapon=="lmg"?OriginalWeaponIds.Runtime("lmg",1):RaiderItem(originalWeapon);
            var definition=weapon==null?null:weapons[weapon];
            int burst=(int)Num(un,"och",0);
            if(burst==0 && definition!=null && definition.magazineSize>10) burst=Mathf.RoundToInt(definition.magazineSize/2f);   // UnitRaider: holder > 10 → holder / 2
            var attacker=RaiderAttack(unit,source,out string gap)??throw new InvalidDataException($"Рейдер {id}: {gap}.");
            bool thrown=attacker==RaiderAttacker.Thrower;
            bool equipped=weapon!=null && !thrown;
            var character=source?.Element("char");bool melee=(string)source?.Attribute("tip")=="1";
            float walk=un?.Attribute("walker")!=null?2.5f*FramesPerSecond/PixelsPerMetre:Num(move,"speed")*FramesPerSecond/PixelsPerMetre;
            // UnitMerc, UnitRanger and UnitEncl override attack() without the levitation roll.
            bool independent=attacker==RaiderAttacker.Ranged && (griffon ||
                unitId.StartsWith("ranger",StringComparison.Ordinal) || unitId.StartsWith("encl",StringComparison.Ordinal));
            var raider=new RaiderSettings
            {
                attacker=attacker,walkSpeed=walk,
                independentHeldFire=independent,
                heldShotChance=independent?1:chief || attacker!=RaiderAttacker.Ranged?0:Num(comb,"levitatk",1),
                jumpSpeed=Num(move,"jump",15)*FramesPerSecond/PixelsPerMetre,acceleration=Num(move,"accel",5)*FramesPerSecond/PixelsPerMetre,
                holdDistance=Num(un,"dist",1000)/PixelsPerMetre,burstFrames=burst,weaponInTeeth=equipped && Num(comb,"krep",1)==1,stroll=un?.Attribute("stay")==null,
                climbsLadders=!griffon && un?.Attribute("flyer")==null,slowness=griffon?10:40,
                hoverDistance=griffon?Num(un,"stalk")/PixelsPerMetre:0,
                stickyBombs=griffon?(int)Num(un,"grenader",0):0,
                throwSkill=griffon?Num(comb,"skill"):0,
                enclaveGun=unitId.StartsWith("encl",StringComparison.Ordinal) && un?.Attribute("enclweap")!=null,
                gripOffset=griffon?ArmGeometry(unitId).emit:Vector2.zero,
                // attack(): a levitated weapon is swung while |celDY| < rapid × 8 px.
                swingHeight=attacker==RaiderAttacker.Levitated?Num(character,"rapid")*8/PixelsPerMetre:0,
                // udarUnit: (melee weapon damage × 0.5 + dam) of the weapon's type, else dam of the unit's (Unit.tipDamage 2).
                // The touch geometry is the creatures' (CreatureAuthoring: attKorp needs the bodies to overlap).
                bodyHit=new NaturalAttackDefinition {damageType=DamageTypes.FromOriginal(melee?(int)Num(character,"tipdam",0):(int)Num(comb,"tipdam",2)),
                    approachSpeed=walk,beginDistance=width*.5f+.4f,verticalDistance=height+1f,preparationSeconds=0,recoverySeconds=1,
                    damage=Num(comb,"damage",0)+(melee?Num(character,"damage")*.5f:0),originX=0,originY=height*.5f,reach=width*.5f+.3f,radius=Mathf.Max(.1f,height*.4f)}
            };
            var type=new ActorTypeDefinition
            {
                id=id,presentation="atlas",artwork=art.resource.Substring(0,art.resource.Length-"sheet".Length)+"artwork",
                // A levitated weapon hangs ahead of the body (WClub), not at the sheet's attachment point.
                combatAi=true,hasWeapon=equipped,atlasWeaponSocket=raider.weaponInTeeth,bodyInventory=true,canUseDoors=true,bodyMassKg=mass,telekinesisMovable=true,
                // Unit vision × 1000 px; the hand-made raider's eye and observed heights, scaled by the sheet's height.
                perception=new NpcPerceptionSettings {sightDistance=vision*1000/PixelsPerMetre,closeDistance=1.6f,recognitionSeconds=.3f,memorySeconds=4,
                    hearingDistance=vision*1000/PixelsPerMetre*(originalWeapon=="wquest1"?.3f:1f),eyeHeight=height*.64f,targetHeight=.7f},
                behavior=NpcCreatureBehaviours.Raider,raider=raider,hitMaterial="flesh",hitProtection=armor,
                damageFactors=chief || griffon?DamageFactors(unit):null,
                activateTrap=(int)Num(unit.Element("param"),"acttrap",2)
            };
            string actorPath=ActorFolder+"/"+id+".asset";Guard(actorPath,id,owned);
            var asset=AssetDatabase.LoadAssetAtPath<ActorTypeAsset>(actorPath);bool created=asset==null;
            if(created) asset=ScriptableObject.CreateInstance<ActorTypeAsset>();
            asset.SetDefinition(type);

            asset.SetPrefab(look.prefab);
            if(created) AssetDatabase.CreateAsset(asset,actorPath);
            EditorUtility.SetDirty(asset);
            var entities=EntityAssetCatalog.Load();entities.AddActor(asset);EditorUtility.SetDirty(entities);

            // The weapon starts full (Weapon.hold = holder). The original's units reload without ammunition; the port's
            // NPCs reload from their inventory, so they carry one to two magazines more, as the hand-made raider.
            Directory.CreateDirectory(SpawnFolder);
            string inventoryPath=SpawnFolder+"/"+id+"-inventory.asset";Guard(inventoryPath,id,owned);
            var inventory=AssetDatabase.LoadAssetAtPath<ContainerLootAsset>(inventoryPath);bool fresh=inventory==null;
            if(fresh) inventory=ScriptableObject.CreateInstance<ContainerLootAsset>();
            var lines=new List<ContainerLootEntry>();
            if(thrown)lines.Add(new ContainerLootEntry {id="primary",definition=weapon,minimum=1,maximum=1});
            if(equipped)lines.Add(new ContainerLootEntry {id="weapon",definition=weapon,minimum=1,maximum=1,weaponState=new WeaponItemState {rounds=definition.magazineSize}});
            if(equipped && !string.IsNullOrEmpty(definition.ammo)) lines.Add(new ContainerLootEntry {id="ammo",definition=definition.ammo,minimum=definition.magazineSize,maximum=definition.magazineSize*2});
            // The port's rule (user 2026-10-31): sapient NPCs revive their allies with a medkit, as players do; a raider
            // carries one by this chance, and what it does not spend stays on its body for the player.
            bool unarmedZebra=originalWeapon=="unarmed" && unitId is "zebra1" or "zebra3" or "zebra4";
            if(!chief && !unarmedZebra)lines.Add(new ContainerLootEntry {id="medkit",definition="heal",minimum=1,maximum=1,probability=MedkitChance});
            // Each further grenade only after the one before it; sapient raiders throw them as players do (PonyBrain).
            for(int i=0;!chief && !unarmedZebra && !griffon && i<GrenadeChances.Length;i++)
                lines.Add(new ContainerLootEntry {id="grenade"+(i+1),definition="grenade",minimum=1,maximum=1,probability=GrenadeChances[i],afterSuccess=i>0?"grenade"+i:null});
            inventory.Configure(new ContainerLootTable {id=id+"-weapon",version="1",entries=lines.ToArray()});
            if(fresh) AssetDatabase.CreateAsset(inventory,inventoryPath);else EditorUtility.SetDirty(inventory);
            string spawnPath=SpawnFolder+"/"+id+"-spawn.asset";Guard(spawnPath,id,owned);
            var spawn=AssetDatabase.LoadAssetAtPath<NpcSpawnAsset>(spawnPath);bool newSpawn=spawn==null;
            if(newSpawn) spawn=ScriptableObject.CreateInstance<NpcSpawnAsset>();
            spawn.Configure(id,id,hp,equipped?weapon:null);spawn.SetInventory(inventory);
            if(newSpawn) AssetDatabase.CreateAsset(spawn,spawnPath);else EditorUtility.SetDirty(spawn);

            pendingAnatomy[id]=Anatomy(id,art,width,height);
            sounds[unitId]=new[]{row,parent}.SelectMany(r=>((JArray)r["sounds"]).OfType<JObject>())
                .Where(s=>((string)s["role"]??"").StartsWith("die",StringComparison.Ordinal)).Select(s=>"exported:"+(string)s["resource"]).Distinct().ToArray();
            if(chief)return new CreatureEntry {sourceId="bossraider",actorType=id,family=NpcCreatureBehaviours.Raider,spawn=spawn,
                notes=new[]{"UnitBossRaider","оружие "+weapon,"точка удержания 58% высоты"}};
            // LootGen.lootDrop "raider" rolls items by category (eda 0.25, ammo 0.25, explosives 0.12); the creature loot tables
            // carry fixed items only, so the body keeps just its inventory for now.
            const string LootGap="добыча raider (случайные еда/патроны/взрывчатка по категориям LootGen) не перенесена — у тела только его инвентарь";
            Debug.LogWarning($"Рейдер {id}: {LootGap}.");
            return new CreatureEntry {sourceId=unitId,actorType=id,family=NpcCreatureBehaviours.Raider,spawn=spawn,
                notes=new[]{"оружие "+weapon,"атака "+attacker,$"таблица оружия {(SocketTable(unitId,female))}",LootGap,griffon?"Броня comb armor и уязвимости vulner, без износа брони":"броня comb armor как поглощение; aqual, armorhp, vulner, dexter, skill не перенесены"}};
        }

        // BlitAnim.wPosRaiderN: per sheet row, the weapon point of each frame (cell pixels, x right, y down). Numbers only:
        // the literal is read as JSON, anything else is rejected.
        private static readonly Dictionary<string,AtlasWeaponSocketPoint[][]> socketTables=new(StringComparer.Ordinal);
        private static AtlasWeaponSocketPoint[][] RaiderSockets(string table,int cell)
        {
            if(!socketTables.TryGetValue(table,out var rows))
            {
                string text=File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath,BlitAnim)));
                string marker=$"public static var {table}:Array = ";
                int start=text.IndexOf(marker,StringComparison.Ordinal);
                if(start<0) throw new InvalidDataException("Нет таблицы "+table+" в BlitAnim.as.");
                start+=marker.Length;int depth=0,end=-1;
                for(int i=start;i<text.Length && end<0;i++) {if(text[i]=='[') depth++;else if(text[i]==']' && --depth==0) end=i+1;}
                var array=JArray.Parse(text.Substring(start,end-start));
                rows=array.Select(r=>((JArray)r).Select(p=>new AtlasWeaponSocketPoint {x=(float)p["x"],y=(float)p["y"]}).ToArray()).ToArray();
                socketTables[table]=rows;
            }
            if(rows.SelectMany(r=>r).Any(p=>p.x<0 || p.y<0 || p.x>cell || p.y>cell)) throw new InvalidDataException($"Таблица {table} выходит за клетку {cell} px.");
            return rows;
        }
    }
}
