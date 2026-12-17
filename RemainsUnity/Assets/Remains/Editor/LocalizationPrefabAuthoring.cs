using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    // Static captions only. Any Text exposed by a View remains owned by its runtime writer.
    public static class LocalizationPrefabAuthoring
    {
        public const string Folder="Assets/Remains/Resources/Presentation";

        internal static void ClearCopiedBinding(Text label)
        {
            if(label.TryGetComponent<LocalizedUiText>(out var binding))
                UnityEngine.Object.DestroyImmediate(binding);
        }

        private static IEnumerable<Text> RuntimeButtonLabels(GameObject root)
        {
            foreach(var lift in root.GetComponentsInChildren<LiftView>(true))
            {
                yield return lift.Title;
                yield return lift.Exit.GetComponentInChildren<Text>(true);
                yield return lift.Close.GetComponentInChildren<Text>(true);
                foreach(var floor in lift.Floors) yield return floor.GetComponentInChildren<Text>(true);
            }
            foreach(var picker in root.GetComponentsInChildren<WorldPickerView>(true))
                yield return picker.Refresh.GetComponentInChildren<Text>(true);
            foreach(var device in root.GetComponentsInChildren<PipDeviceView>(true))
            {
                yield return device.Information.GetComponentInChildren<Text>(true);
                foreach(var tab in device.Tabs)yield return tab.GetComponentInChildren<Text>(true);
            }
            foreach(var map in root.GetComponentsInChildren<WorldMapView>(true))
            {
                if(map.Sewer)yield return map.Sewer.GetComponentInChildren<Text>(true);
                if(map.Stable)yield return map.Stable.GetComponentInChildren<Text>(true);
            }
            foreach(var inventory in root.GetComponentsInChildren<PersonalInventoryView>(true))
                if(inventory.OpenStatus)yield return inventory.OpenStatus.GetComponentInChildren<Text>(true);
            foreach(var status in root.GetComponentsInChildren<CharacterStatusView>(true))
            {
                foreach(var button in status.Tabs.Concat(status.Rows))
                    yield return button.GetComponentInChildren<Text>(true);
                yield return status.Inventory.GetComponentInChildren<Text>(true);
                yield return status.Purchase.GetComponentInChildren<Text>(true);
            }
        }

        public static void CheckRuntimeButtons()
        {
            foreach(var (file,expected) in new[]{("PersonalInventory",1+6+5+13+2),("WorldMap",2),("WorldPicker",1),("Lift",6)})
            {
                string path=Folder+"/"+file+".prefab";
                var root=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var labels=RuntimeButtonLabels(root).ToArray();
                if(labels.Length!=expected || labels.Any(t=>!t))
                    throw new InvalidOperationException($"Проверить динамические подписи {path}, найдено {labels.Length}");
                foreach(var label in labels)
                {
                    bool bound=label.TryGetComponent<LocalizedUiText>(out var binding);
                    // WorldCatalogUiAuthoring explicitly assigns this key in the prefab.
                    if(file=="WorldPicker")
                    {
                        if(!bound || binding.SourceKey!="worlds.catalog.refresh")
                            throw new InvalidOperationException($"Утеряна привязка обновления списка миров в {path}");
                    }
                    else if(bound)
                        throw new InvalidOperationException($"Динамическая кнопка {path}/{label.transform.parent.name} унаследовала ключ {binding.SourceKey}");
                }
            }
            InventoryItemActionChecks.CheckStatusLanguages();
            RegionJourneyChecks.CheckGuestMap();
        }

        public static JObject[] Collect()
        {
            var records=new Dictionary<string,JObject>(StringComparer.Ordinal);
            int prefabs=0,captions=0,bindings=0,dynamic=0,input=0;
            foreach(string path in AssetDatabase.FindAssets("t:Prefab",new[]{Folder}).Select(AssetDatabase.GUIDToAssetPath).OrderBy(x=>x,StringComparer.Ordinal))
            {
                var assetRoot=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(assetRoot==null)throw new InvalidOperationException("Не загружен исходный префаб подписей: "+path);
                var root=PrefabUtility.LoadPrefabContents(path);
                bool changed=false;
                try
                {
                    prefabs++;
                    var dynamicTexts=RuntimeButtonLabels(root).ToHashSet();
                    foreach(var view in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if(view==null || !view.GetType().Name.EndsWith("View",StringComparison.Ordinal))continue;
                        using var serialized=new SerializedObject(view);
                        var property=serialized.GetIterator();
                        while(property.NextVisible(true))
                            if(property.propertyType==SerializedPropertyType.ObjectReference && property.objectReferenceValue is Text text)
                                dynamicTexts.Add(text);
                    }
                    var inputTexts=root.GetComponentsInChildren<InputField>(true).Where(field=>field.textComponent!=null).Select(field=>field.textComponent).ToHashSet();
                    foreach(var text in root.GetComponentsInChildren<Text>(true))
                    {
                        if(inputTexts.Contains(text)){input++;continue;}
                        if(dynamicTexts.Contains(text)){dynamic++;continue;}
                        if(!HasRussian(text.text))continue;
                        var source=PersistentText(root.transform,assetRoot.transform,text);
                        if(source==null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string _,out long fileId) || fileId==0)
                            throw new InvalidOperationException("Не найден устойчивый ID подписи префаба: "+path+", text="+text.name);
                        string key="prefab."+AssetDatabase.AssetPathToGUID(path)+"."+fileId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if(records.TryGetValue(key,out var previous) && (string)previous["russian"]!=text.text)
                            throw new InvalidOperationException("У разных подписей совпал ID: "+key+", prefab="+path+", text="+text.name);
                        records[key]=new JObject{["key"]=key,["russian"]=text.text,["kind"]="text",["registered"]=true};
                        captions++;
                        var binding=text.GetComponent<LocalizedUiText>();
                        if(binding==null){binding=text.gameObject.AddComponent<LocalizedUiText>();changed=true;bindings++;}
                        if(binding.SourceKey!=key || binding.RussianSource!=text.text)
                        {binding.SetSource(key,text.text);EditorUtility.SetDirty(binding);changed=true;}
                    }
                    if(changed)PrefabUtility.SaveAsPrefabAsset(root,path);
                }
                finally {PrefabUtility.UnloadPrefabContents(root);}
            }
            Debug.Log($"Локализация префабов: префабов={prefabs}, статических подписей={captions}, новых привязок={bindings}, динамических Text исключено={dynamic}, полей ввода исключено={input}.");
            return records.Values.ToArray();
        }
        private static Text PersistentText(Transform contentRoot,Transform assetRoot,Text text)
        {
            // Prefab contents are isolated scene objects: source links are not guaranteed there.
            // Correlate with the persistent asset by the exact sibling/component index path.
            var path=new Stack<int>();
            for(var current=text.transform;current!=contentRoot;current=current.parent)
            {
                if(current==null)throw new InvalidOperationException("Подпись находится вне загруженного префаба: "+text.name);
                path.Push(current.GetSiblingIndex());
            }
            var persistent=assetRoot;
            while(path.Count>0)
            {
                int index=path.Pop();
                if(index>=persistent.childCount)throw new InvalidOperationException("Структура префаба не совпала при поиске ID подписи: "+text.name);
                persistent=persistent.GetChild(index);
            }
            int component=Array.IndexOf(text.GetComponents<Text>(),text);
            var candidates=persistent.GetComponents<Text>();
            if(component<0 || component>=candidates.Length)throw new InvalidOperationException("Компоненты подписи префаба не совпали: "+text.name);
            return candidates[component];
        }
        private static bool HasRussian(string text)=>!string.IsNullOrWhiteSpace(text) && text.Any(c=>c>='А' && c<='я' || c is 'ё' or 'Ё');
    }
}
