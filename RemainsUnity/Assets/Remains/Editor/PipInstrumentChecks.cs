using System;
using System.IO;
using Remains.Content;
using Remains.Presentation;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    public static class PipInstrumentChecks
    {
        public static void Run()
        {
            const int size=320;
            var root=new GameObject("Проверка дозиметра");
            var previous=RenderTexture.active;
            var target=new RenderTexture(size,size,24);
            var sheet=new Texture2D(size*4,size,TextureFormat.RGB24,false);
            try
            {
                var camera=root.AddComponent<Camera>();
                camera.transform.position=Vector3.back*10;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.black;
                target.Create();camera.targetTexture=target;
                var canvas=new GameObject("Экран",typeof(RectTransform)).AddComponent<Canvas>();
                canvas.transform.SetParent(root.transform,false);
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;canvas.planeDistance=1;
                var shell=new GameObject("Корпус",typeof(RectTransform)).AddComponent<Image>();
                shell.sprite=GameAssets.Load<InventoryWindowView>("Presentation/InventoryWindow").GetComponent<Image>().sprite;
                shell.rectTransform.SetParent(canvas.transform,false);
                shell.rectTransform.sizeDelta=new Vector2(2097,1080)*2;
                shell.rectTransform.anchoredPosition=new Vector2(2097-114*2,334*2-1080);
                var gauge=PipRadiationGauge.Attach(shell.rectTransform);
                void Capture(int column,float dose,float ambient)
                {
                    gauge.SetReading(dose,ambient);
                    Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                    sheet.ReadPixels(new Rect(0,0,size,size),column*size,0);sheet.Apply();
                    int x=column*size+size/2-60;
                    var cross=sheet.GetPixel(x,size/2+72);
                    var trefoil=sheet.GetPixel(x,size/2-70);
                    if((cross.r>.7f)!=(dose>0) || (trefoil.g>.7f)!=(ambient>0))
                        throw new InvalidOperationException($"Лампы при дозе {dose} и фоне {ambient}: крест {cross}, трилистник {trefoil}.");
                }
                Capture(0,0,0);
                Capture(1,.0001f,0);Capture(2,0,.0001f);Capture(0,0,0);
                Capture(1,.55f,0);Capture(2,0,1.5f);Capture(3,.7f,1.5f);
                var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests"));
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder,"pip-lamps.png"),sheet.EncodeToPNG());
                var artwork=new InventoryArtwork();
                var icon=new GameObject("Ячейка",typeof(RectTransform)).AddComponent<Image>();
                icon.transform.SetParent(canvas.transform,false);
                var slot=icon.rectTransform;
                slot.sizeDelta=Vector2.one*21;
                slot.pivot=Vector2.up;
                var min=slot.offsetMin;
                var max=slot.offsetMax;
                foreach(var id in new[]{"item:pot1","item:pot2","item:radx","item:antidote","heal"})
                {
                    var original=artwork.Require(id);
                    var shape=DroppedItemShapeCatalog.Require(id);
                    artwork.Set(icon,id);
                    var sprite=icon.sprite;
                    var extent=shape.opaqueBounds.size*original.pixelsPerUnit;
                    var origin=original.rect.position+original.pivot+shape.opaqueBounds.min*original.pixelsPerUnit;
                    var crop=sprite.rect;
                    artwork.Set(icon,id);
                    if(slot.offsetMin!=min || slot.offsetMax!=max || slot.pivot!=Vector2.one*.5f)
                        throw new InvalidOperationException($"Значок {id} смещён или изменил границы ячейки.");
                    if(!icon.preserveAspect || icon.sprite!=sprite || artwork.Require(id)!=original ||
                        original.texture!=sprite.texture || crop.width>extent.x+4 || crop.height>extent.y+4 ||
                        crop.xMin>origin.x+.01f || crop.yMin>origin.y+.01f ||
                        crop.xMax<origin.x+extent.x-.01f || crop.yMax<origin.y+extent.y-.01f)
                        throw new InvalidOperationException($"Неверная рамка {id}: {crop}, рисунок {origin} + {extent}.");
                    Debug.Log($"Значок {id}: {original.rect.size} -> {crop.size}.");
                }
                Debug.Log("PipInstrumentChecks PASS");
            }
            finally
            {
                RenderTexture.active=previous;
                Object.DestroyImmediate(root);Object.DestroyImmediate(sheet);
                target.Release();Object.DestroyImmediate(target);
                InventoryArtwork.ClearIconFrames();
            }
        }
    }
}
