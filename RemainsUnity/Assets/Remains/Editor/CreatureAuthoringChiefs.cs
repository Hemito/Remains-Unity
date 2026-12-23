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
    public static partial class CreatureAuthoring
    {
        public static void RunChiefs()=>RunHumanoids("bossraider");

        static CreatureObjectRule Chiefs(JObject[] rows,HashSet<string> owned,List<CreatureEntry> entries)
        {
            const string original="bossraider";
            var row=rows.Single(r=>(string)r["category"]=="unit" && (string)r["id"]==original);
            var weapons=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(MineContentAuthoring.CatalogAsset).AllAssets()
                .Select(a=>a.CreateDefinition()).ToDictionary(d=>d.id,StringComparer.Ordinal);
            var variants=new List<CreatureVariant>();
            foreach(int tr in new[]{1,2})
            {
                // UnitBossRaider picks its own weapon rather than rolling AllData's list.
                string id=original+tr,weapon=tr==1?"carbine":"flamer";
                var unit=XElement.Parse((string)row["rawXml"]);
                unit.Add(new XElement("un",new XAttribute("dist",tr==1?2000:500),new XAttribute("och",12)));
                var look=ChiefArt(id,RaiderTypeId(id,weapon),owned,Num(unit.Element("phis"),"sY"));
                var entry=GenerateRaider(id,unit,row,row,weapon,weapons,OriginalWeapon(rows,weapon),look,owned);
                entries.Add(entry);
                variants.Add(new CreatureVariant {unit=original,cid=tr,weapons=new[]{new CreatureWeaponChoice {weapon=weapon,actorType=entry.actorType}}});
            }
            return new CreatureObjectRule {objectId=original,actorTypes=variants.Select(v=>v.weapons[0].actorType).ToArray(),variants=variants.ToArray()};
        }

        static RaiderLook ChiefArt(string unitId,string actorId,HashSet<string> owned,float height)
        {
            var data=VectorSheet(unitId,out string path)??throw new InvalidDataException("Сначала экспортировать "+unitId+" через Tools/Upscale/chiefs.mjs.");
            string input=Path.Combine(path,(string)data["sheet"]);
            if(Hash(input)!=(string)data["sheetSha256"])throw new InvalidDataException("Изменился лист "+unitId);
            string folder=ArtFolder+"/"+unitId;
            Directory.CreateDirectory(folder);
            var texture=RaiderTexture(input,folder,actorId,owned);
            int w=(int)data["cellWidth"],h=(int)data["cellHeight"];
            float x=(float)data["registrationX"],y=(float)data["registrationY"];
            var clips=data["rows"].Select((r,index)=>
            {
                string pose=(string)r["label"];int count=(int)r["frames"];
                return new AtlasActorClip {pose=pose,row=index,count=count,framesPerSecond=FramesPerSecond,
                    loop=pose is "walk" or "run" or "climb",
                    verticalFrames=pose=="jump"?RaiderJumpFrames.ToArray():Array.Empty<MotionFramePoint>(),
                    weaponSockets=Enumerable.Range(0,count).Select(_=>new AtlasWeaponSocketPoint {x=x,y=y-height*.58f}).ToArray()};
            }).ToArray();
            if(texture.width!=w*clips.Max(c=>c.count) || texture.height!=h*clips.Length || (float)data["pixelsPerSourcePixel"]!=1)
                throw new InvalidDataException("Неверный размер листа "+unitId);
            var art=new AtlasActorArtwork {resource=folder.Substring("Assets/Remains/Resources/".Length)+"/sheet",
                width=texture.width,height=texture.height,cellWidth=w,cellHeight=h,pixelsPerUnit=PixelsPerMetre,
                pivotX=x/w,pivotY=1-y/h,facesLeft=false,clips=clips};
            return SaveRaiderArt(unitId,actorId,owned,folder,art,texture,false);
        }
    }
}
