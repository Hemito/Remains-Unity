using System;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    // DLC/pfeUI.swf hpbarboss 4518, shapes 4515 and 4517 exported at 2x.
    public static class BossBarAuthoring
    {
        public static void Build()
        {
            const string path="Assets/Remains/Resources/Presentation/CombatHud.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view=root.GetComponent<CombatHudView>();
                if(!view)throw new InvalidOperationException("Нет CombatHudView в "+path);
                view.BossFill=Layer(view.BossFill,"Здоровье босса","Fill",400,12);
                view.BossFrame=Layer(view.BossFrame,"Рамка здоровья босса","Frame",401,13);
                view.Validate();
                if(!PrefabUtility.SaveAsPrefabAsset(root,path))throw new InvalidOperationException("Не сохранён "+path);
                RawImage Layer(RawImage image,string title,string part,int width,int height)
                {
                    string asset="Assets/Remains/Art/BossBar"+part+".png";
                    var importer=AssetImporter.GetAtPath(asset) as TextureImporter;
                    if(!importer)throw new InvalidOperationException("Отсутствует "+asset);
                    importer.npotScale=TextureImporterNPOTScale.None;
                    importer.textureCompression=TextureImporterCompression.Uncompressed;
                    importer.mipmapEnabled=false;
                    importer.wrapMode=TextureWrapMode.Clamp;
                    importer.SaveAndReimport();
                    var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(asset);
                    if(!texture || texture.width!=width*2 || texture.height!=height*2)
                        throw new InvalidOperationException("Неверное разрешение "+asset);
                    if(!image)
                    {
                        image=new GameObject(title,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
                        image.transform.SetParent(root.transform,false);
                    }
                    var rect=image.rectTransform;
                    rect.anchorMin=rect.anchorMax=new Vector2(.5f,1);
                    rect.pivot=new Vector2(.5f,.5f);
                    rect.anchoredPosition=new Vector2(0,-71.25f);
                    rect.sizeDelta=new Vector2(width,height);
                    image.texture=texture;
                    image.raycastTarget=image.enabled=false;
                    return image;
                }
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
            CombatHudPrefabChecks.RunBatch();
        }
    }
}
