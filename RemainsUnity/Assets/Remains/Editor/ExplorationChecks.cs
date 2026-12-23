using System;
using Remains.Content;
using Remains.RoomFormat;
using System.Linq;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    public static class ExplorationChecks
    {
        private const string Path="Assets/Remains/Resources/Presentation/Exploration.prefab";
        public static void CheckDoorPlaytestBatch()
        {
            CheckPolarBatch();
            WorldVisualOrderChecks.RunPure();
            DoorDamageRequestChecks.Run();
            MeleeImpactAudioChecks.Run();
            LabyrinthMovementChecks.Run();
            Debug.Log("Проверка обзора, порядка дверей и контактов пройдена.");
        }
        public static void CheckPolarBatch()
        {
            try
            {
                CheckPresentation();
                CheckBlink();
                CheckHeadLook();
                CheckPolar();
                Debug.Log("Polar sight PASS");
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        public static void CheckHeadLook()
        {
            ActorTypes.Load();WeaponCatalog.Load();Anatomy.Load();PonyVisual.Prepare();
            var actor=new ActorState{id="sight-aim",actorType="pony",anatomy="pony",player=true,connected=true,
                appearance=new CharacterAppearance{version=1},pose="idle",health=100,facing=1,vx=.1f,y=10};
            var visual=(PonyVisual)ActorVisualFactory.Create(actor);
            try
            {
                visual.Bind(actor);
                Vector2 Eye(bool raw=false)
                {
                    visual.DrawPose(0,raw);
                    if(!visual.TryGetEyeCenter(out var eye))throw new InvalidOperationException("Не найден глаз при проверке наклона головы.");
                    return eye;
                }
                Vector2 Look(float? height,int hz)
                {
                    visual.SetLookTarget(actor.y+height);
                    for(int i=0;i<hz;i++)visual.AdvanceNestedAnimation(1f/hz);
                    return Eye();
                }
                foreach(int facing in new[]{1,-1})
                {
                    actor.facing=facing;
                    var neutral=Eye(true);
                    var up=Look(11,30);
                    var down=Look(-7,60);
                    var high=Look(50,144);
                    var low=Look(-50,144);
                    if(up.y<=neutral.y || down.y>=neutral.y || Vector2.Distance(up,high)>.001f ||
                        Vector2.Distance(down,low)>.001f || Eye(true)!=neutral || Look(null,60)!=neutral)
                        throw new InvalidOperationException($"Взгляд {facing}: центр={neutral}, вверх={up}/{high}, вниз={down}/{low}.");
                    Debug.Log($"Наклон головы PASS: сторона={facing}, центр={neutral}, вверх={up}, вниз={down}.");
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(visual.gameObject);}
        }
        private static void CheckBlink()
        {
            WeaponCatalog.Load();Anatomy.Load();PonyVisual.Prepare();
            var actor=new ActorState{id="sight-blink",actorType="pony",anatomy="pony",player=true,connected=true,
                appearance=new CharacterAppearance{version=1},pose="idle",health=100,facing=1,vx=.1f};
            var visual=(PonyVisual)ActorVisualFactory.Create(actor);
            try
            {
                visual.Bind(actor);visual.DrawPose(0);
                if(visual.DrawnEyeClosed || !visual.TryGetEyeCenter(out var open))
                    throw new InvalidOperationException("Нет начальной точки обзора.");
                visual.AdvanceNestedAnimation(9.85f);visual.DrawPose(0);
                if(!visual.DrawnEyeClosed || !visual.TryGetEyeCenter(out var closed) || closed!=open)
                    throw new InvalidOperationException("Моргание сместило точку обзора.");
                actor.facing=-1;visual.DrawPose(0);
                if(!visual.TryGetEyeCenter(out var turned) || turned==closed)
                    throw new InvalidOperationException("Поворот при моргании не обновил точку обзора.");
                visual.AdvanceNestedAnimation(.2f);visual.DrawPose(0);
                if(visual.DrawnEyeClosed || !visual.TryGetEyeCenter(out var reopened) || reopened!=turned)
                    throw new InvalidOperationException("Открытие глаза сместило точку обзора.");
                Debug.Log($"Моргание PASS: {open}, после разворота {turned}.");
            }
            finally{UnityEngine.Object.DestroyImmediate(visual.gameObject);}
        }
        private static void CheckPolar()
        {
            var room=new RoomFile{Width=40,Height=12,Cell=1};
            var geometry=new RoomGeometry();
            geometry.Surfaces.Add(new GeometrySurface{X=0,Y=0,Width=40,Height=.5});
            geometry.Surfaces.Add(new GeometrySurface{X=0,Y=11.5,Width=40,Height=.5});
            geometry.Surfaces.Add(new GeometrySurface{X=6,Y=3.5,Width=24,Height=1,OneWay=true});
            var walls=RoomLightScene.Absorption(room,geometry,10,.70,LightRules.MaxObjectTexelAbsorption,.6);
            if(walls[70,40]<=0)throw new InvalidOperationException("Балка потеряла поглощение света.");
            // A dense cabinet between the eye and the left edge still absorbs light.
            for(int x=26;x<34;x++)for(int y=30;y<50;y++)walls[x,y]=(float)LightRules.MaxObjectTexelAbsorption;
            var scene=new LevelLightScene(walls,new Vector2(-4,-3),10,Array.Empty<LevelLightScene.ObjectSprite>());
            using var light=new LevelLight(scene,new LevelLightSources(Array.Empty<LevelLightSource>(),400,120),.2f);
            light.BuildPresentation();
            var polar=(PolarDirectLight)light.Direct;
            var eye=new Vector2(1,1);
            var view=new Rect(-6,-4,40,14);
            var texture=polar.Sight(eye,view);
            Color[] Read()
            {
                var request=UnityEngine.Rendering.AsyncGPUReadback.Request(texture,0,TextureFormat.RGBAFloat);
                request.WaitForCompletion();
                if(request.hasError)throw new InvalidOperationException("Ошибка чтения обзора с GPU.");
                return request.GetData<Color>().ToArray();
            }
            void Check(Color[] pixels,float x,float y,float expected)
            {
                var uv=Rect.PointToNormalized(polar.SightBounds,new Vector2(x,y));
                var pixel=pixels[(int)(uv.y*texture.height)*texture.width+(int)(uv.x*texture.width)];
                if(Mathf.Abs(pixel.a-expected)>.01f || pixel.r!=0 || pixel.g!=0 || pixel.b!=0)
                    throw new InvalidOperationException($"Обзор {x}, {y}: {pixel}, ожидалась альфа {expected}.");
            }
            var open=Read();
            Check(open,-5,1,1);Check(open,1,-3.5f,1);Check(open,-3,1,0);Check(open,32,1,0);
            Check(open,1,8,0);Check(open,1,-2,0);
            Check(open,15,1,0);
            for(int i=0;i<620;i++)
            {
                float x=1.025f+i*.05f;
                Check(open,x,-2.575f,0);Check(open,x,8.575f,0);
                Check(open,x,-2.775f,0);Check(open,x,8.775f,0);
                Check(open,x,-2.825f,1);Check(open,x,8.825f,1);
            }
            polar.Sight(eye,view);
            if(polar.SightBuilds!=1)throw new InvalidOperationException("Повторная трассировка неподвижной камеры.");
            polar.Sight(eye+new Vector2(.013f,.024f),view);
            var shifted=Read();
            for(int i=0;i<620;i++)
            {
                float x=1.025f+i*.05f;
                Check(shifted,x,-2.575f,0);Check(shifted,x,8.575f,0);
            }
            light.SetDoors(new[]{new LevelLightScene.Door("window2",new Rect(3,-3,.8f,12),LightRules.ClosedOpeningOpacity("window2",.2),true)});
            polar.Sight(eye,view);
            var glass=Read();Check(glass,3.4f,1,0);Check(glass,5,1,0);Check(glass,32,1,0);
            light.SetDoors(new[]{new LevelLightScene.Door("gate",new Rect(3,-3,.3f,12),LightRules.ClosedOpeningOpacity("door1b",.8),true)});
            polar.Sight(eye,view);
            var closed=Read();
            Check(closed,2,1,0);Check(closed,3.01f,1,0);Check(closed,3.25f,1,0);Check(closed,3.5f,1,1);Check(closed,32,1,1);
            polar.Sight(new Vector2(5,1),view);
            var other=Read();Check(other,2,1,1);Check(other,32,1,0);
            light.SetDoors(new[]{new LevelLightScene.Door("gate",new Rect(3,-3,.8f,12),1,true)});
            polar.Sight(eye,view);
            var panel=Read();Check(panel,3.75f,1,0);Check(panel,3.85f,1,1);
            polar.Sight(new Vector2(5,1),view);
            panel=Read();Check(panel,3.05f,1,0);Check(panel,2.95f,1,1);
            light.SetDoors(Array.Empty<LevelLightScene.Door>());
            polar.Sight(eye,view);Check(Read(),32,1,0);
            light.SetDoors(new[]{new LevelLightScene.Door("hatch",new Rect(-4,3,40,.3f),LightRules.ClosedOpeningOpacity("hatch1",.8),true)});
            polar.Sight(eye,view);
            var hatch=Read();Check(hatch,1,2,0);Check(hatch,1,4,1);
            // A shallow silhouette crossing open air should have intermediate coverage along its length.
            light.SetDoors(new[]{new LevelLightScene.Door("step",new Rect(3,-3,.3f,4.4f),1,true)});
            polar.Sight(eye,view);
            var diagonal=Read();
            int soft=0;
            for(int col=0;col<160;col++)
            {
                float x=6.025f+col*.05f;
                float y=1+.2f*(x-1);
                Check(diagonal,x,y-.25f,1);Check(diagonal,x,y+.25f,0);
                for(int row=-4;row<=4;row++)
                {
                    var uv=Rect.PointToNormalized(polar.SightBounds,new Vector2(x,y+row*.05f));
                    float alpha=diagonal[(int)(uv.y*texture.height)*texture.width+(int)(uv.x*texture.width)].a;
                    if(alpha>.05f && alpha<.95f){soft++;break;}
                }
            }
            if(soft<145)throw new InvalidOperationException($"Ступени на диагонали обзора: сглажено {soft}/160 столбцов.");
            Debug.Log($"Граница обзора: сглажено {soft}/160 столбцов.");

            // At the furthest zoom the polar mask must cover the whole displaced viewport.
            foreach(float aspect in new[]{16f/9,3440f/1440,32f/9})
            {
                const float half=500f/50;
                var extent=new Vector2(half*aspect,half);
                var pixels=new Rect(0,0,1440*aspect,1440);
                var center=eye+CameraFollower.LookOffset(pixels.max,pixels,extent.x,extent.y);
                var wide=new Rect(center-extent,2*extent);
                texture=polar.Sight(eye,wide);
                var uv=ExplorationView.Viewport(polar.SightBounds,center,half,aspect);
                if(uv.xMin<0 || uv.yMin<0 || uv.xMax>1 || uv.yMax>1)
                    throw new InvalidOperationException("Полярная маска не покрывает обзор при 50%, аспект "+aspect);
                var covered=Read();
                Check(covered,1,1,0);Check(covered,6,1,1);Check(covered,-5,1,1);
            }
            CheckWideFogBorder();
            Debug.Log($"Обзор GPU: {texture.width}×{texture.height}, трассировок {polar.SightBuilds}, границы, дверь и обзор вдаль проверены.");
        }
        private static void CheckWideFogBorder()
        {
            var room=new RoomLayout {left=-100,right=100,bottom=-50,top=50,platforms=Array.Empty<RoomSurface>()};
            RoomSurfaces.Prepare(room);
            var field=new ExplorationField();
            field.Refresh(new WorldState(),new ActorState{id="wide",level="factory:0"},room,0);
            const int n=ExplorationField.Size;
            for(int i=0;i<n;i++)
                if(field.Fog[i].a!=255 || field.Fog[n*(n-1)+i].a!=255 ||
                    field.Fog[i*n].a!=255 || field.Fog[i*n+n-1].a!=255)
                    throw new InvalidOperationException("Маска тумана раскрывает область за границей обзора.");
            field.Clear();
        }

        public static void CheckFloorFace()
        {
            var room=new RoomLayout {left=-35,right=35,bottom=-35,top=35,
                platforms=new[]{new RoomSurface{x=-34,y=-.5f,width=68,height=.5f}}};
            RoomSurfaces.Prepare(room);
            var field=new ExplorationField();
            var actor=new ActorState{id="eye",level="hub",Position=new Vector2(.1f,1)};
            field.Refresh(new WorldState(),actor,room,1);
            int face=Mathf.FloorToInt((-.25f-field.Bounds.yMin)*ExplorationField.Size/field.Bounds.height);
            for(int dx=-30;dx<=30;dx++)
            {
                int i=face*ExplorationField.Size+ExplorationField.Center+dx;
                if(field.Fog[i].a==255 || field.Fog[i-ExplorationField.Size].a!=255)
                    throw new InvalidOperationException($"Обзор пола: разрыв грани или видимость за стеной, dx={dx}.");
            }
        }
        public static void CheckThinBarrier()
        {
            var room=new RoomLayout {left=-30,right=30,bottom=-30,top=30};
            var actor=new ActorState {id="eye",level="hub",Position=new Vector2(.04f,.2f)};
            var state=new WorldState();
            var field=new ExplorationField();
            var door=new RoomSurface {x=.39f,y=-20,width=.1f,height=40,sourceDoorId="thin"};
            void Set(params RoomSurface[] geometry){room.platforms=geometry;RoomSurfaces.Prepare(room);}
            void Side(int dx,bool visible,string step)
            {
                int i=ExplorationField.Center*ExplorationField.Size+ExplorationField.Center+dx;
                int m=ExplorationField.MapHeight/2*ExplorationField.MapWidth+ExplorationField.MapWidth/2+dx;
                var alpha=field.Fog[i].a;
                var green=field.Map[m].g;
                if(alpha!=(visible?0:255) || green!=(visible?78:7))
                    throw new InvalidOperationException($"Обзор {step}: dx={dx}, маска={alpha}, карта={green}, видимость={visible}.");
            }
            Set(door);
            field.Refresh(state,actor,room,1);
            Side(10,false,"дверь справа");Side(-10,true,"своя сторона");
            actor.id="reverse";actor.x=.46f;door.x=.01f;
            Set(door);field.Refresh(state,actor,room,2);
            Side(-10,false,"дверь слева");Side(10,true,"обратная сторона");
            Set();
            var frame=room.dynamicSurfaces=new DynamicSurfaceFrame();
            frame.ReconcileIds(new[]{new DynamicSurfaceSpec("lift",false,false,"metal","metal")});
            void Move(float x,int seq)
            {
                var rect=new Rect(x,-20,.1f,40);
                frame.SetPose(0,rect,rect,seq,seq,seq,false);
                field.Refresh(state,actor,room,3);
            }
            Move(.01f,1);
            Side(-10,false,"кабина слева");
            actor.x=.04f;
            Move(.39f,2);
            Side(-10,true,"кабина сменила сторону");
            actor.id="edge";
            Move(2,3);
            Side(5,false,"за тонкой кабиной");
            Debug.Log("Обзор PASS: общая клетка с дверью и кабиной, смена стороны, край маски.");
        }

        public static void CheckRoute()
        {
            var room=new RoomLayout {left=-300,right=300,bottom=-70,top=70,
                platforms=new[]{new RoomSurface {x=-35,y=-18,width=1,height=22},
                    new RoomSurface {x=32,y=-8,width=1,height=24}}};
            RoomSurfaces.Prepare(room);
            var state=new WorldState {worldId="route",branchId="main"};
            var viewer=new ActorState {id="local",level="factory:0"};
            var field=new ExplorationField();
            field.Refresh(state,viewer,room,0);
            field.Clear();
            uint hash=2166136261;
            for(int i=0;i<=160;i++)
            {
                viewer.Position=new Vector2((80-Math.Abs(80-i))*2-80,i<80?8:-19);
                field.Refresh(state,viewer,room,0);
                foreach(var c in field.Map)
                    hash=unchecked((hash^((uint)c.r | (uint)c.g<<8 | (uint)c.b<<16 | (uint)c.a<<24))*16777619);
            }
            var (known,capacity)=field.MeasureCurrentMemory();
            // Pixel hash of the same route in b3757148b (before persistence, with exposed wall faces).
            if(hash!=2017918619u || known<=0 || capacity>known*2)
                throw new InvalidOperationException($"Маршрут миникарты: открыто={known}, ёмкость={capacity}, карта={hash}");
            Debug.Log($"Маршрут миникарты: открыто={known}, ёмкость={capacity}, карта={hash}");
        }

        public static void CheckPresentation()
        {
            var view=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ExplorationView>(Path));
            var camera=new GameObject("Проверка обзора",typeof(Camera)).GetComponent<Camera>();
            camera.enabled=false;camera.orthographic=true;camera.orthographicSize=6;camera.aspect=2.4f;
            try
            {
                var state=new WorldState();
                var actor=new ActorState {id="local",level="factory:0",Position=new Vector2(.25f,.2f)};
                var room=new RoomLayout {left=-100,right=100,bottom=-50,top=50,platforms=Array.Empty<RoomSurface>()};
                var second=new RoomLayout {left=-100,right=100,bottom=-50,top=50,platforms=new[]{
                    new RoomSurface {x=2,y=-20,width=1,height=40,sourceDoorId="door"}}};
                RoomSurfaces.Prepare(room);RoomSurfaces.Prepare(second);
                void Check(bool value,string stage)
                {if(!value)throw new InvalidOperationException("Публикация обзора: "+stage);}
                void Covered(string stage)=>Check(view.Fog.enabled && view.Fog.texture==Texture2D.blackTexture && !view.Map.enabled,stage);
                void Show(RoomLayout layout,bool ready,bool map=true)=>view.Present(state,actor,layout,1,ready,map,camera);
                view.Present(state,null,null,0,false,true,camera);Covered("мир до назначения персонажа");
                Show(null,false);Covered("до геометрии");
                Show(room,true);
                var fog=(Texture2D)view.Fog.texture;
                var map=(Texture2D)view.Map.texture;
                int index=ExplorationField.Center*(ExplorationField.Size+1)+10;
                int cell=ExplorationField.MapHeight/2*ExplorationField.MapWidth+ExplorationField.MapWidth/2+10;
                Check(view.Map.enabled && fog.GetPixels32()[index].a==0,"открытая комната");
                view.Present(state,actor,room,1,true,true,camera,false);
                Check(!view.Fog.enabled && view.Map.enabled && view.Map.texture==map,"DEBUG отключил миникарту");
                view.Present(state,actor,null,1,false,true,camera,false);
                Covered("DEBUG не должен открывать незагруженную комнату");
                Show(room,true);
                Check(view.Fog.enabled && view.Fog.texture==fog,"DEBUG не восстановил маску");
                Show(room,false);
                Check(view.Fog.texture==fog && view.Map.enabled,"ожидание двери в прежней комнате");
                Show(null,false);Covered("переход");
                Show(second,false);Covered("новая геометрия того же уровня");
                Show(second,true);
                byte known=map.GetPixels32()[cell].g;
                Check(view.Fog.texture==fog && fog.GetPixels32()[index].a==255 && view.Map.enabled,"перекрытый проход");
                view.Present(state,null,second,1,true,true,camera);Covered("временная потеря персонажа");
                Show(second,true);
                Check(view.Map.enabled && view.Fog.texture==fog && map.GetPixels32()[cell].g==known,
                    "потеря памяти после возврата того же персонажа");
                state.branchId="fork";
                Show(second,false);Covered("ветка");
                Show(second,true,false);
                Check(!view.Map.enabled && map.GetPixels32()[cell].g<known,"память ветки или меню");
                Show(second,true);Check(view.Map.enabled,"возврат из меню");
                Show(room,true);
                view.Present(state,null,null,0,false,true,camera);Covered("смена персонажа");
                actor.id="other";Show(second,false);Covered("персонаж");
                Show(second,true);
                Check(view.Map.enabled && map.GetPixels32()[cell].g<known,"чужая память после назначения персонажа");
                view.Present(null,null,null,0,false,false,camera);
                Check(!view.Fog.enabled && !view.Map.enabled,"выход из мира");
                Debug.Log("Обзор PASS: текстуры префаба, смена геометрии, ветки, игрока и закрытие меню.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(view.gameObject);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }

        public static void Run()
        {
            if(!AssetDatabase.LoadMainAssetAtPath(Path))
            {
                var root=new GameObject("Обзор",typeof(RectTransform),typeof(ExplorationView));
                try
                {
                    var view=root.GetComponent<ExplorationView>();
                    Stretch((RectTransform)root.transform);
                    RawImage Add(string name)
                    {
                        var image=new GameObject(name,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
                        image.transform.SetParent(root.transform,false);
                        image.raycastTarget=false;image.enabled=false;
                        return image;
                    }
                    view.Fog=Add("Туман войны");Stretch(view.Fog.rectTransform);
                    view.Map=Add("Миникарта");
                    var rect=view.Map.rectTransform;
                    rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one;
                    rect.anchoredPosition=new Vector2(-16,-88);
                    rect.sizeDelta=new Vector2(241.5f,121.5f);
                    view.Validate();
                    PrefabUtility.SaveAsPrefabAsset(root,Path);
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
            AssetDatabase.LoadAssetAtPath<ExplorationView>(Path).Validate();
            CheckPresentation();
            CheckMapViewport();
            CheckPersistence();
            var actor=new ActorState {id="local",level="factory:0",Position=new Vector2(.25f,.2f)};
            var state=new WorldState();
            var field=new ExplorationField();
            var room=new RoomLayout {left=-100,right=100,bottom=-50,top=50};
            var wall=new RoomSurface {x=2,y=-20,width=1,height=40,sourceDoorId="door"};
            void Set(params RoomSurface[] surfaces){room.platforms=surfaces;RoomSurfaces.Prepare(room);}
            int Alpha(int dx,int dy=0)=>field.Fog[(ExplorationField.Center+dy)*ExplorationField.Size+ExplorationField.Center+dx].a;
            int Green(int dx)=>field.Map[ExplorationField.MapHeight/2*ExplorationField.MapWidth+ExplorationField.MapWidth/2+dx].g;
            void Check(bool ok,string detail){if(!ok)throw new InvalidOperationException("Обзор: "+detail);}
            Set(wall);
            Check(field.Refresh(state,actor,room,0) && Alpha(0)==0 && Alpha(10)==255,"закрытая дверь");
            Check(!field.Refresh(state,actor,room,0),"повторный расчёт без движения");
            int unseen=Green(10);
            Set();
            Check(!field.Refresh(state,actor,room,1,false) && Alpha(10)==255 && Green(10)==unseen &&
                field.HasViewFor(state,actor,room),"ожидающий свет проход раскрыл карту");
            Set(wall);
            Check(field.Refresh(state,actor,room,2) && Green(10)==unseen,"отменённое открытие записалось в память");
            Set();Check(field.Refresh(state,actor,room,3) && Alpha(10)==0 && Green(10)>unseen,"открытие прохода");
            int visible=Green(10);
            Set(wall);
            Check(!field.Refresh(state,actor,room,4,false) && Alpha(10)==0 && Green(10)==visible,"закрытие опередило свет");
            field.Refresh(state,actor,room,4);
            Check(Alpha(10)==255 && Green(10)>unseen && Green(10)<visible,"память после закрытия");
            actor.level="factory:1";
            Check(!field.HasViewFor(state,actor,room),"до публикации новой локации остался прежний обзор");
            field.Refresh(state,actor,room,2);
            Check(Green(10)==unseen,"чужой завод");
            actor.level="factory:0";field.Refresh(state,actor,room,2);
            Check(Green(10)>unseen,"возврат на завод");
            state.branchId="fork";
            Check(!field.Refresh(state,actor,room,2,false) && !field.HasViewFor(state,actor,room),"ожидание показало чужую ветку");
            field.Refresh(state,actor,room,2);
            Check(Green(10)==unseen,"ветка мира");
            wall.oneWay=true;Set(wall);field.Refresh(state,actor,room,3);
            Check(Alpha(10)==0,"односторонняя платформа");
            Color32 Pixel(int x,int y)=>field.Map[(ExplorationField.MapHeight/2+y)*ExplorationField.MapWidth+ExplorationField.MapWidth/2+x];
            room.ladders=new[]{new RoomLadder {x=2.25f,movementOffset=1,bottom=-2,top=3}};
            var slope=new RoomSurface {x=4,y=.5f,width=4,height=4,slopeDirection=1,oneWay=true,shotsPassThrough=true};
            Set(slope);field.Refresh(state,actor,room,4);
            Check(Pixel(6,0).b==245 && Pixel(4,0).b!=245 && Pixel(6,5).b!=245,"ось и границы лестницы");
            Check(Pixel(10,2).g==152 && Pixel(10,5).g==visible && Alpha(14)==0,"восходящая лестница");
            slope.slopeDirection=-1;Set(slope);field.Refresh(state,actor,room,5);
            Check(Pixel(10,5).g==152 && Pixel(10,2).g==visible,"нисходящая лестница");
            wall.oneWay=false;Set(wall);field.Refresh(state,actor,room,6);
            Check(Pixel(6,0).b==245/2 && Alpha(10)==255,"память лестницы за дверью");
            actor.id="another";
            Check(!field.HasViewFor(state,actor,room),"до публикации другого персонажа остался прежний обзор");
            field.Refresh(state,actor,room,6);
            Check(Pixel(6,0).g==unseen,"другой персонаж не знает лестницу");
            var knownDoor=Pixel(4,0);
            Check(knownDoor.r==255 && knownDoor.g==193,"исходная дверь перед платформой");
            Set();room.ladders=Array.Empty<RoomLadder>();
            var frame=room.dynamicSurfaces=new DynamicSurfaceFrame();
            void Lift(float x,int sequence)
            {
                var rect=new Rect(x,-3,.3f,8);
                frame.SetPose(0,rect,rect,sequence,sequence,sequence,false);
            }
            frame.ReconcileIds(new[]{new DynamicSurfaceSpec("lift",false,false,"metal","metal")});
            Lift(2.05f,1);
            Check(field.Refresh(state,actor,room,7) && Green(4)==152 && Alpha(10)==255,"сплошная кабина");
            int baseline=field.StaticRasterCount;
            Lift(2.1f,2);
            Check(!field.Refresh(state,actor,room,7),"движение внутри клетки пересчитало обзор");
            Lift(1.55f,3);
            Check(field.Refresh(state,actor,room,7) && Green(4)==knownDoor.g/2 && Pixel(4,0).r==knownDoor.r/2,"след платформы вместо последней видимой двери");
            Lift(90,4);
            Check(field.Refresh(state,actor,room,7) && Alpha(10)==0 && Green(4)==visible,"кабина ушла из окна");
            Lift(91,5);
            Check(!field.Refresh(state,actor,room,7),"удалённая кабина пересчитала обзор");
            frame.ReconcileIds(new[]{new DynamicSurfaceSpec("lift",true,false,"metal","metal")});
            Lift(2.05f,1);
            Check(field.Refresh(state,actor,room,7) && Green(4)==152 && Alpha(10)==0,"сквозная опора");
            frame.ReconcileIds(Array.Empty<DynamicSurfaceSpec>());
            Check(field.Refresh(state,actor,room,7) && Green(4)==visible,"удалённая опора осталась на карте");
            Check(field.StaticRasterCount==baseline,"движение кабины повторно обработало неподвижные поверхности");
            frame.ReconcileIds(new[]{new DynamicSurfaceSpec("lift",false,false,"metal","metal")});
            Lift(2.05f,1);
            Check(field.Refresh(state,actor,room,7) && Green(4)==152,"возврат кабины");
            Set(wall);
            Check(field.Refresh(state,actor,room,8) && Green(4)==knownDoor.g,"дверь за кабиной");
            Lift(90,2);
            Check(field.Refresh(state,actor,room,8) && Green(4)==knownDoor.g && Alpha(10)==255,"потеря двери после движения кабины");
            Set();
            Check(field.Refresh(state,actor,room,8) && Green(4)==visible && Alpha(10)==0,"смена индекса без изменения номера");
            Check(field.StaticRasterCount==baseline+2,"неверное число обработок поверхностей");
            Debug.Log("Exploration lift PASS: движение, замена и удаление кабины, две публикации геометрии.");
            var uv=ExplorationView.Viewport(field.Bounds,field.Bounds.center,6,2.4f);
            Check((uv.center-Vector2.one*.5f).sqrMagnitude<.00001f && Mathf.Abs(uv.width/uv.height-2.4f)<.001f,"привязка камеры");
            Check(GameAssets.Load<ExplorationView>("Presentation/Exploration")!=null,"ресурс HUD");
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PonyAnimationData.Load();
            CheckFloorFace();CheckThinBarrier();
            CheckRoute();
            CheckFactory();
            LabyrinthMovementChecks.Run();
            Debug.Log("Exploration PASS");
        }
        public static void CheckMapViewport()
        {
            var actor=new ActorState {id="map",level="factory:0",Position=Vector2.zero};
            var state=new WorldState();
            var field=new ExplorationField();
            var room=new RoomLayout {left=-150,right=150,bottom=-100,top=100,platforms=Array.Empty<RoomSurface>()};
            RoomSurfaces.Prepare(room);
            field.Refresh(state,actor,room,0);
            actor.Position=Vector2.right*60;
            field.Refresh(state,actor,room,1);
            var original=field.Map.ToArray();
            var go=new GameObject("Карта",typeof(RectTransform),typeof(RawImage));
            try
            {
                var image=go.GetComponent<RawImage>();
                image.rectTransform.sizeDelta=new Vector2(805,405);
                var window=go.AddComponent<PipMapViewport>();
                window.Initialize(image);
                window.Bind(Texture2D.blackTexture,field,true);
                var e=new UnityEngine.EventSystems.PointerEventData(null);
                window.OnBeginDrag(e);
                e.position=Vector2.right*600;
                window.OnDrag(e);
                var pixel=((Texture2D)image.texture).GetPixel(80,40);
                if(pixel.g<=.05f || pixel.g>.3f || !original.SequenceEqual(field.Map))
                    throw new InvalidOperationException("Сдвиг не показал ранее посещённый участок или изменил миникарту.");
                e.position=Vector2.zero;e.scrollDelta=Vector2.up;window.OnScroll(e);
                if(image.uvRect.width>=1)throw new InvalidOperationException("Карта не увеличилась.");
                e.position=Vector2.up*800;window.OnDrag(e);
                e.clickCount=2;window.OnPointerClick(e);
                if(image.texture!=Texture2D.blackTexture || image.uvRect.width!=1)
                    throw new InvalidOperationException("Карта не вернулась к игроку.");
                Debug.Log("Карта ПипБака PASS — память за пределами миникарты, сдвиг, масштаб, возврат к игроку.");
            }
            finally {UnityEngine.Object.DestroyImmediate(go);field.Clear();}
        }

        public static void CheckPersistence()
        {
            string profile=System.IO.Path.Combine(Application.temporaryCachePath,"Map-"+Guid.NewGuid().ToString("N"));
            var state=new WorldState {historyVersion=1};
            var actor=new ActorState {id="local",character="map",level="factory:0",Position=new Vector2(-.25f,.2f)};
            var room=new RoomLayout {left=-100,right=100,bottom=-50,top=50};
            var field=new ExplorationField();
            void Set(params RoomSurface[] surfaces){room.platforms=surfaces;RoomSurfaces.Prepare(room);}
            void Refresh()=>field.Refresh(state,actor,room,0,true,profile);
            void Require(bool ok,string detail){if(!ok)throw new InvalidOperationException("Сохранение карты: "+detail);}
            int Green(int dx)=>field.Map[ExplorationField.MapHeight/2*ExplorationField.MapWidth+ExplorationField.MapWidth/2+dx].g;
            try
            {
                Set();Refresh();
                int floor=Green(12);
                field.Clear();
                Require(System.IO.Directory.GetFiles(profile,"*.map",System.IO.SearchOption.AllDirectories).Length>0,"нет файлов без перков");
                WorldHistory.BeginContinuation(state);
                Set(new RoomSurface {x=2,y=-20,width=1,height=40,sourceDoorId="door"},
                    new RoomSurface {x=-3,y=-20,width=1,height=40,sourceDoorId="left"});
                field=new ExplorationField();
                Refresh();
                Require(System.Threading.SpinWait.SpinUntil(()=>
                {
                    Refresh();
                    return Green(12)==floor/2 && Green(-12)==floor/2;
                },5000),"после продолжения не вернулись обе стороны карты за дверями");
                Require(Green(5)==193,"чтение старого пола затёрло видимую дверь");
                field.Clear();
                actor.character="other";Refresh();field.Clear();
                actor.character="map";state.ancestors.Clear();state.branchId="unrelated";
                Refresh();int unseen=Green(12);
                Require(unseen<floor/2,"перенос открытого участка в чужую ветвь");
                field.Clear();

                var parent=new Remains.Persistence.ExplorationArchive(profile,actor.character,state.worldId,state.branchId);
                var older=new uint[Remains.Persistence.ExplorationArchive.Count];
                older[0]=3;older[1]=100;older[2]=0xAAAA5555;older[10]=1;older[11]=99;
                parent.Store(parent.Level(actor.level),-1,2,older);
                parent.Flush();
                WorldHistory.BeginContinuation(state);
                var child=new Remains.Persistence.ExplorationArchive(profile,actor.character,state.worldId,state.branchId);
                var recent=new uint[older.Length];recent[0]=2;recent[1]=20;recent[2]=0xBBBB0000;
                child.Store(child.Level(actor.level),-1,2,recent);child.Flush();
                WorldHistory.BeginContinuation(state);
                var next=new Remains.Persistence.ExplorationArchive(profile,actor.character,state.worldId,state.branchId,state.ancestors);
                var merged=next.Load(next.Level(actor.level),-1,2).GetAwaiter().GetResult();
                Require(merged!=null && merged[0]==3 && merged[2]==0xBBBB5555 && merged[11]==99,
                    "потеря образцов или неверный порядок ветвей");
                Require(parent.Load(parent.Level(actor.level),-1,2).Result[2]==older[2],"запись в родительскую ветвь");
            }
            finally
            {
                field.Clear();
                if(System.IO.Directory.Exists(profile))System.IO.Directory.Delete(profile,true);
            }
        }

        public static void CheckViewer(ExplorationField field,WorldState state,ActorState viewer,RoomLayout room,long revision)
        {
            if(!field.Refresh(state,viewer,room,revision))return;
            int center=ExplorationField.Center*(ExplorationField.Size+1);
            if(field.Fog[center].a>90 || !field.Fog.Any(pixel=>pixel.a==0))
                throw new InvalidOperationException($"Обзор перекрыт в {viewer.level}, {viewer.Position}, поза {viewer.pose}, alpha={field.Fog[center].a}.");
        }
        private static void CheckFactory()
        {
            var state=new WorldState {seed=104,mechanismVersion=1};
            const string level="factory:0";
            try
            {
                FactoryPreparation.Create(state,FactoryCatalogAsset.Load(),0);
                FactoryContentSources.Prepare(state,level);
                var room=RoomAuthoring.Load(level,state).CreateLayout(false);
                RoomSurfaces.Prepare(room);
                var actor=new ActorState {id="visitor",level=level,Position=new Vector2(room.spawnX,room.spawnY)};
                var field=new ExplorationField();
                CheckViewer(field,state,actor,room,0);
                var indices=new System.Collections.Generic.List<int>();
                for(int i=0;i<32;i++)
                {
                    var bounds=field.Bounds;
                    bounds.center=new Vector2(Mathf.Lerp(room.left,room.right,i/31f),Mathf.Lerp(room.bottom,room.top,(i*7%32)/31f));
                    RoomSurfaces.CollectStatic(room,bounds,indices);
                    if(!indices.Select(index=>room.platforms[index]).SequenceEqual(RoomSurfaces.NearStatic(room,bounds)))
                        throw new InvalidOperationException("Состав поверхностей обзора не совпал: "+bounds);
                }
                Debug.Log($"Factory exploration PASS seed=104, spawn={actor.Position}, surfaces={room.platforms.Length}");
            }
            finally{FactoryContentSources.Clear();}
        }
        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
        }
    }
}
