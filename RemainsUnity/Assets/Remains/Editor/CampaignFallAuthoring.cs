using System;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Remains.Editor
{
    public static class CampaignFallAuthoring
    {
        public static void Build()
        {
            const string path="Assets/Remains/Resources/"+CampaignFall.AssetKey+".prefab";
            T Load<T>(string file) where T:UnityEngine.Object=>
                AssetDatabase.LoadAssetAtPath<T>("Assets/Remains/Art/CampaignFall/"+file);
            var go=new GameObject("Падение",typeof(RectTransform),typeof(Image));
            try
            {
                var rect=(RectTransform)go.transform;
                rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
                go.GetComponent<Image>().color=Color.black;
                var fall=go.AddComponent<CampaignFall>();
                fall.Player=go.AddComponent<VideoPlayer>();
                fall.Player.playOnAwake=false;
                fall.Player.renderMode=VideoRenderMode.APIOnly;
                fall.Player.audioOutputMode=VideoAudioOutputMode.None;
                fall.Player.timeUpdateMode=VideoTimeUpdateMode.UnscaledGameTime;
                fall.Player.waitForFirstFrame=true;
                var screen=new GameObject("Кадр",typeof(RectTransform),typeof(RawImage));
                screen.transform.SetParent(rect,false);
                var fit=screen.AddComponent<AspectRatioFitter>();
                fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;
                fit.aspectRatio=1920f/1000;
                fall.Screen=screen.GetComponent<RawImage>();
                fall.Screen.raycastTarget=false;fall.Screen.enabled=false;
                fall.Escape=Load<VideoClip>("Escape.mp4");
                fall.Ship=Load<VideoClip>("Ship.mp4");
                fall.Rescue=Load<VideoClip>("Rescue.mp4");
                fall.Descent=Load<VideoClip>("Descent.mp4");
                fall.First=Load<AudioClip>("music_fall_1.mp3");
                fall.Second=Load<AudioClip>("music_fall_2.mp3");
                fall.Validate();
                go.SetActive(false);
                if(!PrefabUtility.SaveAsPrefabAsset(go,path))throw new InvalidOperationException("Не сохранён "+path);
            }
            finally{UnityEngine.Object.DestroyImmediate(go);}
            Check();
        }
        public static void Check()
        {
            var prefab=GameAssets.Load<GameObject>(CampaignFall.AssetKey);
            if(!prefab || !prefab.TryGetComponent<CampaignFall>(out var scene) || prefab.activeSelf)
                throw new InvalidOperationException("Нет выключенного префаба "+CampaignFall.AssetKey);
            scene.Validate();
            CombatMusicChecks.Run();
            Debug.Log("Campaign lp_fall prefab PASS");
        }
    }
}
