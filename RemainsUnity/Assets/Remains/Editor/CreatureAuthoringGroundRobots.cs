using System;
using System.Collections.Generic;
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
    public static partial class CreatureAuthoring
    {
        // Точки крепления из BlitAnim.wPosGutsy, пары координат по кадрам stay и die.
        static readonly int[][] GutsySockets={
            new int[]{101,94,101,93,100,92,100,92,100,91,100,91,99,90,99,90,99,89,99,89,98,88,98,88,98,87,98,86,97,86,97,85,97,85,96,84,96,84,96,83,96,84,96,84,97,85,97,85,97,86,97,86,98,87,98,87,98,88,98,88,99,89,99,89,99,90,99,90,100,91,100,91,100,92,100,92,100,93,101,93},
            new int[]{101,94,100,95,99,96,98,97,97,98,96,98,95,99,95,100,94,100,92,101,90,101,88,102,87,102,85,103,83,104,81,104,79,105,77,105,76,106,74,106}
        };

        public static void RunGroundRobots()=>RunRobots(null);
        public static void RunGutsy()=>RunRobots("gutsy");
        public static void RunSentinels()=>RunRobots("sentinel");
        static void RunRobots(string only)
        {
            ExportedContentAuthoring.AppendMissingUnits();
            var data=JObject.Parse(File.ReadAllText(ContentPackage.Catalog));
            var rows=data["definitions"].OfType<JObject>().ToArray();
            var resources=data["resources"].OfType<JObject>().ToDictionary(r=>(string)r["id"],StringComparer.Ordinal);
            IndexSounds(resources.Values);
            var catalog=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath);
            var owned=catalog.Creatures.Select(c=>c.actorType).ToHashSet(StringComparer.Ordinal);
            var entries=new List<CreatureEntry>();
            var rules=catalog.Objects.ToList();
            var gaps=catalog.Gaps.ToList();
            AddGroundRobots(rows,resources,owned,entries,rules,gaps,only);
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(entries,owned,partial:true);
            catalog.Configure(catalog.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(entries).ToArray(),rules.ToArray(),gaps.ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"Наземные роботы: подготовлено {entries.Count} вариантов.");
        }

        static void AddGroundRobots(JObject[] rows,Dictionary<string,JObject> resources,HashSet<string> owned,
            List<CreatureEntry> entries,List<CreatureObjectRule> rules,List<CreatureGap> gaps,string only=null)
        {
            var available=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(MineContentAuthoring.CatalogAsset)
                .AllAssets().Select(a=>a.Id).ToHashSet(StringComparer.Ordinal);
            Add("protect",3,"protect","protect1");
            Add("eqd",2.5f,"eqd");
            Add("gutsy",2,"gutsy","gutsy1");
            Add("sentinel",2,"sentinel");

            void Add(string key,float speed,params string[] units)
            {
                if(only!=null && key!=only)return;
                var variants=new List<CreatureVariant>();
                var types=new List<string>();
                foreach(string id in units)
                {
                    var row=rows.Single(r=>(string)r["category"]=="unit" && (string)r["id"]==id);
                    var unit=XElement.Parse((string)row["rawXml"]);
                    bool hovering=key=="gutsy";
                    var choices=unit.Elements("w").Where(w=>(int?)w.Attribute("f")!=1).Select(w=>new CreatureWeaponChoice
                    {
                        weapon=(string)w.Attribute("id"),difficulty=(int)Num(w,"dif",0),chance=Num(w,"ch",0),
                        actorType=id+"-"+(string)w.Attribute("id")
                    }).ToArray();
                    foreach(var choice in choices)
                        if(!available.Contains("weapon:"+choice.weapon+":grade:0"))
                            throw new InvalidDataException($"Робот {id}: нет определения {choice.weapon}.");
                    if(id=="sentinel")
                    {
                        var vector=VectorSheet(id,out string folder);
                        if(vector==null || !vector["rows"].Select(r=>(string)r["label"]).SequenceEqual(new[]{"stay","jump","die"}))
                            throw new InvalidDataException("Страж: требуется лист stay/jump/die (build_creature_sheets.py --sentinel-frames).");
                        var voices=row["sounds"].Where(s=>((string)s["role"]).StartsWith("die",StringComparison.Ordinal))
                            .Select(s=>"exported:"+(string)s["resource"]).Distinct().ToArray();
                        var guards=GenerateVectorRobot(id,unit,vector,folder,voices,owned,choices.Select(c=>c.weapon).ToArray());
                        entries.AddRange(guards);types.AddRange(guards.Select(e=>e.actorType));
                        variants.Add(new CreatureVariant {unit=id,cid=variants.Count,weapons=choices});
                        continue;
                    }
                    var binding=row["graphics"].Single(g=>(string)g["role"]=="animation-sheet");
                    var sheet=binding["sheet"];
                    var file=resources[(string)binding["resource"]]["files"].Single(f=>Path.GetExtension((string)f["path"])==".png");
                    var artIds=new HashSet<string>(owned,StringComparer.Ordinal);
                    if(choices.Any(c=>owned.Contains(c.actorType)))artIds.Add(id);
                    var texture=CopySheet(id,Path.Combine(ContentPackage.Directory,(string)file["path"]),(string)file["sha256"],false,artIds);
                    int width=(int)sheet["cellWidth"],height=(int)sheet["cellHeight"];
                    float dx=(float)sheet["originX"],dy=(float)sheet["originY"];
                    AtlasActorClip Clip(string pose,string source,bool loop)
                    {
                        if(hovering && source!="die") {source="stay";loop=true;}
                        var clip=sheet["clips"].Single(c=>(string)c["id"]==source);
                        int count=(int)clip["length"];
                        var points=hovering?GutsySockets[source=="stay"?0:1]:null;
                        if(points!=null && points.Length!=2*count)throw new InvalidDataException($"Храбрец: неверное число точек {source}");
                        return new AtlasActorClip {pose=pose,row=(int)clip["row"],column=(int)clip["first"],count=count,
                            framesPerSecond=FramesPerSecond,loop=loop && count>1,
                            weaponSockets=Enumerable.Range(0,count).Select(i=>points==null?new AtlasWeaponSocketPoint{x=dx,y=dy-40}:new AtlasWeaponSocketPoint{x=points[i*2],y=points[i*2+1]}).ToArray()};
                    }
                    var art=new AtlasActorArtwork {resource=ArtFolder.Substring("Assets/Remains/Resources/".Length)+"/"+id+"/sheet",
                        width=texture.width,height=texture.height,cellWidth=width,cellHeight=height,pixelsPerUnit=PixelsPerMetre,
                        pivotX=dx/width,pivotY=1-dy/height,facesLeft=false,
                        clips=new[]{Clip("idle","stay",false),Clip("walk","walk",true),Clip("run",key=="eqd"?"run":"trot",true),
                            Clip("jump","jump",false),Clip("down","die",false)}};
                    var atlas=SaveAtlas(id,texture,art,artIds);
                    var prefab=SavePrefab(id,texture,atlas,false,artIds);
                    var dies=row["sounds"].Where(s=>((string)s["role"]).StartsWith("die",StringComparison.Ordinal))
                        .Select(s=>"exported:"+(string)s["resource"]).Distinct().ToArray();
                    var generated=SaveGroundRobot(id,unit,art,prefab,choices.Select(c=>c.weapon).ToArray(),dies,owned,speed);
                    entries.AddRange(generated);types.AddRange(generated.Select(e=>e.actorType));
                    variants.Add(new CreatureVariant {unit=id,cid=variants.Count,weapons=choices});
                }
                rules.RemoveAll(r=>r.objectId==key);
                gaps.RemoveAll(g=>g.sourceId==key);
                rules.Add(new CreatureObjectRule {objectId=key,actorTypes=types.ToArray(),
                    variantRule=CreatureObjectRule.RobotVariants,variants=variants.ToArray()});
            }
        }
    }
}
