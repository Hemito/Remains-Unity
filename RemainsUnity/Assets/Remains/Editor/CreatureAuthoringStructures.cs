using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static partial class CreatureAuthoring
    {
        // FFDec 26.3.0, sprite1.swf image 11 and pfeUI.swf sprite 2040, first frame.
        public static void RunStructures()=>MakeTargets(false);
        public static void RunScythe()=>MakeTargets(true);
        public static void RunTransmitters()
        {
            ExportedContentAuthoring.AppendMissingUnits();
            MakeTargets(false,true);
        }
        static void MakeTargets(bool blade,bool devices=false)
        {
            AppendCreatures((rows,resources,owned,entries,rules,gaps)=>
            {
                if(devices)
                {
                    // pfeUI 2019 places osn (2018) at y = -15. Both frames share bounds (-18,-15)..(22,25).
                    const string dish="86bebdf8e4bcc4f2ecb9d81c3e1bab39b23530471a19291ad01c419b77c23f92";
                    Add(Transmitter.Standing,"transm","DefineSprite_2018/1.png","b34f4d3d2848316845378f82f971c227fa497c0993ae8d6bc086ea08b65cc0e8");
                    Add(Transmitter.Wall,"transm","DefineSprite_2018/2.png",dish);
                    Add(Transmitter.Ceiling,"transm","DefineSprite_2018/2.png",dish);
                    rules.RemoveAll(r=>r.objectId=="transm");
                    rules.Add(new CreatureObjectRule {objectId="transm",actorTypes=new[]{Transmitter.Standing,Transmitter.Wall,Transmitter.Ceiling}});
                    return;
                }
                if(blade)
                {
                    // pfeUI.swf, visualScythe, кадр 1 в масштабе 3.
                    Add("scythe","scythe","DefineSprite_2088_visualScythe/1.png","74729d13fc0cb7727bb81438b4ae5462d36adcf01d0bc0a83d569334dbd14d75");
                    return;
                }
                Add("thunderhead","thunderhead","11_sprThunderHead.png","cebce27d351744958ee5da1e50407b89e36b0ead7d99a98d4c1b35f9df8170ab");
                Add("destr1","stolp","DefineSprite_2040_visualStolp/1.png","248758213d7f6662ca4b55a6e5ec30eff7fdec336eb26300da0838da29d19cb0");

                void Add(string id,string objectId,string path,string sha)
                {
                    bool ship=id=="thunderhead";
                    string source=devices?Transmitter.Standing:id;
                    var row=rows.Single(r=>(string)r["category"]=="unit" && (string)r["id"]==source);
                    var unit=XElement.Parse((string)row["rawXml"]);
                    var phis=unit.Element("phis");
                    float hp=Num(unit.Element("comb"),"hp");
                    if(devices)
                    {
                        if(hp!=20 || Num(phis,"sX")!=30 || Num(phis,"sY")!=20 || Num(unit.Element("comb"),"damage")!=Transmitter.Strength ||
                            Num(unit.Element("comb"),"tipdam")!=16 || Num(unit.Element("param"),"acttrap")!=0)
                            throw new InvalidDataException("Изменились параметры передатчика в исходном каталоге.");
                        sounds[source]=new[]{AudioClipSource.ExportedPrefix+soundIds[(string)unit.Element("snd").Attribute("die")]};
                    }
                    var input=Path.Combine(devices?Environment.GetEnvironmentVariable("REMAINS_TRANSMITTER_ART")??"../tx330":blade?Environment.GetEnvironmentVariable("REMAINS_BLADE_ART")??"../story-blade":Environment.GetEnvironmentVariable("REMAINS_FINAL_ART")??"../story-final17",path);
                    if(!File.Exists(input))throw new FileNotFoundException("Не найден исходный файл для "+id,input);
                    var texture=CopySheet(id,input,sha,true,owned);
                    // The AIR ship has a dedicated flying arena. Fit the entire ship in one Unity room.
                    float width=ship?24:Num(phis,"sX")/PixelsPerMetre;
                    float height=ship?12:Num(phis,"sY")/PixelsPerMetre;
                    var art=new AtlasActorArtwork
                    {
                        resource=ArtFolder.Substring("Assets/Remains/Resources/".Length)+"/"+id+"/sheet",
                        width=texture.width,height=texture.height,cellWidth=texture.width,cellHeight=texture.height,
                        pixelsPerUnit=ship?texture.width/width:blade || devices?3*PixelsPerMetre:PixelsPerMetre,
                        pivotX=devices?.45f:.5f,pivotY=!devices?0:id==Transmitter.Standing?.25f:.625f,
                        clips=new[]{"idle","walk","run","jump","down"}.Select(pose=>new AtlasActorClip {pose=pose,count=1,framesPerSecond=1}).ToArray()
                    };
                    var atlas=SaveAtlas(id,texture,art,owned);
                    string actorPath=ActorFolder+"/"+id+".asset";Guard(actorPath,id,owned);
                    var type=AssetDatabase.LoadAssetAtPath<ActorTypeAsset>(actorPath);
                    bool createType=type==null;
                    if(createType)type=ScriptableObject.CreateInstance<ActorTypeAsset>();
                    type.SetDefinition(new ActorTypeDefinition
                    {
                        id=id,presentation="atlas",artwork=art.resource.Substring(0,art.resource.Length-5)+"artwork",
                        behavior=NpcCreatureBehaviours.Structure,bodyMassKg=devices?0:Num(phis,"massa"),hitMaterial="metal",
                        combatAi=blade,hasWeapon=false,bodyInventory=false,telekinesisMovable=false,canUseDoors=false,
                        activateTrap=blade || devices?0:2,
                        perception=blade?new NpcPerceptionSettings {sightDistance=40,closeDistance=width,recognitionSeconds=.1f,memorySeconds=1}:null,
                        damageFactors=blade?DamageFactors(unit):null,
                        attackSounds=blade?TouchSounds(Num(unit.Element("comb"),"tipdam")):null,
                        naturalAttack=blade?new NaturalAttackDefinition
                        {
                            damageType=DamageTypes.FromOriginal((int)Num(unit.Element("comb"),"tipdam")),
                            damage=Num(unit.Element("comb"),"damage"),approachSpeed=.9f,beginDistance=width*.5f+.5f,
                            verticalDistance=2,originY=height*.5f,reach=width*.5f,radius=height*.5f,
                            preparationSeconds=0,recoverySeconds=1
                        }:null
                    });
                    type.SetPrefab(SavePrefab(id,texture,atlas,true,owned));
                    if(createType)AssetDatabase.CreateAsset(type,actorPath);
                    EditorUtility.SetDirty(type);
                    var entities=EntityAssetCatalog.Load();entities.AddActor(type);EditorUtility.SetDirty(entities);
                    string spawnPath=SpawnFolder+"/"+id+"-spawn.asset";Guard(spawnPath,id,owned);
                    var spawn=AssetDatabase.LoadAssetAtPath<NpcSpawnAsset>(spawnPath);
                    bool createSpawn=spawn==null;
                    if(createSpawn)spawn=ScriptableObject.CreateInstance<NpcSpawnAsset>();
                    spawn.Configure(id,id,hp,null);
                    if(createSpawn)AssetDatabase.CreateAsset(spawn,spawnPath);
                    EditorUtility.SetDirty(spawn);
                    var body=Anatomy(id,art,width,height);
                    // A tall shaft would have a circular hit region reaching past its walls.
                    if(!ship && !blade && !devices)body.regions=Enumerable.Range(0,5).Select(i=>new HitRegionDefinition
                    {
                        id=i==2?"torso":"section"+i,x=0,y=(i+.5f)*width,radius=width*.52f,
                        poses=art.clips.Select(c=>new HitRegionPose {pose=c.pose,centers=new[]{new Vector2(0,(i+.5f)*width)}}).ToArray()
                    }).ToArray();
                    pendingAnatomy[id]=body;
                    entries.Add(new CreatureEntry {sourceId=source,actorType=id,family=NpcCreatureBehaviours.Structure,spawn=spawn});
                    if(devices)
                    {
                        gaps.RemoveAll(g=>g.sourceId==objectId || g.sourceId==source);
                        return;
                    }
                    rules.RemoveAll(r=>r.objectId==objectId);
                    rules.Add(new CreatureObjectRule {objectId=objectId,actorTypes=new[]{id}});
                    gaps.RemoveAll(g=>g.sourceId==objectId);
                }
            });
        }
    }
}
