using System.IO;
using Remains.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    public static class MainMenuRender
    {
        public static void Render()
        {
            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(1024,768),new Vector2Int(2560,1080)}) RenderAt(size.x,size.y);
        }
        public static readonly string LongWorldDescription=MainMenuPanel.DescribeWorld(new string('Ш',48),"1122aabb",long.MaxValue);
        public static void RenderAndBuild() {RenderLongName();Render();PrototypeBuild.Build();}
        public static void RenderLongName()
        {
            foreach(var size in new[]{new Vector2Int(1024,768),new Vector2Int(1920,1080),new Vector2Int(2560,1080)}) RenderAt(size.x,size.y,true);
        }
        private static void RenderAt(int width,int height,bool longName=false)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=new GameObject("Камера меню").AddComponent<Camera>();camera.transform.position=new Vector3(0,0,-10);
            var target=new RenderTexture(width,height,24);target.Create();camera.targetTexture=target;
            var canvas=new GameObject("Меню").AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
            var scaler=canvas.gameObject.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var menu=new MainMenuPanel(canvas.transform,()=>{},()=>{},()=>{},()=>{},()=>{},()=>{},()=>{},controls:()=>{},language:()=>{});
            var background=menu.Root.GetComponent<MainMenuView>().Background;
            menu.Character.text="Литлпип";
            menu.World.text=MainMenuPanel.DescribeWorld("Мир 7f65d82c","1122aabb",930);
            if(longName) menu.World.text=LongWorldDescription;
            Canvas.ForceUpdateCanvases();
            if(menu.World.preferredHeight>menu.World.rectTransform.rect.height+.1f)
                throw new System.InvalidOperationException("Описание выбранного мира обрезано.");
            Debug.Log($"Описание мира: longName={longName}, требуется={menu.World.preferredHeight}, доступно={menu.World.rectTransform.rect.height}.");
            var image=new Texture2D(width,height,TextureFormat.RGBA32,false);
            var lighting=new CampAnimation().CreateMaterial(background.material);
            try
            {
                background.material=lighting;
                Canvas.ForceUpdateCanvases();
                camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();
                CheckFire(camera,background.rectTransform,image);
                string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../..", $".reference/tests/main-menu-{(longName?"long-name-":"")}{width}x{height}.png"));
                File.WriteAllBytes(path,image.EncodeToPNG());Debug.Log("Главное меню: кадр сохранён "+path);
                if(width==1024)
                {
                    var store=new Remains.Persistence.SaveStore(Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests/world-management-render")));
                    new Remains.Persistence.WorldLibrary(store).Rename("menu-preview",longName?new string('Ш',48):"Проверочный мир");
                    WorldManagementPanel.Open(canvas.transform,store,"menu-preview",()=>{});
                    var management=canvas.GetComponentInChildren<WorldManagementView>();
                    if(longName) management.Delete.onClick.Invoke();
                    Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                    image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();
                    File.WriteAllBytes(Path.ChangeExtension(path,"world-management.png"),image.EncodeToPNG());
                    if(management.Status.preferredHeight>management.Status.rectTransform.rect.height+.1f)
                        throw new System.InvalidOperationException($"Подтверждение удаления обрезано: нужно {management.Status.preferredHeight}, доступно {management.Status.rectTransform.rect.height}.");
                }
            }
            finally {RenderTexture.active=null;camera.targetTexture=null;target.Release();UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(lighting);}
        }

        // Проверяем итоговый кадр с подложкой и UI: исправный материал может
        // оказаться полностью закрыт соседним элементом Canvas.
        static void CheckFire(Camera camera,RectTransform rect,Texture2D image)
        {
            var world=rect.TransformPoint(Rect.NormalizedToPoint(rect.rect,new Vector2(.365f,.29f)));
            var center=camera.WorldToScreenPoint(world);
            int x=Mathf.RoundToInt(center.x),y=Mathf.RoundToInt(center.y);
            if(x<24 || y<24 || x+24>image.width || y+24>image.height)
                throw new System.InvalidOperationException($"Костёр вне кадра {image.width}×{image.height}: {center}.");
            int hot=0;
            foreach(var pixel in image.GetPixels(x-24,y-24,48,48))
                if(pixel.r>.91f && pixel.g>.6f && pixel.b<.7f) hot++;
            if(hot<20) throw new System.InvalidOperationException($"Не виден костёр в меню {image.width}×{image.height}: центр {center}, ярких пикселей {hot}.");
        }
    }
}


