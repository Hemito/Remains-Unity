using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    // pfeUI visualScene, symbol 951. Shape 949 behind the dynamic text field 950.
    public static class CampaignEndingAuthoring
    {
        public static void Build()
        {
            const string path="Assets/Remains/Resources/"+CampaignEndingView.AssetKey+".prefab";
            var root=Node("Эпилог",null,0,0,0,0);
            try
            {
                root.anchorMin=Vector2.zero;root.anchorMax=Vector2.one;root.offsetMin=root.offsetMax=Vector2.zero;
                var view=root.gameObject.AddComponent<CampaignEndingView>();
                view.Shade=root.gameObject.AddComponent<CanvasGroup>();
                root.gameObject.AddComponent<Image>().color=Color.black;
                var page=Node("Стойло Пи",root,0,0,1280,667);
                view.Page=page.gameObject.AddComponent<CanvasGroup>();
                page.gameObject.AddComponent<RawImage>().texture=AssetDatabase.LoadAssetAtPath<Texture2D>(
                    "Assets/Remains/Art/CampaignFall/Ending.png");
                var window=Node("Область чтения",page,0,32,1040,554);
                window.gameObject.AddComponent<Image>().color=Color.clear;
                window.gameObject.AddComponent<RectMask2D>();
                view.Scroll=window.gameObject.AddComponent<ScrollRect>();
                var text=Node("Текст",window,0,0,1040,554);
                text.anchorMin=text.anchorMax=text.pivot=new Vector2(.5f,1);
                text.anchoredPosition=Vector2.zero;
                view.Story=Label(text,19,TextAnchor.UpperLeft);
                view.Scroll.content=text;
                view.Scroll.horizontal=false;
                view.Scroll.inertia=false;
                view.Scroll.scrollSensitivity=55;
                view.Scroll.movementType=ScrollRect.MovementType.Clamped;
                var track=Node("Прокрутка",page,550,32,12,554);
                track.gameObject.AddComponent<Image>().color=new Color(.025f,.12f,.1f);
                var thumb=Node("Ползунок",track,0,0,0,0).gameObject.AddComponent<Image>();
                thumb.color=new Color(.2f,.72f,.45f);
                var bar=track.gameObject.AddComponent<Scrollbar>();
                bar.direction=Scrollbar.Direction.BottomToTop;
                bar.handleRect=thumb.rectTransform;bar.targetGraphic=thumb;
                view.Scroll.verticalScrollbar=bar;
                var button=Node("Продолжить",page,0,-286,304,50);
                var plate=button.gameObject.AddComponent<Image>();
                plate.color=new Color(.03f,.23f,.16f);
                view.Continue=button.gameObject.AddComponent<Button>();
                view.Continue.targetGraphic=plate;
                view.Caption=Label(Node("Подпись",button,0,0,296,48),22,TextAnchor.MiddleCenter);
                view.Caption.resizeTextForBestFit=true;
                view.Caption.resizeTextMinSize=14;view.Caption.resizeTextMaxSize=22;
                view.DefeatArt=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Remains/Art/CampaignFall/Defeat.png");
                view.GoodMusic=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Remains/Art/CampaignFall/music_fall_2.mp3");
                view.Validate();
                root.gameObject.SetActive(false);
                if(!PrefabUtility.SaveAsPrefabAsset(root.gameObject,path))throw new InvalidOperationException("Не сохранён "+path);
            }
            finally{UnityEngine.Object.DestroyImmediate(root.gameObject);}
            Check();
        }
        private static RectTransform Node(string name,Transform parent,float x,float y,float width,float height)
        {
            var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            if(parent)rect.SetParent(parent,false);
            rect.sizeDelta=new Vector2(width,height);rect.anchoredPosition=new Vector2(x,y);
            return rect;
        }
        private static Text Label(RectTransform node,int size,TextAnchor anchor)
        {
            var text=node.gameObject.AddComponent<Text>();
            text.fontSize=size;text.alignment=anchor;
            text.raycastTarget=false;text.supportRichText=false;
            text.color=new Color(0,1,.6f);
            return text;
        }
        public static void Check()
        {
            var prefab=GameAssets.Load<GameObject>(CampaignEndingView.AssetKey);
            if(!prefab || !prefab.TryGetComponent<CampaignEndingView>(out var scene) || prefab.activeSelf ||
                CampaignFinal.GoodEnding(69) || !CampaignFinal.GoodEnding(70))
                throw new InvalidOperationException("Неверная граница репутации или префаб "+CampaignEndingView.AssetKey);
            scene.Validate();
            Debug.Log("Campaign endgame prefab PASS");
        }
    }
}
