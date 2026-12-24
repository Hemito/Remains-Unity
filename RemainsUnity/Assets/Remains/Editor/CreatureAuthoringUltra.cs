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
        internal static NaturalAttackDefinition RamProfile(XElement unit)
        {
            var body=unit.Element("phis");
            var fight=unit.Element("comb");
            float width=Num(body,"sX")/PixelsPerMetre,height=Num(body,"sY")/PixelsPerMetre;
            return new NaturalAttackDefinition {damage=Num(fight,"damage"),
                damageType=DamageTypes.FromOriginal((int)Num(fight,"tipdam",2)),originY=height*.5f,
                reach=width*.5f,radius=height*.5f,beginDistance=width,verticalDistance=height,recoverySeconds=1};
        }

        public static void RunUltra()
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
            AddUltra(rows,owned,entries,rules,gaps);
            var generated=entries.Select(e=>e.actorType).ToHashSet(StringComparer.Ordinal);
            WriteAnatomy(generated,owned,generated);
            WriteDeathAudio(entries,owned,partial:true);
            catalog.Configure(catalog.Creatures.Where(e=>!generated.Contains(e.actorType)).Concat(entries).ToArray(),
                rules.ToArray(),gaps.ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        static void AddUltra(JObject[] rows,HashSet<string> owned,List<CreatureEntry> entries,
            List<CreatureObjectRule> rules,List<CreatureGap> gaps)
        {
            const string id="bossultra",gun="weapon:robogatp:grade:0";
            var unit=XElement.Parse((string)rows.Single(r=>(string)r["category"]=="unit" && (string)r["id"]==id)["rawXml"]);
            var stats=unit.Element("comb");var phis=unit.Element("phis");
            var weapon=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(MineContentAuthoring.CatalogAsset)
                .AllAssets().Single(w=>w.Id==gun).CreateDefinition();
            // UnitBossUltra uses visualUltraSentinel (1922). The preview (1921) already includes two barrels.
            // FFDec 26.3.0 -selectid 1922 -zoom 2 -export sprite .reference/story-ultra20 pfeUI.swf
            var path=Path.GetFullPath(Path.Combine(Application.dataPath,
                "../../.reference/story-ultra20/DefineSprite_1922_visualUltraSentinel/1.png"));
            var texture=CopySheet(id,path,"6acfe3a6b57e9a36a9a7edd7e429c179b8e2fa49d60b7256250391cacc45a6bd",true,owned);
            const float scale=2,x=76.45f*scale,y=148.9f*scale;
            var clips=new[]{"idle","walk","run","jump","attack","down"}.Select(pose=>new AtlasActorClip
            {
                pose=pose,count=1,framesPerSecond=FramesPerSecond,
                weaponSockets=new[]{new AtlasWeaponSocketPoint {x=x,y=y-110*scale}}
            }).ToArray();
            string resource=ArtFolder.Substring("Assets/Remains/Resources/".Length)+"/"+id+"/sheet";
            var art=new AtlasActorArtwork {resource=resource,width=texture.width,height=texture.height,
                cellWidth=texture.width,cellHeight=texture.height,pixelsPerUnit=PixelsPerMetre*scale,
                pivotX=x/texture.width,pivotY=1-y/texture.height,facesLeft=false,clips=clips};
            var atlas=SaveAtlas(id,texture,art,owned);
            float speed=Num(unit.Element("move"),"speed")*FramesPerSecond/PixelsPerMetre;
            entries.Add(SaveFlyingGun(id,unit,texture,art,atlas,owned,Array.Empty<string>(),gun,weapon.magazineSize,
                NpcCreatureBehaviours.Ultra,Num(phis,"sX")/PixelsPerMetre,Num(phis,"sY")/PixelsPerMetre,
                Num(phis,"massa"),Num(stats,"hp"),Num(stats,"armor"),Num(stats,"vision",1),Num(stats,"ear",1),
                speed,speed,new[]{"Корпус visualUltraSentinel 1922, ствол крепится на 110 пикселей выше опоры."}));
            gaps.RemoveAll(g=>g.sourceId=="ultra");
            rules.RemoveAll(r=>r.objectId=="ultra");
            rules.Add(new CreatureObjectRule {objectId="ultra",actorTypes=new[]{id}});
        }
    }
}
