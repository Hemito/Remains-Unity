using System;
using System.Linq;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    public static class PipDetailsAuthoring
    {
        private const string Path="Assets/Remains/Resources/Presentation/PersonalInventory.prefab";
        private static readonly Color Ink=new(.06f,1,.77f);

        public static void Run()
        {
            var root=PrefabUtility.LoadPrefabContents(Path);
            try
            {
                var v=root.GetComponent<PersonalInventoryView>();
                if(!v.Status.Title)
                {
                    Meters(v.Device);
                    Skills(v);
                    foreach(var b in v.Categories.Concat(v.Device.Tabs).Concat(v.Status.Tabs).Append(v.Status.Purchase))
                    {
                        b.image.sprite=null;b.image.type=Image.Type.Simple;b.image.color=Color.white;
                        b.gameObject.AddComponent<PipRowFrame>();
                        var label=b.GetComponentInChildren<Text>(true);
                        Type(label,16);
                    }
                    foreach(var b in v.Device.Rows)
                        Type(b.GetComponentInChildren<Text>(true),14);
                    foreach(var label in v.Device.Headers.Concat(v.Device.Condition).Concat(v.Device.Ammo))
                        Type(label,14);
                }
                foreach(var b in v.Rows)
                    Type(b.GetComponentInChildren<Text>(true),16);
                PipStatusAtlas.Bind(v.Status);
                v.Status.Layout(false,null);
                foreach(var value in v.Device.Values)
                {
                    value.transform.parent.GetComponent<PipRowFrame>().Edge=new Color(.01f,.43f,.27f,.85f);
                    Type(value,13);
                }
                v.Device.Values[8].color=Color.yellow;
                v.Status.Description.Content.fontSize=14;
                const string path="Assets/Remains/Presentation/PipText.mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!material)
                {
                    var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Remains/Presentation/PipText.shader");
                    if(!shader || ShaderUtil.ShaderHasError(shader))
                        throw new InvalidOperationException("Ошибка шейдера текста ПипБака.");
                    material=new Material(shader);
                    AssetDatabase.CreateAsset(material,path);
                }
                foreach(var label in v.GetComponentsInChildren<Text>(true))label.material=material;
                v.Validate();
                PrefabUtility.SaveAsPrefabAsset(root,Path,out bool saved);
                if(!saved)throw new InvalidOperationException("Не сохранён интерфейс ПипБака.");
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
            AssetDatabase.LoadAssetAtPath<PersonalInventoryView>(Path).Validate();
            InventoryItemActionChecks.RenderDevice();
            InventoryItemActionChecks.CheckStatusLanguages();
            InventoryItemActionChecks.CheckGuestPurchases();
            WeaponInventoryUiChecks.Run();
            Debug.Log("PipDetails PASS");
        }
        internal static Texture2D Source(string name,int width,int height)
        {
            string path="Assets/Remains/Presentation/"+name+".png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Default;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.mipmapEnabled=false;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var asset=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!asset || asset.width!=width || asset.height!=height)
                throw new InvalidOperationException($"ПипБак, неверный размер {path}, нужен {width}×{height}.");
            return asset;
        }
        private static void Place(Component c,float x,float y,float w,float h) =>
            HudElements.Rect((RectTransform)c.transform,new Vector2(x,-y),new Vector2(w,h));
        private static void Type(Text t,int size)
        {
            t.fontStyle=FontStyle.Normal;t.color=Ink;
            t.resizeTextForBestFit=true;t.resizeTextMinSize=9;t.resizeTextMaxSize=t.fontSize=size;
        }
        internal static T Child<T>(Transform parent,string name) where T:Graphic
        {
            var o=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer));
            o.transform.SetParent(parent,false);
            var element=o.AddComponent<T>();element.raycastTarget=false;
            return element;
        }
        private static RawImage Patch(Transform parent,Texture2D source,int x,int y,int w,int h)
        {
            var part=Child<RawImage>(parent,"Иллюстрация");
            part.texture=source;
            part.uvRect=new Rect(x/(float)source.width,1-(y+h)/(float)source.height,w/(float)source.width,h/(float)source.height);
            return part;
        }
        private static void Meters(PipDeviceView d)
        {
            var source=Source("PipMeterArt",213,547);
            var panel=d.Values[0].transform.parent.parent;
            panel.gameObject.AddComponent<PipRowFrame>();
            for(int i=0;i<d.Values.Length;i++)
            {
                var label=d.Meters[i];
                var value=d.Values[i];
                var strip=value.transform.parent.GetComponent<Image>();
                int top=13+i*22+(i>=6?22:0);
                Place(strip,3,top,104,19);
                strip.color=new Color(.14f,.29f,.22f);strip.raycastTarget=true;
                strip.gameObject.AddComponent<PipRowFrame>();
                var icon=Patch(strip.transform,source,24,36+i*30+(i>=6?30:0),21,22);
                Place(icon,2,1,16,17);
                Type(value,12);value.alignment=TextAnchor.MiddleLeft;
                if(i==8)value.color=Color.yellow;
                Place(value,20,0,82,19);
                var hint=Child<Image>(strip.transform,"Подсказка");
                hint.color=new Color(0,.05f,.03f,.98f);
                Place(hint,-174,0,170,22);
                label.transform.SetParent(hint.transform,false);
                Place(label,3,0,164,22);Type(label,14);
                strip.gameObject.AddComponent<PipMeterHint>().Label=label;
                hint.gameObject.SetActive(false);
            }
        }
        private static void Skills(PersonalInventoryView v)
        {
            var s=v.Status;
            var panel=Child<Image>(s.transform,"Рамка");
            panel.transform.SetAsFirstSibling();panel.gameObject.AddComponent<PipRowFrame>();
            Place(panel,10,49,828,465);
            var copy=Object.Instantiate(s.Rows[^1],s.transform,false);
            copy.name="Навык 13";
            s.Rows=s.Rows.Append(copy).ToArray();
            s.Gauges=s.Gauges.Append(copy.GetComponentInChildren<PipSkillGauge>(true)).ToArray();
            s.Ranks=s.Ranks.Append(copy.GetComponentsInChildren<Text>(true).Last()).ToArray();
            s.Input=new PipSkillInput[s.Rows.Length];
            s.RankHeader=Object.Instantiate(s.Header,s.transform,false);
            s.Title=Object.Instantiate(s.Header,s.transform,false);
            s.RankHeader.name="Ранг";s.Title.name="Название";
            s.Title.alignment=s.RankHeader.alignment=TextAnchor.MiddleCenter;
            s.Illustration=Child<RawImage>(s.transform,"Иллюстрация");
            Place(s.Illustration,593,91,178,154);
            Place(s.Header,29,53,177,23);Type(s.Header,14);
            Place(s.RankHeader,210,53,226,23);Type(s.RankHeader,14);
            Place(s.Title,534,57,293,32);Type(s.Title,18);
            Place(s.Summary,26,474,420,32);Type(s.Summary,16);
            Place(s.Purchase,558,471,222,34);
            Place(s.Purchase.GetComponentInChildren<Text>(true),2,1,218,32);
            Place(s.ListScroll,514,78,10,350);
            s.Description.Content.color=Ink;
            s.Description.Content.fontStyle=FontStyle.Normal;
            s.Description.Content.fontSize=16;
            for(int i=0;i<s.Rows.Length;i++)
            {
                var row=s.Rows[i];
                var label=row.GetComponentInChildren<Text>(true);
                s.Input[i]=row.gameObject.AddComponent<PipSkillInput>();
                Place(row,24,78+i*25,485,21);
                Place(label,5,0,176,21);Type(label,14);label.alignment=TextAnchor.MiddleLeft;
                Place(s.Ranks[i],406,0,70,21);Type(s.Ranks[i],14);
                var gauge=s.Gauges[i];gauge.color=Ink;Place(gauge,183,1,220,19);
                float pitch=220f/CharacterProgression.Maximum(false);
                int number=0;
                foreach(int threshold in CharacterProgression.StandardRanks)
                {
                    var digit=Child<Text>(gauge.transform,"Ранг "+(++number));
                    digit.font=label.font;digit.fontSize=12;digit.color=Color.black;
                    digit.alignment=TextAnchor.MiddleCenter;digit.text=number.ToString();
                    Place(digit,(threshold-1)*pitch,0,pitch-1,19);
                }
            }
        }
    }
}
