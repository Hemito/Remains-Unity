using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    public static class LiftAuthoring
    {
        public static void Bake()
        {
            var ui=new HudElements(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var root=ui.Panel(null,"Лифт",Vector2.zero,new Vector2(382,380));
            try
            {
                var rect=(RectTransform)root.transform;
                rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
                var view=root.AddComponent<LiftView>();
                view.Title=ui.Label(rect,"Лифт",new Vector2(22,-12),new Vector2(338,44));
                view.Title.fontSize=24;view.Title.alignment=TextAnchor.MiddleCenter;
                var sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Remains/Resources/Presentation/MainMenuArtwork/button-glow.asset");
                Button Add(string title,int row)
                {
                    var button=ui.Button(rect,title,new Vector2(22,-64-row*58),new Vector2(338,48),()=>{});
                    button.GetComponent<Image>().sprite=sprite;
                    return button;
                }
                view.Floors=new[]{Add("1",0),Add("2",1),Add("3",2)};
                view.Exit=Add("На выход",3);
                view.Close=Add("Закрыть · Esc",4);
                PrefabUtility.SaveAsPrefabAsset(root,"Assets/Remains/Resources/Presentation/Lift.prefab");
            }
            finally{Object.DestroyImmediate(root);}
        }
    }
}
