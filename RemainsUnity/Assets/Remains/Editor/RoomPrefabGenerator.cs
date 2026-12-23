using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Remains.Content;
using Remains.Presentation;
using Remains.RoomFormat;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Room prefabs from templates (decision 2026-10-10): for every template of a land, a prefab and its
    // mirrored variant ("-m") with the authored content — decor and object pictures (RoomSpriteLayout,
    // shared with the preview), object points, template metadata. Walls, floors, ladders and light
    // occluders are not in the prefab: level preparation builds them from the level grid. The template
    // stays the source of truth; prefabs are regenerated, not edited by hand (a hand edit is overwritten).
    //   Menu «Remains/Комнаты/Создать префабы комнат завода»;
    //   batch -executeMethod Remains.Editor.RoomPrefabGenerator.RunBatch
    public static class RoomPrefabGenerator
    {
        public const int GeneratorVersion=2;   // 2: object point ID
        // Lands whose templates get prefabs: the factory and the hub (rbl/room_0_0 — the camp the hub was built from).
        private static readonly string[] LandFolders={"plant","rbl"};
        private const string TemplatesRoot="Assets/Remains/Rooms/Original/";
        private const string OutputRoot="Assets/Remains/Rooms/Original/Prefabs/";
        private const string Materials="Assets/Remains/Rooms/Original/Prefabs/Materials";
        private const string Definitions="Assets/Remains/Rooms/Original/definitions.json";
        private const string Lands="Assets/Remains/Rooms/Original/lands.json";
        private const string Lighting="Assets/Remains/Rooms/Original/room-lighting.json";
        private const string WithoutPicture="Assets/Remains/Rooms/Original/decor-without-picture.json";

        public static IReadOnlyDictionary<string,string> LoadWithoutPicture()=>DecorWithoutPicture.Read(Text(WithoutPicture),WithoutPicture);

        [MenuItem("Remains/Комнаты/Создать префабы комнат завода")]
        public static void Run() => Generate();

        public static void RunBatch()
        {
            int code=0;
            try {Generate();}
            catch(Exception error) {Debug.LogError("Префабы комнат: прервано: "+error);code=1;}
            EditorApplication.Exit(code);
        }

        public static void AdditionalRoomsBatch()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Нужен пакетный редактор.");
            string[] lands={"prob","sewer","stable"};
            Generate(lands);
            foreach(string land in lands)
                FactoryCatalogAuthoring.Generate(land,$"Assets/Remains/Resources/Content/Rooms-{land}.asset");
            Debug.Log("AdditionalRoomsBatch PASS");
        }

        public static void CampaignRoomsBatch()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Нужен пакетный редактор.");
            string[] lands={"rbl","begin","surf","nio","core","garages","art","canter","comm","covert","encl","grave","hql","mane","mbase","minst","mtn","pi","pis","post","raiders","src","thunder","way","workshop"};
            foreach(string land in lands)
            {
                Generate(new[]{land});
                FactoryCatalogAuthoring.Generate(land,$"Assets/Remains/Resources/Content/Rooms-{land}.asset");
            }
            Debug.Log("CampaignRoomsBatch PASS");
        }

        private static void Generate()=>Generate(LandFolders);
        private static void Generate(string[] folders)
        {
            var definitions=RoomDefinitionCatalog.Read(Text(Definitions),Definitions);
            var lands=RoomLandCatalog.Read(Text(Lands),Lands);
            var table=RoomLightingTable.Read(Text(Lighting),Lighting);
            var withoutPicture=LoadWithoutPicture();
            var glow=table.Glow.ToDictionary(e=>e.Key,e=>e.Value.Threshold,StringComparer.Ordinal);
            var art=AssetDatabase.LoadAssetAtPath<RoomTileArtAsset>(RoomTileArtAuthoring.AssetPath)
                ??throw new InvalidOperationException("Нет набора графики клеток: выполните «Remains/Комнаты/Обновить набор графики клеток».");
            var spriteShader=GameAssets.Load<Shader>(RoomDecorView.SpriteShaderResource)??throw new InvalidOperationException("Нет шейдера "+RoomDecorView.SpriteShaderResource);
            Directory.CreateDirectory(Materials);
            var materials=new Dictionary<string,Material>(StringComparer.Ordinal);
            Material MaterialFor(RoomDefinition d,string context)
            {
                string key=RoomDecorView.MaterialKey(d,glow);
                if(materials.TryGetValue(key,out var cached)) return cached;
                string file=AssetName(d,glow);
                string path=$"{Materials}/{file}.mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(material==null) {material=new Material(spriteShader);AssetDatabase.CreateAsset(material,path);}
                material.shader=spriteShader;material.name=file;
                RoomDecorView.Configure(material,d,glow,context);
                EditorUtility.SetDirty(material);
                materials.Add(key,material);
                return material;
            }

            // Inputs shared by every room: a prefab is rewritten only when its fingerprint changes (Unity gives
            // new objects new file IDs, so an unconditional rewrite would churn every prefab).
            string shared=Sha256(GeneratorVersion+"|"+Text(Definitions)+"|"+Text(Lands)+"|"+Text(Lighting)+"|"+Text(WithoutPicture)+"|"+RoomSerializerManifest(art));
            var written=new HashSet<string>(StringComparer.Ordinal);
            int sprites=0,points=0,unchanged=0,repaired=0;
            var lightZonesTotal=new SortedDictionary<string,int>(StringComparer.Ordinal);
            var otherObjectsTotal=new SortedDictionary<string,int>(StringComparer.Ordinal);
            int templates=0;
            foreach(string land in folders)
            {
            string Output=OutputRoot+land;
            Directory.CreateDirectory(Output);
            var guids=AssetDatabase.FindAssets("t:"+nameof(RoomTemplateAsset),new[]{TemplatesRoot+land});
            templates+=guids.Length;
            foreach(string guid in guids.OrderBy(g=>AssetDatabase.GUIDToAssetPath(g),StringComparer.Ordinal))
            {
                string templatePath=AssetDatabase.GUIDToAssetPath(guid);
                var template=AssetDatabase.LoadAssetAtPath<RoomTemplateAsset>(templatePath);
                var room=template.Room;
                string fingerprint=Sha256(shared+"|"+RoomSerializer.Write(room));
                string fileName=Path.GetFileName(templatePath).Replace(".room.json","");
                foreach(bool mirror in new[]{false,true})
                {
                    string path=$"{Output}/{fileName}{(mirror?"-m":"")}.prefab";
                    var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path)?.GetComponent<RoomTemplateInstance>();
                    if(existing!=null && existing.Fingerprint==fingerprint && existing.Mirror==mirror && existing.Template==template)
                    {
                        string damage=Damage(existing,room);
                        if(damage==null) {written.Add(path);unchanged++;continue;}
                        Debug.LogWarning($"Префабы комнат: {path} повреждён ({damage}) — создаётся заново.");
                        repaired++;
                    }
                    var issues=new List<string>();
                    var lightZones=new SortedDictionary<string,int>(StringComparer.Ordinal);
                    var otherObjects=new SortedDictionary<string,int>(StringComparer.Ordinal);
                    var placed=RoomSpriteLayout.Place(room,mirror,definitions,art.Manifest,Number(lands.Option(room,"lon",issues)),withoutPicture,issues,lightZones,otherObjects);
                    var missing=issues.Where(i=>i.StartsWith(RoomSpriteLayout.MissingArt,StringComparison.Ordinal)).ToList();
                    if(missing.Count>0) throw new InvalidOperationException($"Префабы комнат: нет рисунков декора ({missing.Count}), префаб с дырами не создаётся: {string.Join("; ",missing.Take(8))}");
                    if(!mirror) {Add(lightZonesTotal,lightZones);Add(otherObjectsTotal,otherObjects);}
                    var root=new GameObject(fileName+(mirror?"-m":""));
                    try
                    {
                        root.AddComponent<RoomTemplateInstance>().Configure(template,fingerprint,GeneratorVersion,mirror);
                        var pictures=Child(root.transform,"Декор и объекты");
                        foreach(var p in placed)
                        {
                            var obj=Child(pictures,(p.Kind==RoomSpriteKind.Decor?"Декор ":"Объект ")+p.Definition.Art);
                            obj.localPosition=new Vector3((float)p.X,(float)p.Y,0);
                            obj.localScale=new Vector3((float)p.ScaleX,(float)p.ScaleY,1);
                            var renderer=obj.gameObject.AddComponent<SpriteRenderer>();
                            renderer.sprite=art.Tile(p.ArtId).sprite;
                            renderer.sharedMaterial=MaterialFor(p.Definition,room.Template);
                            renderer.color=new Color(1,1,1,(float)p.Alpha);
                            renderer.sortingOrder=RoomDecorView.Order(p);
                            obj.gameObject.AddComponent<RoomSpriteAuthoring>().Configure(p,p.EraseArtId==null?null:art.Tile(p.EraseArtId).sprite);
                            sprites++;
                        }
                        var objects=Child(root.transform,"Точки объектов");
                        for(int i=0;i<room.Objects.Count;i++)
                        {
                            var o=room.Objects[i];
                            var d=definitions.Require(o.Type,$"{room.Template} объект {o.Code}");
                            int width=Math.Max(1,d.ObjectSize),cellX=RoomSpriteLayout.ObjectCellX(room,o,d,mirror);
                            var point=Child(objects,$"{d.ObjectType ?? "?"} {o.Id}");
                            point.localPosition=new Vector3((float)((cellX+width/2.0)*room.Cell),(float)(o.Y*room.Cell),0);
                            point.gameObject.AddComponent<RoomTemplateObjectPoint>().Configure(o.Id,i,o.Code,o.Type,new Vector2Int(cellX,o.Y),width);
                            points++;
                        }
                        foreach(string issue in issues) Debug.LogWarning(issue);
                        PrefabUtility.SaveAsPrefabAsset(root,path,out bool saved);
                        if(!saved) throw new IOException("Не сохранён префаб "+path);
                        written.Add(path);
                    }
                    finally {UnityEngine.Object.DestroyImmediate(root);}
                }
            }
            // Prefabs of templates that no longer exist would be silently stale: remove them, saying so.
            foreach(string stale in AssetDatabase.FindAssets("t:Prefab",new[]{Output}).Select(AssetDatabase.GUIDToAssetPath).Where(p=>!written.Contains(p)).ToList())
            {
                Debug.LogWarning("Префабы комнат: удалён префаб без шаблона "+stale);
                AssetDatabase.DeleteAsset(stale);
            }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"Покрытие декора и объектов (обычные варианты): только свет, без картинки — {Join(lightZonesTotal)}; объекты без рисунка vis (своя отрисовка позже) — {Join(otherObjectsTotal)}.");
            Debug.Log($"Префабы комнат: {written.Count} ({templates} шаблонов × обычный/зеркальный, земли {string.Join(", ",folders)}), без изменений {unchanged}, восстановлено {repaired}, записано картинок {sprites}, точек объектов {points}, материалов {materials.Count}.");
        }

        // Integrity of an unchanged prefab: every picture has its sprite and material, counts match the
        // template; a damaged result is regenerated (its file IDs change, the others keep theirs).
        private static string Damage(RoomTemplateInstance prefab,RoomFile room)
        {
            foreach(var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if(renderer.sprite==null) return "картинка без спрайта: "+renderer.name;
                if(renderer.sharedMaterial==null) return "картинка без материала: "+renderer.name;
            }
            foreach(var sprite in prefab.GetComponentsInChildren<RoomSpriteAuthoring>(true))
                if(sprite.GetComponent<SpriteRenderer>()==null) return "нет SpriteRenderer у "+sprite.name;
            int points=prefab.GetComponentsInChildren<RoomTemplateObjectPoint>(true).Length;
            if(points!=room.Objects.Count) return $"точек объектов {points}, в шаблоне {room.Objects.Count}";
            return null;
        }

        private static void Add(SortedDictionary<string,int> total,SortedDictionary<string,int> part)
        {
            foreach(var e in part) total[e.Key]=total.TryGetValue(e.Key,out int n)?n+e.Value:e.Value;
        }

        private static string Join(SortedDictionary<string,int> counts)=>counts.Count==0?"нет":string.Join(", ",counts.Select(e=>$"{e.Key} ×{e.Value}"));

        private static string RoomSerializerManifest(RoomTileArtAsset art)=>art.Manifest.Write();

        private static Transform Child(Transform parent,string name)
        {
            var obj=new GameObject(name).transform;
            obj.SetParent(parent,false);
            return obj;
        }

        private static string Text(string path)=>(AssetDatabase.LoadAssetAtPath<TextAsset>(path)??throw new InvalidOperationException("Нет файла "+path)).text;

        private static double Number(string value)=>string.IsNullOrEmpty(value)?0:double.Parse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture);

        // ASCII file name of a material variant (same parts as RoomDecorView.MaterialKey).
        private static string AssetName(RoomDefinition d,IReadOnlyDictionary<string,double> glow)
        {
            double threshold=RoomDecorView.GlowThreshold(d,glow);
            return "decor-"+(d.Blend??"normal")+(d.EraseFirst?"-erase":"")+(threshold<2?"-glow"+threshold.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture):"");
        }

        private static string Sha256(string text)
        {
            using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
        }
    }
}
