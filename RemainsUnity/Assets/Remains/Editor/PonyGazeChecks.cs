using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Remains.Editor
{
    public static class PonyGazeChecks
    {
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            ActorTypes.Load();WeaponCatalog.Load();Anatomy.Load();PonyVisual.Prepare();
            PonyNestedEyeAuthoring.CheckClock();
            var camera=new GameObject("Проверка взгляда").AddComponent<Camera>();
            camera.orthographic=true;camera.orthographicSize=.52f;
            camera.backgroundColor=Color.black;camera.clearFlags=CameraClearFlags.SolidColor;
            var target=new RenderTexture(512,512,24);
            var image=new Texture2D(512,512,TextureFormat.RGBA32,false);
            var previous=RenderTexture.active;
            float light=Shader.GetGlobalFloat("_WorldLightEnabled");
            try
            {
                Shader.SetGlobalFloat("_WorldLightEnabled",0);
                target.Create();camera.targetTexture=target;
                Color32[] Capture()
                {
                    UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();
                    camera.Render();RenderTexture.active=target;
                    image.ReadPixels(new Rect(0,0,512,512),0,0);image.Apply();
                    return image.GetPixels32();
                }
                for(int style=1;style<=6;style++)
                {
                    var actor=new ActorState {id="gaze",health=100,player=true,connected=true,anatomy="pony",actorType="pony",
                        facing=style%2==0?1:-1,pose="idle",vx=1,
                        appearance=new CharacterAppearance {version=CharacterAppearance.CurrentVersion,eyeStyle=style}};
                    var visual=(PonyVisual)ActorVisualFactory.Create(actor);
                    try
                    {
                        camera.transform.position=new Vector3(.45f*actor.facing,1.15f,-10);
                        visual.Bind(actor);visual.DrawPose(0);
                        var initial=Capture();
                        var renderers=visual.GetComponentsInChildren<MeshRenderer>();
                        bool Moving()=>renderers.Any(r=>r.enabled && r.sharedMaterial!=null && r.sharedMaterial.IsKeywordEnabled("REMAINS_PUPIL"));
                        for(int i=0;i<290 && !Moving();i++){visual.AdvanceNestedAnimation(1f/30);visual.DrawPose(0);}
                        if(!Moving())throw new InvalidOperationException("Не включилось движение зрачка "+style);
                        var shifted=Capture();
                        if(style==1)
                        {
                            System.IO.Directory.CreateDirectory("../.reference");
                            System.IO.File.WriteAllBytes("../.reference/gaze-example.png",image.EncodeToPNG());
                        }
                        var pupil=renderers.Single(r=>r.enabled && r.sharedMaterial.IsKeywordEnabled("REMAINS_PUPIL"));
                        var block=new MaterialPropertyBlock();pupil.GetPropertyBlock(block);
                        var mask=block.GetTexture("_EyeMask");
                        var white=renderers.Single(r=>r.enabled && r.sharedMaterial.mainTexture==mask);
                        var enabled=renderers.Where(r=>r.enabled).ToArray();
                        foreach(var r in enabled)r.enabled=r==white;
                        var coverage=Capture();
                        foreach(var r in enabled)r.enabled=true;
                        int changed=0;
                        for(int j=0;j<initial.Length;j++)
                        {
                            var a=initial[j];var b=shifted[j];
                            if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)<=24)continue;
                            if(coverage[j].r==0)throw new InvalidOperationException($"Зрачок за пределами белка {style}, пиксель {j}.");
                            changed++;
                        }
                        if(changed<10 || changed>16000 || shifted.Any(c=>c.r>245 && c.b>245 && c.g<10))
                            throw new InvalidOperationException($"Некорректное изображение глаза {style}, пикселей {changed}.");
                        visual.DrawPose(0,true);
                        if(Moving() || !initial.SequenceEqual(Capture()))throw new InvalidOperationException("Смещение попало в портрет "+style);
                        if(style==1)
                        {
                            int checkedCount=0,hidden=0;
                            foreach(var outfit in CosmeticCatalog.Current.Definitions)
                            {
                                if(outfit.InventoryOnly)continue;
                                var item=SharedInventory.Create(outfit.Id,1);
                                InventoryStacks.Add(actor,item);
                                void Toggle()
                                {
                                    if(!CosmeticEquipment.TryEquip(actor,item.id,true,out var reason))
                                        throw new InvalidOperationException(outfit.Id+" "+reason);
                                    visual.Bind(actor);visual.DrawPose(0);
                                }
                                Toggle();
                                var plan=visual.CurrentDrawPlan;
                                if(!plan.HasEquipment || plan.VisualIds.Single()!=outfit.Visual)
                                    throw new InvalidOperationException("Не применён костюм "+outfit.Id);
                                bool visible=plan.PortraitFrame.Any(p=>p.visible && p.sourceShape=="202" && p.sourcePath?.Contains("/zrak/")==true);
                                if(Moving()!=visible)throw new InvalidOperationException("Взгляд не соответствует экипировке "+outfit.Id);
                                var dressed=Capture();
                                visual.DrawPose(0,true);
                                int pixels=dressed.Zip(Capture(),(a,b)=>Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)).Count(d=>d>24);
                                if(Moving() || !visible && pixels!=0)
                                    throw new InvalidOperationException("Видно скрытый зрачок "+outfit.Id);
                                if(pixels==0)hidden++;
                                if(outfit.Id is "armor.assault" or "armor.encl" or "armor.power" or "armor.spec")
                                {
                                    if(pixels!=0)throw new InvalidOperationException("Зрачок просвечивает через закрытый шлем "+outfit.Id);
                                }
                                else if(outfit.Id=="armor.pip" && pixels==0)
                                    throw new InvalidOperationException("Комбинезон скрыл взгляд.");
                                Debug.Log($"Глаза {outfit.Id}, слой {visible}, изменено {pixels} пикселей.");
                                Toggle();
                                if(visual.CurrentDrawPlan.HasEquipment || !Moving() || !shifted.SequenceEqual(Capture()))
                                    throw new InvalidOperationException("После снятия не вернулся исходный взгляд "+outfit.Id);
                                checkedCount++;
                            }
                            if(checkedCount==0)throw new InvalidOperationException("Нет костюмов для проверки взгляда.");
                            Debug.Log($"Проверено костюмов {checkedCount}, без видимого движения {hidden}.");
                        }
                        actor.attackBusy=true;visual.DrawPose(0);
                        if(Moving() || visual.DrawnExpression!=PonyFacialExpression.Alert)throw new InvalidOperationException("Смещение тревожного глаза "+style);
                        Debug.Log($"Взгляд {style}, изменено {changed} пикселей.");
                    }
                    finally{UnityEngine.Object.DestroyImmediate(visual.gameObject);}
                }
                Debug.Log("PonyGazeChecks PASS");
            }
            finally
            {
                Shader.SetGlobalFloat("_WorldLightEnabled",light);RenderTexture.active=previous;camera.targetTexture=null;
                target.Release();UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }
    }
}
