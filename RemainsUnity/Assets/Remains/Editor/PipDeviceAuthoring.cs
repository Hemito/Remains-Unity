using System;
using System.Linq;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // One-time authoring. Positions on the case are in InventoryWindow canvas units.
    public static class PipDeviceAuthoring
    {
        private const string Path="Assets/Remains/Resources/Presentation/";
        private static void Place(Component c,float x,float y,float width,float height)=>
            HudElements.Rect((RectTransform)c.transform,new Vector2(x,-y),new Vector2(width,height));
        private static RectTransform Box(Transform parent,string name,float x,float y,float w,float h)
        {
            var root=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent,false);Place(root,x,y,w,h);return root;
        }
        private static Text Label(Transform parent,Text template,string name,float x,float y,float w,float h,int font=16)
        {
            var t=Object.Instantiate(template,parent,false);
            LocalizationPrefabAuthoring.ClearCopiedBinding(t);
            t.gameObject.SetActive(true);t.name=name;t.text="";t.raycastTarget=false;
            t.alignment=TextAnchor.MiddleCenter;t.fontSize=font;t.resizeTextForBestFit=true;
            t.resizeTextMinSize=9;t.resizeTextMaxSize=font;t.supportRichText=false;
            t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Truncate;
            t.color=new Color(.32f,1,.76f);Place(t,x,y,w,h);return t;
        }
        private static Text Caption(Button b)=>b.GetComponentInChildren<Text>(true);
        private static void Tab(Button b,int index)
        {
            Place(b,18+index*157,15,151,31);Place(Caption(b),2,1,147,29);
        }

        public static void Run()
        {
            string path=Path+"PersonalInventory.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var v=root.GetComponent<PersonalInventoryView>();
                bool changed=!v.Device || v.Categories.Length==5 || v.Status.Gauges==null || v.Status.Gauges.Length==0;
                if(!v.Device)
                {
                    v.Device=root.AddComponent<PipDeviceView>();
                    BuildCase(v);BuildInformation(v);BuildRows(v);
                }
                if(v.Categories.Length==5)Refine(v);
                if(v.Status.Gauges==null || v.Status.Gauges.Length==0)BuildGauges(v);
                if(AlignCase(v) || changed)
                {
                    v.Validate();
                    PrefabUtility.SaveAsPrefabAsset(root,path,out bool saved);
                    if(!saved)throw new InvalidOperationException("Не сохранён префаб ПипБака.");
                }
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
            AssetDatabase.LoadAssetAtPath<InventoryWindowView>(Path+"InventoryWindow.prefab").Validate();
            int first=0;
            if(PipRoller.Move(19,11,2,12,ref first)!=13 || first!=2 ||
                PipRoller.Move(19,13,-30,12,ref first)!=0 || first!=0)
                throw new InvalidOperationException("Неверный шаг барабана.");
            InventoryItemActionChecks.CheckStatusLanguages();
            WeaponInventoryUiChecks.Run();
            InventoryItemActionChecks.RenderDevice();
            Debug.Log("PipDevice PASS");
        }
        private static void BuildGauges(PersonalInventoryView v)
        {
            var status=v.Status;
            status.Gauges=new PipSkillGauge[status.Rows.Length];
            status.Ranks=new Text[status.Rows.Length];
            for(int i=0;i<status.Rows.Length;i++)
            {
                var parent=status.Rows[i].transform;
                var gauge=Box(parent,"Шкала",231,6,104,13);
                gauge.gameObject.AddComponent<CanvasRenderer>();
                var bar=status.Gauges[i]=gauge.gameObject.AddComponent<PipSkillGauge>();
                bar.raycastTarget=false;bar.color=new Color(.32f,1,.76f);
                status.Ranks[i]=Label(parent,v.ActionStatus,"Уровень",339,0,78,25,14);
            }
        }
        private static bool AlignCase(PersonalInventoryView v)
        {
            // Mirror the unlit half of the same housing across the baked halo.
            var cover=v.Device.Lamps[0].transform.parent.Cast<Transform>()
                .Single(t=>t.name=="Левая линза").GetComponent<RawImage>();
            var uv=new Rect(664f/1260,1-638f/648.92706f,-82f/1260,98f/648.92706f);
            var key=v.Device.Headers[0];
            if(cover.uvRect==uv && cover.rectTransform.sizeDelta==new Vector2(82,98) &&
                key.rectTransform.sizeDelta.x==52)return false;
            // The Japanese caption spans the key and adjacent item icon.
            Place(key,16,94,52,20);
            Place(cover,469,540,82,98);
            cover.uvRect=uv;
            return true;
        }
        private static void Refine(PersonalInventoryView v)
        {
            var d=v.Device;
            var other=Object.Instantiate(v.Categories[(int)InventoryCategory.Items],v.Items.transform,false);
            other.name="Категория · Прочее";
            v.Categories=v.Categories.Append(other).ToArray();
            int col=0;
            foreach(var category in new[]{InventoryCategory.All,InventoryCategory.Weapons,InventoryCategory.Armor,
                InventoryCategory.Items,InventoryCategory.Other,InventoryCategory.Ammunition})
            {
                var tab=v.Categories[(int)category];
                Place(tab,16+col++*132,15,127,31);Place(Caption(tab),2,1,123,29);
                if(category!=InventoryCategory.All)
                {
                    LocalizationPrefabAuthoring.ClearCopiedBinding(Caption(tab));
                    Caption(tab).text="";
                }
            }
            foreach(var row in v.Rows.Concat(v.Status.Rows).Concat(d.Rows))
            {
                row.image.sprite=null;row.image.type=Image.Type.Simple;
                row.image.color=Color.white;row.gameObject.AddComponent<PipRowFrame>();
            }
            foreach(var lamp in d.Lamps)lamp.gameObject.AddComponent<PipLamp>();
            foreach(var button in new[]{v.OpenStatus,v.Status.Inventory,d.Information})
            {
                var label=Caption(button);
                label.resizeTextForBestFit=true;label.fontSize=12;label.resizeTextMaxSize=12;
                label.color=new Color(.65f,1,.75f);
                button.targetGraphic=label;
                var c=button.colors;
                c.normalColor=Color.clear;c.disabledColor=Color.clear;
                c.highlightedColor=Color.white;c.selectedColor=Color.clear;c.pressedColor=Color.white;
                button.colors=c;
            }
        }
        private static void BuildCase(PersonalInventoryView v)
        {
            var d=v.Device;
            var shell=AssetDatabase.LoadAssetAtPath<InventoryWindowView>(Path+"InventoryWindow.prefab");
            var host=(RectTransform)shell.Personal.transform;
            var art=shell.GetComponent<Image>().sprite.texture;
            var size=((RectTransform)shell.transform).sizeDelta;
            var frame=Box(v.transform,"Корпус",0,0,size.x,size.y);
            frame.localScale=Vector3.one/host.localScale.x;
            frame.anchoredPosition=-host.anchoredPosition/host.localScale.x;
            RawImage Patch(Transform parent,string name,float x,float y,float w,float h,float fromX,float fromY)
            {
                var raw=Box(parent,name,x,y,w,h).gameObject.AddComponent<RawImage>();
                raw.texture=art;raw.raycastTarget=false;
                raw.uvRect=new Rect(fromX/size.x,1-(fromY+h)/size.y,w/size.x,h/size.y);
                return raw;
            }
            var roller=Box(frame,"Барабан",134,253,43,173).gameObject;
            var touch=roller.AddComponent<Image>();touch.color=Color.clear;
            d.Roller=roller.AddComponent<PipRoller>();
            var clip=Box(roller.transform,"Окно",10,35,20,103);
            clip.gameObject.AddComponent<RectMask2D>();
            var tread=Patch(clip,"Рёбра",0,0,20,123,144,278);
            tread.rectTransform.pivot=new Vector2(.5f,.5f);
            tread.rectTransform.anchorMin=tread.rectTransform.anchorMax=new Vector2(.5f,.5f);
            tread.rectTransform.anchoredPosition=Vector2.zero;d.Roller.Tread=tread;
            // The first glow is baked into the shell. Use the same shell's unlit lens beneath it.
            Patch(frame,"Левая линза",493,554,51,58,589,554);
            d.Information=Object.Instantiate(v.OpenStatus,frame,false);
            d.Information.name="Информация";LocalizationPrefabAuthoring.ClearCopiedBinding(Caption(d.Information));
            var buttons=new[]{v.OpenStatus,v.Status.Inventory,d.Information};
            d.Lamps=new RawImage[3];
            float[] centers={518,568,615};
            for(int i=0;i<3;i++)
            {
                float x=centers[i];
                d.Lamps[i]=Patch(frame,"Свечение "+i,x-23,558,46,48,495,558);
                d.Lamps[i].enabled=i==1;
                var b=buttons[i];b.transform.SetParent(frame,false);
                Place(b,x-23,558,46,48);b.image.color=Color.clear;
                var t=Caption(b);t.raycastTarget=false;
                Place(t,(i-1)*41-21,47,88,21);t.resizeTextMinSize=8;t.resizeTextMaxSize=13;
                t.text=i==2?"Информация":t.text;
            }
            d.Section=Label(v.transform,v.ActionStatus,"Раздел",285,486,325,27,17);
            var side=Box(frame,"Показатели",949,157,110,319);
            var panel=side.gameObject.AddComponent<Image>();panel.color=new Color(.005f,.045f,.032f,.97f);panel.raycastTarget=false;
            d.Meters=new Text[9];d.Values=new Text[9];
            for(int i=0;i<9;i++)
            {
                int y=5+i*33+(i>=6?10:0);
                var strip=Box(side,"Показатель "+i,3,y,104,31);
                var bg=strip.gameObject.AddComponent<Image>();bg.color=new Color(0,.12f,.09f,.75f);bg.raycastTarget=false;
                d.Meters[i]=Label(strip,v.ActionStatus,"Подпись",1,0,102,14,12);
                d.Values[i]=Label(strip,v.ActionStatus,"Значение",1,13,102,18,16);
                d.Values[i].color=i==8?Color.yellow:new Color(.65f,1,.8f);
            }
        }
        private static void BuildInformation(PersonalInventoryView v)
        {
            var d=v.Device;var page=Box(v.transform,"Информация",0,0,820,530);
            d.Info=page.gameObject;
            d.Tabs=v.Status.Tabs.Select(t=>Object.Instantiate(t,page,false)).ToArray();
            string[] names={"Карта","Задания","Мир","Записи","Противники"};
            for(int i=0;i<5;i++)
            {
                var b=d.Tabs[i];b.name=names[i];Tab(b,i);
                LocalizationPrefabAuthoring.ClearCopiedBinding(Caption(b));Caption(b).text=names[i];
            }
            d.Map=Box(page,"Исследованная область",20,64,776,390).gameObject.AddComponent<RawImage>();
            d.Map.raycastTarget=false;
            var map=AssetDatabase.LoadAssetAtPath<WorldMapView>(Path+"WorldMap.prefab").Map;
            d.World=Box(page,"Карта мира",469,75,324,345).gameObject.AddComponent<Image>();
            d.World.sprite=map.sprite;d.World.preserveAspect=true;d.World.raycastTarget=false;
            d.Message=Label(page,v.ActionStatus,"Сообщение",24,72,750,50,20);
            d.Rows=new Button[12];
            for(int i=0;i<12;i++)
            {
                var b=d.Rows[i]=Object.Instantiate(v.Status.Rows[0],page,false);
                Place(b,20,72+i*31,420,28);Place(Caption(b),8,0,404,28);
            }
            d.Body=Object.Instantiate(v.Status.Description,page,false);
            d.List=Object.Instantiate(v.Status.ListScroll,page,false);
            Place(d.List,444,72,14,370);
            page.gameObject.SetActive(false);
        }
        private static void BuildRows(PersonalInventoryView v)
        {
            var d=v.Device;
            for(int i=0;i<5;i++){Tab(v.Status.Tabs[i],i);Tab(v.Categories[i],i);}
            var rows=v.Rows.ToList();var icons=v.Icons.ToList();var stats=v.Status.Rows.ToList();
            while(rows.Count<12)
            {
                var copy=Object.Instantiate(rows[0],v.Items.transform,false);
                copy.name="Предмет "+rows.Count;
                icons.Add(copy.GetComponentsInChildren<Image>(true).Single(image=>image.transform!=copy.transform));
                rows.Add(copy);
                stats.Add(Object.Instantiate(stats[0],v.Status.transform,false));
            }
            v.Rows=rows.ToArray();v.Icons=icons.ToArray();v.Status.Rows=stats.ToArray();
            d.Headers=new Text[4];
            float[] x={16,69,269,327},width={52,198,55,110};
            for(int i=0;i<4;i++)d.Headers[i]=Label(v.Items.transform,v.ActionStatus,"Колонка "+i,x[i],94,width[i],20,14);
            d.Headers[1].alignment=TextAnchor.MiddleLeft;
            d.Keys=new Text[rows.Count];d.Condition=new Text[rows.Count];d.Ammo=new Text[rows.Count];
            for(int i=0;i<rows.Count;i++)
            {
                var b=rows[i];Place(b,20,115+i*26,420,25);
                Place(icons[i],26,2,21,21);
                var t=Caption(b);Place(t,49,0,199,25);t.fontSize=16;
                d.Keys[i]=Label(b.transform,v.ActionStatus,"Клавиша",0,0,26,25,13);
                d.Keys[i].color=Color.yellow;
                d.Condition[i]=Label(b.transform,v.ActionStatus,"Прочность",249,0,55,25,15);
                d.Ammo[i]=Label(b.transform,v.ActionStatus,"Боеприпасы",307,0,110,25,14);
                Place(stats[i],20,112+i*26,420,25);Place(Caption(stats[i]),8,0,404,25);
            }
        }
    }
}
