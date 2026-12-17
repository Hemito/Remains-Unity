using System;
using System.Linq;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    public static class CharacterStatusAuthoring
    {
        private const string Path="Assets/Remains/Resources/Presentation/PersonalInventory.prefab";
        public static void Run()
        {
            var root=PrefabUtility.LoadPrefabContents(Path);
            try
            {
                var v=root.GetComponent<PersonalInventoryView>();
                if(!v.Status)
                {
                    Build(v);
                    v.Validate();
                    PrefabUtility.SaveAsPrefabAsset(root,Path);
                }
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
            InventoryItemActionChecks.CheckPlaytestLabels();
        }
        private static RectTransform Group(Transform parent,string name)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            return rect;
        }
        private static void Place(Component c,float x,float y,float w,float h)=>
            HudElements.Rect((RectTransform)c.transform,new Vector2(x,-y),new Vector2(w,h));

        private static void Build(PersonalInventoryView v)
        {
            var root=v.transform;
            // Remove only the two legacy tab clones on this prefab.
            foreach(var name in new[]{"Вкладка · Навык","Вкладка · Способность"})
                Object.DestroyImmediate(root.Cast<Transform>().Single(c=>c.name==name && c.GetComponent<Button>()).gameObject);
            var items=Group(root,"Предметы и рецепты");
            v.Items=items.gameObject;
            foreach(var child in root.Cast<Transform>().ToArray())
                if(child!=items && child!=v.Portrait.transform)child.SetParent(items,false);
            var page=Group(root,"Статус");
            var status=v.Status=page.gameObject.AddComponent<CharacterStatusView>();
            Button ButtonAt(Transform parent,string label,float x,float y,float w,float h)
            {
                var b=Object.Instantiate(v.Categories[0],parent,false);
                b.name=label;Place(b,x,y,w,h);
                var t=b.GetComponentInChildren<Text>(true);
                LocalizationPrefabAuthoring.ClearCopiedBinding(t);
                Place(t,4,1,w-8,h-2);t.text=label;t.fontSize=16;
                t.resizeTextForBestFit=true;t.resizeTextMinSize=10;t.resizeTextMaxSize=16;
                t.supportRichText=false;
                return b;
            }
            v.OpenStatus=ButtonAt(items,"Статус",595,18,195,28);
            status.Inventory=ButtonAt(page,"Инвентарь",595,18,195,28);
            string[] tabs={"Главное","Навыки","Способности","Эффекты","Здоровье"};
            status.Tabs=tabs.Select((label,i)=>ButtonAt(page,label,20+i*112,18,108,28)).ToArray();
            status.Rows=new Button[v.Rows.Length];
            for(int i=0;i<status.Rows.Length;i++)
            {
                var row=status.Rows[i]=ButtonAt(page,"Строка "+i,20,112+i*40,420,36);
                var text=row.GetComponentInChildren<Text>(true);
                text.alignment=TextAnchor.MiddleLeft;Place(text,14,1,396,34);
                text.resizeTextMaxSize=18;text.text="";
            }
            status.ListScroll=Object.Instantiate(v.Scrollbar,page,false);
            status.Description=Object.Instantiate(v.Description,page,false);
            Place(status.Description,468,112,322,246);
            Place(status.Description.Viewport,0,0,302,246);
            Place(status.Description.Scrollbar,308,0,14,246);
            status.Description.Content.text="";
            status.Purchase=ButtonAt(page,"Выбрать",468,382,322,42);
            status.Header=Object.Instantiate(v.ActionStatus,page,false);
            status.Summary=Object.Instantiate(v.ActionStatus,page,false);
            Place(status.Header,20,54,420,50);Place(status.Summary,468,54,322,50);
            foreach(var text in new[]{status.Header,status.Summary})
            {
                text.text="";text.resizeTextForBestFit=true;text.resizeTextMinSize=12;text.resizeTextMaxSize=18;
                text.supportRichText=false;text.alignment=TextAnchor.MiddleLeft;
            }
            page.gameObject.SetActive(false);
        }
    }
}
