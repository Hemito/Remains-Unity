using System;
using System.IO;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    internal static class StableResidentAuthoring
    {
        // text_tw.xml contains only the neutral child lines. Translate the Russian
        // groups with the Chinese 1.04 terminology, preserving any later source entries.
        internal static void CompleteTraditionalChinese(UnityEngine.Localization.Tables.StringTable table)
        {
            void Supply(bool child,bool greeting,string lines)
            {
                string[] values=lines.Split('|');
                if(values.Length!=StableResidentSpeech.Count(child,greeting,"zh-Hant"))
                    throw new InvalidDataException("Неверное число реплик жителей Стойла Пи для zh-Hant.");
                for(int i=0;i<values.Length;i++)
                {
                    string key=StableResidentSpeech.Key(child,greeting,i);
                    if(table.GetEntry(key)==null)table.AddEntry(key,values[i]);
                }
            }
            Supply(false,false,"回去工作吧|這面牆該重新粉刷了|我的螺絲起子呢？|這下該怎麼辦…|哎呀…|一切照舊？|你什麼時候值班？|午餐時間照常？|真是受夠了…|這地方真爛…|電線在冒火花…|他媽的，又過了一天…|這該死的生活…|媽的…|現在怎麼辦？|真是受夠這一切了…|跟平常一樣…|是啊…|那你還想怎樣？|他們又來了…|這裡好臭！|我怎麼了？|有東西滴到我頭上了|還好你在這裡，沒在外面|實驗成功了|這裡又發霉了|那破玩意兒跑哪兒去了？|我討厭打掃|我的嗶嗶小馬又當機了|就是啊！|我覺得有點不舒服");
            Supply(false,true,"喔，@lp，好久不見！|好久不見，@lp！|@lp，好久沒看到你了|最近怎麼樣，@lp？|嗨，@lp，已經回來啦？|回來了，@lp？|上面怎麼樣？|聽說外面到處都是怪物和輻射，是真的嗎？|看到怪物了嗎？|喔…@lp 又來了…|哇！|瞧瞧你這副模樣！|你上次洗澡是什麼時候？|你好！|嗨，@lp|最近如何，@lp？|你什麼時候還我錢？|我的嗶嗶小馬又壞了，能幫我修嗎？|哎喲！|外面大家都穿這樣嗎？|你那些東西還要嗎？|我就知道你會回來…|這不是第 25 號天選者嗎！|有薇薇的消息嗎？|已經回來啦？|來開派對吧？|進來喝一杯吧！");
            Supply(true,true,"哇！|快來！快來看！|我什麼都沒做！|它本來就是壞的！|你好，@lp|嘿！|好無聊啊…|都是他做的！|我只是站在這裡而已");
        }

        // FFDec 26.3.0, supplied pfeUI.swf, sprite 3614 at 2x.
        // The parent timeline 3615 scales the child to 0.54663086 in Y.
        public static void Generate()
        {
            if(!Application.isBatchMode || UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null)
                throw new InvalidOperationException("Для подготовки жителей требуется отдельный пакетный редактор.");
            var variants=new Sprite[StableResidents.Frames];
            for(int i=0;i<variants.Length;i++)
            {
                string path=$"Assets/Remains/Art/PiResidents/Pi{i+1:D2}.png";
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                if(!importer)throw new FileNotFoundException(path);
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Single;
                importer.npotScale=TextureImporterNPOTScale.None;
                importer.spritePixelsPerUnit=100f/.54663086f;
                importer.alphaIsTransparency=true;
                importer.mipmapEnabled=false;
                importer.textureCompression=TextureImporterCompression.Uncompressed;
                var settings=new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment=(int)SpriteAlignment.BottomCenter;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
                variants[i]=AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            var actor=new GameObject("Житель Стойла Пи");
            try
            {
                actor.layer=ExplorationMemory.ActorLayer;
                var body=actor.AddComponent<SpriteRenderer>();
                body.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Remains/Art/CampaignCast/Cast.mat");
                body.sortingOrder=RoomTerrainView.FrontSpriteOrder+1;
                var host=new GameObject("Речь",typeof(RectTransform),typeof(Canvas));
                host.layer=ExplorationMemory.ActorLayer;
                host.transform.SetParent(actor.transform,false);
                host.transform.localPosition=Vector3.up*2.2f;
                host.transform.localScale=Vector3.one*.01f;
                var label=new GameObject("Реплика",typeof(RectTransform),typeof(Text),typeof(Outline));
                label.layer=ExplorationMemory.ActorLayer;
                var text=label.GetComponent<Text>();
                var rect=text.rectTransform;
                rect.SetParent(host.transform,false);
                rect.sizeDelta=new Vector2(620,140);
                rect.pivot=new Vector2(.5f,0);
                var canvas=host.GetComponent<Canvas>();
                canvas.renderMode=RenderMode.WorldSpace;
                canvas.sortingOrder=31000;
                text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.fontSize=28;
                text.alignment=TextAnchor.LowerCenter;
                text.supportRichText=false;
                text.raycastTarget=false;
                text.verticalOverflow=VerticalWrapMode.Overflow;
                label.GetComponent<Outline>().effectColor=Color.black;
                label.SetActive(false);
                actor.AddComponent<StableResidentView>().Configure(body,variants,text);
                string target="Assets/Remains/Resources/"+StableResidentView.Resource+".prefab";
                if(!PrefabUtility.SaveAsPrefabAsset(actor,target))throw new IOException(target);
            }
            finally{UnityEngine.Object.DestroyImmediate(actor);}
            Debug.Log("StableResidentAuthoring PASS "+variants.Length);
        }
    }
}
