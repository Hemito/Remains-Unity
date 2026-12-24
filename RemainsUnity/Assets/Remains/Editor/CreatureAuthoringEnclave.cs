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
        public static void RunEnclaveWing()
        {
            ExportedContentAuthoring.AppendMissingUnits();
            var source=JObject.Parse(File.ReadAllText(ContentPackage.Catalog));
            IndexSounds(source["resources"].OfType<JObject>());
            var rows=source["definitions"].OfType<JObject>().ToArray();
            var catalog=AssetDatabase.LoadAssetAtPath<CreatureCatalog>(CatalogPath);
            var owned=catalog.Creatures.Select(c=>c.actorType).ToHashSet(StringComparer.Ordinal);
            var entries=new List<CreatureEntry>();
            var rules=catalog.Objects.ToList();
            var gaps=catalog.Gaps.ToList();
            AddEnclave(rows,owned,entries,rules,gaps);
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(entries,owned,partial:true);
            catalog.Configure(catalog.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(entries).ToArray(),
                rules.ToArray(),gaps.ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        static void AddEnclave(JObject[] rows,HashSet<string> owned,List<CreatureEntry> entries,
            List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            var unit=XElement.Parse((string)rows.Single(r=>(string)r["category"]=="unit" && (string)r["id"]=="bossencl")["rawXml"]);
            var stats=unit.Element("comb");var phis=unit.Element("phis");var vis=unit.Element("vis");
            int width=(int)Num(vis,"sprX"),height=(int)Num(vis,"sprY");
            float speed=Num(unit.Element("move"),"speed")*FramesPerSecond/PixelsPerMetre;
            var weapons=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(MineContentAuthoring.CatalogAsset).AllAssets();
            // FFDec 26.3.0 -selectid 33-35 -export image .reference/story-encl20-atlas/png DLC/sprite1.swf
            var hashes=new[]{"dddc916245cca5ed9b71114f6d159a2b62fc4587a5f1a0975a84e4a576f2a14c","dac64d2a4e08bec51f537615eba0b9047160e7884c6feca9db156a72c0bd2716","310882854fa7adc93fb7cf1fbf6f16510d8e9ce849aec29482f9ca2f9f650f85"};
            var ids=new List<string>();
            for(int i=1;i<=3;i++)
            {
                string id="bossencl"+i,gun=EnclaveWing.Gun(id);
                ids.Add(id);
                var weapon=weapons.Single(w=>w.Id==gun).CreateDefinition();
                var path=Path.GetFullPath(Path.Combine(Application.dataPath,$"../../.reference/story-encl20-atlas/png/{36-i}_sprEnclboss{i}.png"));
                var texture=CopySheet(id,path,hashes[i-1],false,owned);
                var clips=new[]{"idle","walk","run","jump","attack","down"}.Select(pose=>
                {
                    var row=unit.Elements("blit").Single(x=>(string)x.Attribute("id")==(pose=="down"?"stay":"fly"));
                    var clip=BlitClip(pose,row);
                    clip.weaponSockets=Enumerable.Repeat(new AtlasWeaponSocketPoint {x=width*.5f,y=height-10-Num(phis,"sY")*.58f},clip.count).ToArray();
                    return clip;
                }).ToArray();
                string resource=ArtFolder.Substring("Assets/Remains/Resources/".Length)+"/"+id+"/sheet";
                var art=new AtlasActorArtwork {resource=resource,width=texture.width,height=texture.height,
                    cellWidth=width,cellHeight=height,pixelsPerUnit=PixelsPerMetre,
                    pivotX=.5f,pivotY=10f/height,facesLeft=false,clips=clips};
                var atlas=SaveAtlas(id,texture,art,owned);
                var pilot=new XElement(unit);
                foreach(string kind in i==1?new[]{"bul","physical","blade"}:i==2?new[]{"laser","plasma","spark"}:new[]{"expl","fire","cryo"})
                    pilot.Element("vulner").SetAttributeValue(kind,"0.7");
                var entry=SaveFlyingGun(id,pilot,texture,art,atlas,owned,Array.Empty<string>(),gun,weapon.magazineSize,
                    NpcCreatureBehaviours.Enclave,Num(phis,"sX")/PixelsPerMetre,Num(phis,"sY")/PixelsPerMetre,
                    Num(phis,"massa"),Num(stats,"hp"),0,Num(stats,"vision",1),Num(stats,"ear",1),
                    speed,speed,new[]{"Лётная тройка Анклава, вариант "+i});
                entry.sourceId="bossencl";
                entries.Add(entry);
            }
            gaps.RemoveAll(g=>g.sourceId=="bossencl");
            rules.RemoveAll(r=>r.objectId=="bossencl");
            rules.Add(new CreatureObjectRule {objectId="bossencl",actorTypes=ids.ToArray()});
        }
    }
}
