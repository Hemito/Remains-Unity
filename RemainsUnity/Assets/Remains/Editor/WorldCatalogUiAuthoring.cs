using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Remains.Presentation;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;
using UnityEngine.UI;

namespace Remains.Editor
{
    public static class WorldCatalogUiAuthoring
    {
        public static void InstallBatch()
        {
            try {Install();LocalizationOwnAuthoring.ValidateCoverage();WorldPickerRender.Render();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Install()
        {
            const string path="Assets/Remains/Resources/Presentation/WorldPicker.prefab";
            RegisterStrings();LocalizationOwnAuthoring.Apply();
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view=root.GetComponent<WorldPickerView>();
                if(view.Refresh==null) {view.Refresh=UnityEngine.Object.Instantiate(view.Close,view.Close.transform.parent,false);view.Refresh.name="Обновить список миров";}
                var panel=view.Choices[0].transform.parent.GetComponent<RectTransform>();panel.sizeDelta=new Vector2(panel.sizeDelta.x,675);
                foreach(var rect in new[]{view.Previous.GetComponent<RectTransform>(),view.Next.GetComponent<RectTransform>(),view.Page.rectTransform,view.Close.GetComponent<RectTransform>()})
                    rect.anchoredPosition=new Vector2(rect.anchoredPosition.x,-615);
                var refresh=view.Refresh.GetComponent<RectTransform>();refresh.anchorMin=refresh.anchorMax=refresh.pivot=new Vector2(0,1);
                refresh.anchoredPosition=new Vector2(20,-565);refresh.sizeDelta=new Vector2(290,40);
                var label=view.Refresh.GetComponentInChildren<Text>(true);
                var binding=label.GetComponent<LocalizedUiText>()??label.gameObject.AddComponent<LocalizedUiText>();
                binding.SetSource("worlds.catalog.refresh","Обновить список");label.text="Обновить список";
                label.alignment=TextAnchor.MiddleCenter;label.rectTransform.anchorMin=Vector2.zero;label.rectTransform.anchorMax=Vector2.one;
                label.rectTransform.offsetMin=new Vector2(6,2);label.rectTransform.offsetMax=new Vector2(-6,-2);
                view.Refresh.onClick.RemoveAllListeners();
                view.Validate();PrefabUtility.SaveAsPrefabAsset(root,path);AssetDatabase.SaveAssets();
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
        }
        public static void RegisterStrings()
        {
            var data=JObject.Parse(File.ReadAllText("Assets/Remains/Editor/LocalizationOwnCatalog.json"));
            var collection=LocalizationEditorSettings.GetStringTableCollection("Remains.UI");
            var russian=(StringTable)collection.GetTable("ru");
            foreach(var entry in (JArray)data["entries"]) russian.AddEntry((string)entry["key"],(string)entry["russian"]);
            EditorUtility.SetDirty(russian);EditorUtility.SetDirty(collection.SharedData);
        }
    }
}
