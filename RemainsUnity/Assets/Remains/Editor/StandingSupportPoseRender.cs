using System;
using System.IO;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using Remains.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Remains.Editor
{
    // Synthetic visual evidence. The room used by the controller also defines the drawn floor.
    public static class StandingSupportPoseRender
    {
        public static void CheckFlat()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Anatomy.Load();FootSupportCatalog.Load();SlopePoseCatalog.Load();WeaponCatalog.Load();ActorTypes.Load();PropCatalog.Load();PonyVisual.Prepare();StandingEdgePoseCatalog.Load();
            var room=new RoomLayout {id="flat",left=-4,right=4,bottom=-1,top=5,
                platforms=new[]{new RoomSurface {x=-4,y=-1,width=8,height=1}},ladders=Array.Empty<RoomLadder>()};
            var camera=new GameObject("Проверка опоры").AddComponent<Camera>();
            camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.magenta;
            var target=new RenderTexture(512,512,24);
            var image=new Texture2D(512,512,TextureFormat.RGBA32,false);
            var previous=RenderTexture.active;
            float lighting=Shader.GetGlobalFloat("_WorldLightEnabled");
            try
            {
                Shader.SetGlobalFloat("_WorldLightEnabled",0);
                target.Create();camera.targetTexture=target;
                foreach(int facing in new[]{-1,1}) foreach(bool equipped in new[]{false,true})
                {
                    var actor=new ActorState {id="flat",player=true,connected=true,level="hub",actorType="pony",anatomy="pony",
                        facing=facing,pose="idle",loadoutVersion=1,weaponInventoryVersion=1,
                        appearance=new CharacterAppearance {version=CharacterAppearance.CurrentVersion,magic=0x286CFF}};
                    if(equipped)
                    {
                        var item=SharedInventory.Create("armor.antirad",1);actor.inventory.Add(item);
                        if(!CosmeticEquipment.TryEquip(actor,item.id,false,out var reason))throw new InvalidOperationException(reason);
                    }
                    var visual=(PonyVisual)ActorVisualFactory.Create(actor);
                    try
                    {
                        ActorBodySupport.Bind(actor,room);visual.Bind(actor);new MovementController(room).Step(actor,Vector2.zero,false,1f/60);visual.DrawPose(actor.poseTime);
                        if(visual.DrawnClip!="idle" || visual.DrawnFrame!=0 || visual.CurrentDrawPlan.HasEquipment!=equipped ||
                            actor.y!=0 || actor.facing!=facing)throw new InvalidOperationException($"Некорректная стойка {visual.DrawnClip}/{visual.DrawnFrame}, y={actor.y}, facing={actor.facing}, броня={equipped}");
                        var support=ActorBodySupport.Sample(actor);
                        var shown=actor.PresentationCopy(actor.Position,support.BodyPosition,Vector2.zero,actor.poseTime,support.HasContact);
                        if(!support.HasContact || PonyRenderSelection.ArtworkPosition(shown)!=PonyRenderSelection.ArtworkPosition(actor) ||
                            shown.BodyPosition!=actor.BodyPosition || Mathf.Abs(FootSupportCatalog.HoofDepth-.05f)>.002f)
                            throw new InvalidOperationException($"Разная опора пони на хосте и у гостя, глубина={FootSupportCatalog.HoofDepth}, контакт={support.HasContact}.");
                        UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();
                        foreach(int scale in new[]{140,216}) foreach(float offset in new[]{0f,.35f,.7f})
                        {
                            camera.orthographicSize=256f/scale;
                            camera.transform.position=new Vector3(actor.x,(128-offset)/scale,-10);
                            camera.Render();RenderTexture.active=target;
                            image.ReadPixels(new Rect(0,0,512,512),0,0);
                            int row=0;
                            for(int y=100;y<160 && row==0;y++)
                                // Sample the centre of the exposed sole. The near hoof's
                                // antialiased edge overlaps the far one at 21/140 m.
                                for(int x=10;x<=17;x++)
                                {
                                    var pixel=image.GetPixel(256-facing*x*scale/140,y);
                                    if(pixel.r<.8f || pixel.b<.8f){row=y;break;}
                                }
                            if(Mathf.Abs(row-Mathf.RoundToInt(128+offset))>1)
                                throw new InvalidOperationException($"Дальнее заднее копыто: ряд {row}, пол {128+offset}, масштаб {scale}, направление {facing}, броня {equipped}, тело {actor.BodyPosition}");
                        }
                    }
                    finally {UnityEngine.Object.DestroyImmediate(visual.gameObject);}
                }
                Debug.Log("PT-25 PASS: 24 кадра, дальнее заднее копыто в пределах пикселя от опоры.");
            }
            finally
            {
                ActorBodySupport.Clear();Shader.SetGlobalFloat("_WorldLightEnabled",lighting);RenderTexture.active=previous;camera.targetTexture=null;
                target.Release();UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }

        public static void Render()
        {
            StandingEdgePoseChecks.Run();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Anatomy.Load();FootSupportCatalog.Load();SlopePoseCatalog.Load();WeaponCatalog.Load();ActorTypes.Load();PropCatalog.Load();PonyVisual.Prepare();StandingEdgePoseCatalog.Load();
            string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests/standing-support-render"));
            Directory.CreateDirectory(directory);
            var camera=new GameObject("Камера проверки краевых поз").AddComponent<Camera>();
            camera.orthographic=true;camera.orthographicSize=2.5f;
            camera.transform.position=new Vector3(.3f,.9f,-10);
            camera.backgroundColor=new Color(.10f,.13f,.15f);
            var target=new RenderTexture(1920,1080,24);target.Create();camera.targetTexture=target;
            var image=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            var floorSprite=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),new Vector2(.5f,.5f),Texture2D.whiteTexture.width);
            var previous=RenderTexture.active;float previousLighting=Shader.GetGlobalFloat("_WorldLightEnabled");
            try
            {
                Shader.SetGlobalFloat("_WorldLightEnabled",0);
                foreach(bool crouched in new[]{false,true}) foreach(int facing in new[]{-1,1}) foreach(string support in new[]{"floor","edge","pillar"})
                {
                    bool edge=support!="floor";
                    bool pillar=support=="pillar";
                    string name=$"{(crouched?"crouch":"stand")}-{facing}-{support}";
                    var room=new RoomLayout {id="standing-render",left=-4,right=4,bottom=-1,top=5,
                        platforms=new[]{new RoomSurface {x=pillar?-1:-4,y=-1,width=pillar?1:edge?4:8,height=1}},ladders=Array.Empty<RoomLadder>()};
                    var actor=new ActorState {id=name,player=true,connected=true,level="hub",actorType="pony",anatomy="pony",
                        appearance=new CharacterAppearance {version=CharacterAppearance.CurrentVersion,magic=0x286CFF},x=.45f,y=0,facing=facing,crouched=crouched,pose=crouched?"crouch":"idle"};
                    var visual=(PonyVisual)ActorVisualFactory.Create(actor);
                    var floor=new GameObject("Опора из той же геометрии").AddComponent<SpriteRenderer>();
                    var label=new GameObject("Условия проверки").AddComponent<TextMesh>();
                    try
                    {
                        ActorBodySupport.Bind(actor,room);visual.Bind(actor);new MovementController(room).Step(actor,Vector2.zero,false,1f/60);visual.DrawPose(actor.poseTime);
                        if(actor.x!=.45f || actor.y!=0 || visual.DrawnClip!=actor.pose || visual.DrawnFrame!=0 ||
                            (edge?!actor.pose.StartsWith((crouched?"edgeCrouch":"edgeStand")+(facing<0?"Front":"Back"),StringComparison.Ordinal):
                            actor.pose!=(crouched?"crouch":"idle")))
                            throw new InvalidOperationException($"Краевой рисунок не соответствует входам: {name}, pose={actor.pose}, drawn={visual.DrawnClip}/{visual.DrawnFrame}, body={actor.Position}.");
                        var surface=room.platforms[0];
                        floor.sprite=floorSprite;floor.color=new Color(.38f,.42f,.43f);
                        floor.transform.position=new Vector3(surface.x+surface.width*.5f,surface.y+surface.height*.5f,1);
                        floor.transform.localScale=new Vector3(surface.width,surface.height,1);floor.sortingOrder=-1;
                        label.text=$"Синтетическая опора · {(pillar?"столб":edge?"край":"сплошной пол")} · {(crouched?"приседание":"стойка")}\n{actor.pose} · направление {facing} · тело (0,45; 0)";
                        label.fontSize=42;label.characterSize=.045f;
                        label.transform.position=new Vector3(-3.7f,2.9f,-1);
                        UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();
                        camera.Render();RenderTexture.active=target;
                        image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                        if(pillar)
                        {
                            var corner=camera.WorldToScreenPoint(Vector3.zero);
                            int contacts=0;
                            for(int x=Mathf.CeilToInt(camera.WorldToScreenPoint(Vector3.left).x);x<Mathf.FloorToInt(corner.x);x++)
                            {
                                var pixel=image.GetPixel(x,Mathf.CeilToInt(corner.y)+1);
                                if(pixel.r>.18f && pixel.g>.18f && pixel.b>.18f)contacts++;
                            }
                            if(contacts==0)throw new InvalidOperationException($"На столбе нет опоры под копытами {name}, поза {visual.DrawnClip}.");
                            Debug.Log($"Столб {name}: ширина контакта {contacts} пикс.");
                        }
                        Debug.Log($"Опора {name}: {visual.DrawnClip}, кадр {visual.DrawnFrame}, y={actor.y}");
                        File.WriteAllBytes(Path.Combine(directory,name+".png"),image.EncodeToPNG());
                        File.WriteAllText(Path.Combine(directory,name+".json"),JsonUtility.ToJson(new Witness {actor=actor,
                            drawnClip=visual.DrawnClip,drawnFrame=visual.DrawnFrame,support=surface,width=target.width,height=target.height},true));
                    }
                    finally {UnityEngine.Object.DestroyImmediate(visual.gameObject);UnityEngine.Object.DestroyImmediate(floor.gameObject);UnityEngine.Object.DestroyImmediate(label.gameObject);}
                }
                Debug.Log($"Краевые позы: восемь синтетических кадров 1920×1080 с фактическим контроллером и PonyVisual, {directory}. Обычный маршрут и оригинальный runtime этим не проверены.");
            }
            finally
            {
                ActorBodySupport.Clear();Shader.SetGlobalFloat("_WorldLightEnabled",previousLighting);RenderTexture.active=previous;camera.targetTexture=null;
                target.Release();UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(floorSprite);UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }
        [Serializable] private sealed class Witness {public ActorState actor;public string drawnClip;public int drawnFrame,width,height;public RoomSurface support;}
    }
}
