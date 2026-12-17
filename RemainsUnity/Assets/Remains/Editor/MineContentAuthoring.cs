using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Authors the mine weapons (WeaponAsset) from the exported original data (weapon:<id>): explosion, sensing zone,
    // delay, size, artwork and sounds. Geometry uses the world scale (50 px per metre, 30 frames per second); the blast
    // is the original's (damexpl, expl px; user 2026-11-01: explosions as the original's). Remote activation is independent of the sensing zone.
    //   batch -executeMethod Remains.Editor.MineContentAuthoring.RunBatch
    public static class MineContentAuthoring
    {
        internal static readonly string[] ExtraMines={"impmine","plamine","x37","zebmine"};
        public static readonly string[] Mines=new[]{"hmine","mine","cryomine","balemine"}.Concat(ExtraMines).ToArray();
        internal static void ImportItems()=>Import(ExtraMines);
        private const string Folder="Assets/Remains/Resources/Content/weapons";
        private const string CatalogPath="Assets/Remains/Resources/Content/WeaponCatalog.asset";
        private const float PixelsPerMetre=50,FramesPerSecond=30,OriginalVisibility=300;

        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        public static void Run()=>Import(Mines);
        internal static void ImportCrafted()=>Import(new[]{"cryomine","balemine"});
        private static void Import(string[] ids)
        {
            var exported=ExportedContentCatalog.Load();
            var catalog=AssetDatabase.LoadAssetAtPath<WeaponAssetCatalog>(CatalogPath)??throw new InvalidOperationException("Нет каталога оружия "+CatalogPath);
            var (damageScale,radiusScale)=BlastScale(exported,catalog);
            var serialized=new SerializedObject(catalog);var list=serialized.FindProperty("weapons");
            foreach(string id in ids)
            {
                var entry=exported.Require("weapon:"+id);
                var root=XElement.Parse(entry.rawXml);var character=root.Element("char")??throw new InvalidOperationException("Нет char у "+id);
                var definition=new WeaponDefinition
                {
                    id=id,damageType=DamageTypes.FromOriginal((int)Number(character,"tipdam")),explosive=true,damage=Number(character,"damexpl")*damageScale,range=Number(character,"expl")*radiusScale,
                    cooldown=Number(character,"rapid")/FramesPerSecond,holdingArea=new HoldingArea(),
                    mine=new MineProfile
                    {
                        remote=(int?)character.Attribute("radio")==1,
                        sensitivity=Number(character,"sens")/PixelsPerMetre,delaySeconds=Number(character,"time")/FramesPerSecond,
                        health=(float?)character.Attribute("maxhp")??100,
                        visibility=OriginalVisibility/PixelsPerMetre,width=Number(root,"sX")/PixelsPerMetre,height=Number(root,"sY")/PixelsPerMetre,
                        mass=Number(character,"massafix")/50,
                        artwork=Binding(entry.graphics,"item-image-grade-0",id),beepSound=Binding(entry.sounds,"sens",id),
                        defuseSound=Binding(entry.sounds,"dem",id),placeSound=Binding(entry.sounds,"shoot",id)
                    }
                };
                if(id=="cryomine") definition.freezeSeconds=1.5f;
                Store(definition,list);
                Debug.Log($"Мина {id}: урон {definition.damage:F1}, радиус {definition.range:F2} м, зона ±{definition.mine.sensitivity:F2} м, задержка {definition.mine.delaySeconds:F2} с, графика {definition.mine.artwork}.");
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
        }

        // An original blast (damexpl, expl px) in Unity units: the damage as it is, the radius at 50 px per metre.
        internal static (float damage,float radius) BlastScale(ExportedContentCatalog exported,WeaponAssetCatalog catalog)=>(1,1/50f);
        // Writes a generated weapon asset (Resources/Content/weapons/<id>) and lists it in the weapon catalog.
        internal static void Store(WeaponDefinition definition,SerializedProperty list)
        {
            string path=$"{Folder}/{definition.id}.asset";
            var asset=AssetDatabase.LoadAssetAtPath<WeaponAsset>(path);
            if(asset==null) {asset=ScriptableObject.CreateInstance<WeaponAsset>();asset.SetDefinition(definition);AssetDatabase.CreateAsset(asset,path);}
            else {asset.SetDefinition(definition);EditorUtility.SetDirty(asset);}
            bool listed=false;
            for(int i=0;i<list.arraySize;i++) listed|=list.GetArrayElementAtIndex(i).objectReferenceValue==asset;
            if(!listed) {list.arraySize++;list.GetArrayElementAtIndex(list.arraySize-1).objectReferenceValue=asset;}
        }
        internal const string CatalogAsset=CatalogPath;

        private static XElement Char(ExportedItemEntry entry)=>XElement.Parse(entry.rawXml).Element("char")??throw new InvalidOperationException("Нет char у "+entry.key);
        private static float Number(XElement element,string name)
        {
            string value=(string)element.Attribute(name)??throw new InvalidOperationException($"Нет атрибута {name} в {element.Name}.");
            return float.Parse(value,CultureInfo.InvariantCulture);
        }
        private static string Binding(ExportedBinding[] bindings,string role,string id)
            =>bindings?.FirstOrDefault(binding=>binding.role==role)?.resourceId is {Length:>0} resource?resource:
                throw new InvalidOperationException($"Мина {id}: нет ресурса роли {role} в выгрузке.");
    }
}
