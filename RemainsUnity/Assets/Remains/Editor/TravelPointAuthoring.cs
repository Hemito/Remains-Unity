using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    public static class TravelPointAuthoring
    {
        private const string Folder="Assets/Remains/Resources/Presentation/Travel";
        public const string MapId="original:hub:worldMap";
        public static void Install()
        {
            RoomAuthoringScenes.ValidateSavedOverrides();Anatomy.Load();
            Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
            foreach(string name in new[]{"world-map","hub-map","exit"})
            {
                var importer=(TextureImporter)AssetImporter.GetAtPath("Assets/Remains/Resources/Original/Travel/"+name+".png");
                if(importer==null) throw new InvalidOperationException("Нет прямого экспорта ресурса перехода: "+name);
                importer.textureType=TextureImporterType.Default;importer.npotScale=TextureImporterNPOTScale.None;
                importer.textureCompression=TextureImporterCompression.Uncompressed;importer.maxTextureSize=4096;
                importer.wrapMode=TextureWrapMode.Clamp;importer.mipmapEnabled=false;importer.alphaIsTransparency=true;importer.SaveAndReimport();
            }
            MapWindow();MapNumber();MapRegions();RemoveShortcuts();
            AddPoint("Assets/Remains/Resources/Levels/hub.prefab","hub",true);
            AddPoint("Assets/Remains/RoomDrafts/ConnectedTrainingHub.prefab","hub",true);
            foreach(var entry in RoomCatalogAsset.Load().Entries.Where(e=>e.id!="base:hub"))
                AddPoint(AssetDatabase.GetAssetPath(entry.room),"factory:0",false);
            AssetDatabase.SaveAssets();TravelPointChecks.Run();ContractChecks.Run();
            Debug.Log("Переходы: сохранены карта хаба, выходные двери и окно карты; кнопки телепорта удалены из HUD и Escape.");
        }
        private static Sprite Artwork(string name,bool world)
        {
            string path=Folder+"/"+name+".asset";var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if(sprite!=null) return sprite;
            var texture=GameAssets.Load<Texture2D>("Original/Travel/"+name);
            sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(.5f,world?0:.5f),world?200:100,0,SpriteMeshType.FullRect);
            AssetDatabase.CreateAsset(sprite,path);return sprite;
        }
        private static void AddPoint(string path,string level,bool map)
        {
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var room=root.GetComponent<RoomAuthoring>();var layout=room.CreateLayout();
                var existing=root.GetComponentsInChildren<RoomTravelPointAuthoring>(true);
                if(existing.Length!=0)
                {
                    foreach(var point in existing)
                    {
                        var artwork=point.GetComponent<SpriteRenderer>();
                        if(artwork==null) throw new InvalidOperationException("Точка перехода не имеет изображения: "+point.name);
                        artwork.sortingOrder=ActorVisualLayers.WallFixtureOrder;
                    }
                    PrefabUtility.SaveAsPrefabAsset(root,path);return;
                }
                var position=map?new Vector2(19.2f,7.6f):new Vector2(layout.spawnX-1,layout.spawnY);
                var sprite=Artwork(map?"hub-map":"exit",true);var node=new GameObject(map?"Карта Пустоши · worldMap":"Дверь выхода в хаб");
                node.transform.SetParent(root.transform,false);node.transform.localPosition=position;
                var renderer=node.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.sortingOrder=ActorVisualLayers.WallFixtureOrder;
                string materialPath=Folder+"/"+(map?"hub-map":"exit")+".mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if(material==null) {material=WorldArtworkMaterial.Create(sprite.texture);if(map) material.SetFloat("_Emission",1);AssetDatabase.CreateAsset(material,materialPath);}
                renderer.sharedMaterial=material;
                var hull=Anatomy.Movement(new ActorState());
                float floor=layout.platforms.Where(s=>RoomSupport.ContainsX(s,position.x) && RoomSupport.Top(s,position.x,hull.width)<=position.y+.02f)
                    .Select(s=>RoomSupport.Top(s,position.x,hull.width)).Where(y=>ActorTerrainMotion.IsClear(layout,hull,new Vector2(position.x,y)))
                    .OrderByDescending(y=>y).First();
                node.AddComponent<RoomTravelPointAuthoring>().Configure(map?MapId:"base:"+layout.id+":hub-exit",
                    map?TravelPointKind.Map:TravelPointKind.Exit,map?"Карта Пустоши":"Выход в хаб",map?"factory:0":"hub",
                    map?null:MapId,sprite.bounds.size,new Vector2(position.x,floor));
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
        }
        private static void MapWindow()
        {
            const string path="Assets/Remains/Resources/Presentation/WorldMap.prefab";
            if(AssetDatabase.LoadAssetAtPath<GameObject>(path)!=null) return;
            var ui=new HudElements(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var root=ui.Panel(null,"Карта Пустоши",Vector2.zero,new Vector2(900,610));
            try
            {
                var rect=(RectTransform)root.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
                var view=root.AddComponent<WorldMapView>();ui.Label(root.transform,"Карта Пустоши",new Vector2(18,-14),new Vector2(820,32)).fontSize=24;
                var image=new GameObject("Карта оригинала",typeof(RectTransform),typeof(Image));image.transform.SetParent(root.transform,false);
                view.Map=image.GetComponent<Image>();HudElements.Rect(view.Map.rectTransform,new Vector2(18,-62),new Vector2(520,520));
                view.Map.sprite=Artwork("world-map",false);view.Map.raycastTarget=false;
                // Content position of random_plant in the selected original map, independent of its scripts.
                view.Factory=ui.Button(root.transform,"Завод",new Vector2(18+164.9f/550*520-80,-62-330f/550*520),new Vector2(160,36),()=>{});
                view.Description=ui.Label(root.transform,"Выберите место на карте.",new Vector2(566,-92),new Vector2(310,320));view.Description.fontSize=20;
                view.Travel=ui.Button(root.transform,"Отправиться",new Vector2(566,-450),new Vector2(310,48),()=>{});
                view.Close=ui.Button(root.transform,"Закрыть · Esc",new Vector2(566,-514),new Vector2(310,48),()=>{});
                foreach(var button in new[]{view.Factory,view.Travel,view.Close})
                    button.GetComponent<Image>().sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Remains/Resources/Presentation/MainMenuArtwork/button-glow.asset");
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
        // Numbered factories (world-structure): the number under the description, on the map window already saved.
        public static void MapNumberBatch() {MapNumber();MapRegions();AssetDatabase.SaveAssets();Debug.Log("Карта мира: номер завода — PASS.");}
        private static void MapNumber()
        {
            const string path="Assets/Remains/Resources/Presentation/WorldMap.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view=root.GetComponent<WorldMapView>();
                if(view.Index!=null) return;
                var ui=new HudElements(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                HudElements.Rect(view.Description.rectTransform,new Vector2(566,-62),new Vector2(310,320));
                view.Description.fontSize=17;
                ui.Label(root.transform,"Номер завода",new Vector2(566,-388),new Vector2(150,28));
                view.Previous=ui.Button(root.transform,"−",new Vector2(696,-386),new Vector2(36,36),()=>{});
                view.Index=ui.Input(root.transform,new Vector2(736,-386));
                HudElements.Rect((RectTransform)view.Index.transform,new Vector2(736,-386),new Vector2(100,36));
                HudElements.Rect(view.Index.textComponent.rectTransform,new Vector2(8,-4),new Vector2(84,28));
                view.Index.gameObject.name="Номер завода";view.Index.text="0";
                view.Next=ui.Button(root.transform,"+",new Vector2(840,-386),new Vector2(36,36),()=>{});
                foreach(var button in new[]{view.Previous,view.Next})
                    button.GetComponent<Image>().sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Remains/Resources/Presentation/MainMenuArtwork/button-glow.asset");
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
        }
        public static void MapRegions()
        {
            const string path="Assets/Remains/Resources/Presentation/WorldMap.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view=root.GetComponent<WorldMapView>();
                if(view.Sewer!=null && view.Stable!=null && view.NumberLabel!=null && view.VisitedLabel!=null){view.Validate();return;}
                if(view.NumberLabel==null)view.NumberLabel=root.GetComponentsInChildren<Text>(true).Single(t=>t.text=="Номер завода");
                Button Destination(string title,float y)
                {
                    var button=UnityEngine.Object.Instantiate(view.Factory,root.transform,false);
                    button.name=title;
                    HudElements.Rect((RectTransform)button.transform,new Vector2(38,y),new Vector2(300,40));
                    var label=button.GetComponentInChildren<Text>(true);
                    LocalizationPrefabAuthoring.ClearCopiedBinding(label);
                    label.text=title;
                    HudElements.Rect(label.rectTransform,new Vector2(4,-2),new Vector2(292,36));
                    label.resizeTextForBestFit=true;
                    label.resizeTextMinSize=12;
                    label.resizeTextMaxSize=20;
                    button.gameObject.SetActive(false);
                    return button;
                }
                if(view.Sewer==null)view.Sewer=Destination("Канализация",-476);
                if(view.Stable==null)view.Stable=Destination("Заброшенное Стойло",-526);
                if(view.VisitedLabel==null)
                {
                    var ui=new HudElements(view.Description.font);
                    view.VisitedLabel=ui.Label(root.transform,"",new Vector2(566,-312),new Vector2(310,26));
                    view.VisitedLabel.fontSize=17;
                    view.VisitedLabel.gameObject.SetActive(false);
                    Button Slot(string caption,float x,float width)
                    {
                        var button=ui.Button(root.transform,caption,new Vector2(x,-341),new Vector2(width,36),()=>{});
                        var label=button.GetComponentInChildren<Text>(true);
                        HudElements.Rect(label.rectTransform,new Vector2(1,-2),new Vector2(width-2,32));
                        label.resizeTextForBestFit=true;label.resizeTextMinSize=12;label.resizeTextMaxSize=17;
                        button.gameObject.SetActive(false);
                        return button;
                    }
                    view.Earlier=Slot("←",566,33);
                    view.Later=Slot("→",843,33);
                    view.Visited=new Button[4];
                    for(int i=0;i<4;i++)view.Visited[i]=Slot(i.ToString(),601+60*i,58);
                }
                view.Validate();
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
        }
        public static void CheckVisited()
        {
            MapRegions();
            var root=PrefabUtility.LoadPrefabContents("Assets/Remains/Resources/Presentation/WorldMap.prefab");
            try
            {
                var view=root.GetComponent<WorldMapView>();
                view.Validate();
                var menu=new VisitedFactoryButtons(view);
                var world=new WorldState();
                foreach(int n in new[]{9999,5,0,-9999,-1})world.factories.Add(new WorldFactory {level=WorldFactories.Level(n)});
                world.factories.Add(new WorldFactory {level=WorldFactories.Sewer});
                world.factories.Add(new WorldFactory {level=WorldFactories.Stable});
                menu.Refresh(world,true,0);
                if(view.Earlier.interactable || !view.Later.interactable ||
                    view.Visited[0].GetComponentInChildren<Text>(true).text!="−9999" ||
                    view.Description.rectTransform.rect.height>250)
                    throw new InvalidOperationException("Неверная первая страница заводов");
                view.Visited[0].onClick.Invoke();
                if(view.Index.text!="-9999")throw new InvalidOperationException("Не выбран отрицательный индекс");
                view.Later.onClick.Invoke();
                menu.Refresh(world,true,0);
                if(view.Visited[1].gameObject.activeSelf || view.Later.interactable)
                    throw new InvalidOperationException("Лишняя кнопка или регион в списке заводов");
                view.Visited[0].onClick.Invoke();
                if(view.Index.text!="9999")throw new InvalidOperationException("Не выбран последний индекс");
                menu.Refresh(world,false,null);
                if(view.VisitedLabel.gameObject.activeSelf || view.Visited.Any(b=>b.gameObject.activeSelf) ||
                    view.Description.rectTransform.rect.height<319)
                    throw new InvalidOperationException("Список заводов остался на карте региона");
                world.factories.Clear();
                menu.Refresh(world,true,0);
                if(view.VisitedLabel.gameObject.activeSelf)throw new InvalidOperationException("Пустой список показан");
                Debug.Log("PASS кнопки посещённых заводов: страницы, оба знака, границы индекса и регионы.");
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
        }
        private static void RemoveShortcuts()
        {
            const string hudPath="Assets/Remains/Resources/Presentation/SessionHud.prefab";
            var root=PrefabUtility.LoadPrefabContents(hudPath);
            try
            {
                foreach(var button in root.GetComponentsInChildren<Button>(true).Where(b=>b.GetComponentInChildren<Text>(true)?.text=="На завод 0").ToArray())
                    UnityEngine.Object.DestroyImmediate(button.gameObject);
                var view=root.GetComponent<SessionHudView>();
                HudElements.Rect(view.Inventory.GetComponent<RectTransform>(),new Vector2(8,-29),new Vector2(104,26));
                HudElements.Rect(view.Menu.GetComponent<RectTransform>(),new Vector2(118,-29),new Vector2(104,26));
                root.GetComponent<RectTransform>().sizeDelta=new Vector2(230,62);view.Validate();PrefabUtility.SaveAsPrefabAsset(root,hudPath);
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
            const string pausePath="Assets/Remains/Resources/Presentation/PauseMenu.prefab";
            root=PrefabUtility.LoadPrefabContents(pausePath);
            try
            {
                var view=root.GetComponent<PauseMenuView>();
                foreach(var button in root.GetComponentsInChildren<Button>(true).Where(b=>b.GetComponentInChildren<Text>(true)?.text=="Вернуться в хаб").ToArray())
                {
                    var rect=button.GetComponent<RectTransform>();float y=rect.anchoredPosition.y,shift=rect.sizeDelta.y+6;
                    foreach(RectTransform child in rect.parent) if(child!=rect && child.anchoredPosition.y<y) child.anchoredPosition+=Vector2.up*shift;
                    UnityEngine.Object.DestroyImmediate(button.gameObject);
                }
                view.Validate();PrefabUtility.SaveAsPrefabAsset(root,pausePath);
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
        }
    }
}
