using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    public static class MemoryPerkChecks
    {
        const string Prefab="Assets/Remains/Resources/Presentation/ExplorationMemoryCamera.prefab";
        public static void CheckBatch()
        {
            try
            {
                if(!AssetDatabase.LoadAssetAtPath<GameObject>(Prefab))
                {
                    var root=new GameObject("Камера памяти");
                    root.SetActive(false);
                    var camera=root.AddComponent<Camera>();
                    root.AddComponent<ExplorationMemory>().Configure(camera,GameAssets.Load<ComputeShader>("Presentation/ExplorationMemory"));
                    root.SetActive(true);
                    PrefabUtility.SaveAsPrefabAsset(root,Prefab);
                    Object.DestroyImmediate(root);
                }
                WorldCatalogUiAuthoring.RegisterStrings();
                LocalizationOwnAuthoring.Apply("debug.memoryImage");
                LocalizationOwnAuthoring.Apply("debug.memorySketch");
                foreach(string id in new[]{ProgressionCatalog.VagueMemory,ProgressionCatalog.GoodMemory,ProgressionCatalog.PerfectMemory})
                    foreach(string part in new[]{"name","info"})LocalizationOwnAuthoring.Apply($"progression.{id}.{part}");
                AssetDatabase.SaveAssets();
                LocalizationChecks.CheckProgressionTables();
                var catalog=ProgressionCatalog.Original;
                var p=new CharacterProgression{perkPoints=3};
                if(ProgressionCatalog.MemoryTier(p)!=0 || catalog.BuyPerk(p,ProgressionCatalog.PerfectMemory) ||
                    catalog.BuyPerk(p,ProgressionCatalog.GoodMemory) || !catalog.BuyPerk(p,ProgressionCatalog.VagueMemory) ||
                    ProgressionCatalog.MemoryTier(p)!=1 || catalog.BuyPerk(p,ProgressionCatalog.VagueMemory) ||
                    catalog.BuyPerk(p,ProgressionCatalog.PerfectMemory) || !catalog.BuyPerk(p,ProgressionCatalog.GoodMemory) ||
                    ProgressionCatalog.MemoryTier(p)!=2 || catalog.BuyPerk(p,ProgressionCatalog.GoodMemory) ||
                    !catalog.BuyPerk(p,ProgressionCatalog.PerfectMemory) || p.perkPoints!=0 ||
                    ProgressionCatalog.MemoryTier(Remains.Serialization.StateJson.Copy(p))!=3)
                    throw new InvalidOperationException("Ошибка покупки или сохранения памяти.");
                var legacy=new CharacterProgression{perkPoints=1};
                legacy.perks[ProgressionCatalog.GoodMemory]=1;
                if(ProgressionCatalog.MemoryTier(legacy)!=2 || ProgressionCatalog.PerkRank(legacy,ProgressionCatalog.VagueMemory)!=1 ||
                    catalog.BuyPerk(legacy,ProgressionCatalog.VagueMemory) || !catalog.BuyPerk(legacy,ProgressionCatalog.PerfectMemory) ||
                    ProgressionCatalog.MemoryTier(Remains.Serialization.StateJson.Copy(legacy))!=3 || legacy.perkPoints!=0)
                    throw new InvalidOperationException("Старый профиль потерял ступень памяти или очко.");
                WeaponCatalog.Load();
                ActorTypes.Load();
                var enemy=new ActorState{actorType="raider",health=60};
                if(ExplorationMemory.LayerForActor(enemy)!=ExplorationMemory.ActorLayer ||
                    ExplorationMemory.LayerForActor(new ActorState{player=true})!=ExplorationMemory.ActorLayer)
                    throw new Exception("Память: игрок или противник попал на неверный слой.");
                enemy.turretControl=TurretControl.Allied;
                if(ExplorationMemory.LayerForActor(enemy)!=ExplorationMemory.DetailLayer)
                    throw new Exception("Память: союзная турель считается врагом.");
                CheckAppearance();
                CheckArtwork();
                CheckCapture();
                if(Environment.GetCommandLineArgs().Contains("-memorySketchPreview"))RenderSketchPreview();
                Debug.Log("Memory perks PASS");
                EditorApplication.Exit(0);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        public static void CheckAppearance()
        {
            var root=new GameObject("Проверка выбора стиля памяти",typeof(RectTransform));
            try
            {
                var hud=root.AddComponent<PrototypeHud>();
                var style=hud.MemoryStyle;
                int changes=0;
                style.Changed+=()=>changes++;
                if(style.Id!=MemoryAppearance.Picture || hud.SketchMemory)
                    throw new Exception("Контуры включились по умолчанию.");
                style.Select(MemoryAppearance.Sketch);
                style.Select(MemoryAppearance.Sketch);
                if(!hud.SketchMemory || changes!=1)throw new Exception("Для выбора стиля потребовалось меню или повторная смена.");
                try {style.Select("missing:style");throw new Exception("Принят неизвестный стиль памяти.");}
                catch(ArgumentException failure) when(failure.ParamName=="id") {}
                if(style.Id!=MemoryAppearance.Sketch || changes!=1 || new MemoryAppearance().IsSketch)
                    throw new Exception("Ошибка выбора изменила стиль или состояние другого игрока.");
                var view=DebugItemsView.Create(root.transform);
                var catalog=ItemTextCatalog.Load();
                var panel=new DebugItemsPanel(view,root.AddComponent<Remains.Networking.CoopSession>(),new InventoryArtwork(),
                    id=>catalog.Name(id,nameof(MemoryPerkChecks)),()=>{},style);
                panel.Open();
                var toggle=view.Content.GetComponentsInChildren<DebugItemRow>(true).Single(row=>row.name=="ToggleMemorySketch");
                toggle.Button.onClick.Invoke();
                if(hud.SketchMemory || changes!=2)throw new Exception("Кнопка DEBUG не вернула обычный вид памяти.");
                var before=toggle.Name.text;
                style.Select(MemoryAppearance.Sketch);
                if(toggle.Name.text==before || !panel.SketchMemory || changes!=3)throw new Exception("Меню не отразило внешний выбор стиля.");
                panel.Close();
                Debug.Log("MemoryAppearance PASS");
            }
            finally {Object.DestroyImmediate(root);}
        }

        static void CheckArtwork()
        {
            var inventory=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Remains/Resources/Presentation/PersonalInventory.prefab");
            var status=Object.Instantiate(inventory.GetComponentInChildren<CharacterStatusView>(true));
            try
            {
                status.Validate();
                foreach(string id in new[]{ProgressionCatalog.VagueMemory,ProgressionCatalog.GoodMemory,ProgressionCatalog.PerfectMemory})
                {
                    status.Layout(true,id);
                    var entry=status.Artwork.Single(e=>e.id==id);
                    if(!status.Illustration.gameObject.activeSelf || status.Illustration.texture!=entry.texture || !entry.thought ||
                        status.ThoughtTop.texture!=entry.thought || status.ThoughtBottom.texture!=entry.thought ||
                        status.ThoughtTop.color.a!=(id==ProgressionCatalog.VagueMemory ? .35f : 1f) ||
                        status.ThoughtBottom.color!=status.ThoughtTop.color)
                        throw new Exception($"ПипБак: проверьте рисунок и яркость облачка {id}.");
                }
            }
            finally{Object.DestroyImmediate(status.gameObject);}
        }

        // Editor-only preview, with the same world camera, page storage and fog composition as the runtime.
        static void RenderSketchPreview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            var room=AuthoredRoomVisual.Create("hub",RoomLayout.Load("hub"));
            var level=room.GetComponent<FactoryLevelView>();
            level.Focus(new Vector2(6,16));
            if(!level.IsReady)throw new Exception("Не подготовлен хаб для проверки контуров.");
            PropCatalog.Load();Anatomy.Load();PonyVisual.Prepare();
            var actor=new ActorState{id="memory-preview",actorType="pony",anatomy="pony",player=true,connected=true,
                character="preview",level="hub",pose="idle",x=5.28f,y=13.6f,facing=1,
                appearance=new CharacterAppearance{version=CharacterAppearance.CurrentVersion}};
            var visual=(PonyVisual)ActorVisualFactory.Create(actor);
            visual.ConfigureMagicPreview(0);visual.Bind(actor);visual.DrawPose(0);
            visual.SetMemoryLayer(ExplorationMemory.LayerForActor(actor));
            visual.GetComponent<SortingGroup>().sortingOrder=WorldVisualOrderPolicy.FirstOrder(WorldVisualCategory.Player);
            var view=new GameObject("Камера сравнения").AddComponent<Camera>();
            view.enabled=false;view.orthographic=true;view.orthographicSize=3.25f;view.aspect=12f/6.5f;
            view.transform.position=new Vector3(6,16.75f,-10);
            var rect=new Rect(0,13.5f,12,6.5f);
            var memory=Object.Instantiate(GameAssets.Load<ExplorationMemory>("Presentation/ExplorationMemoryCamera"));
            memory.Initialize();
            var camera=memory.GetComponent<Camera>();
            var state=new WorldState();
            var fog=new Texture2D(1,1);
            var frame=new RenderTexture(1440,780,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            frame.Create();
            view.targetTexture=frame;view.Render();view.targetTexture=null;
            foreach(string stage in new[]{"visible","picture","sketch"})
            {
                fog.SetPixel(0,0,stage=="visible"?Color.clear:Color.black);fog.Apply();
                var result=memory.Prepare(state,actor,3,view,fog,rect,true,sketchMemory:stage=="sketch");
                camera.Render();
                if(memory.Captures==0)throw new Exception("Камера хаба не записала воспоминание.");
                if(stage=="visible")continue;
                bool srgb=GL.sRGBWrite;GL.sRGBWrite=true;
                Graphics.Blit(result,frame,rect.size/memory.Bounds.size,(rect.min-memory.Bounds.min)/memory.Bounds.size);
                GL.sRGBWrite=srgb;
                RenderTexture.active=frame;
                var photo=new Texture2D(frame.width,frame.height,TextureFormat.RGB24,false);
                photo.ReadPixels(new Rect(0,0,frame.width,frame.height),0,0);photo.Apply();
                if(!photo.GetPixels32().Any(pixel=>pixel.g>90))throw new Exception($"Пустой кадр хаба: {stage}.");
                File.WriteAllBytes(Path.Combine(Application.dataPath,"../Logs/memory-"+stage+".png"),photo.EncodeToPNG());
                RenderTexture.active=null;Object.DestroyImmediate(photo);
            }
            memory.Shutdown();frame.Release();
        }

        public static void CheckCapture()
        {
            var memory=Object.Instantiate(GameAssets.Load<ExplorationMemory>("Presentation/ExplorationMemoryCamera"));
            memory.Initialize();
            var view=new GameObject("Проверка памяти").AddComponent<Camera>();
            view.enabled=false;view.orthographic=true;view.orthographicSize=3;view.aspect=2;
            view.transform.position=new Vector3(0,0,-10);
            memory.Initialize();
            var camera=memory.GetComponent<Camera>();
            var state=new WorldState();var actor=new ActorState{id="player",character="memory-test",level="factory:0"};
            string profile=Path.Combine(Application.temporaryCachePath,"MemoryTest-"+Guid.NewGuid().ToString("N"));
            var visible=new Texture2D(1,1);visible.SetPixel(0,0,Color.clear);visible.Apply();
            var hidden=new Texture2D(1,1);hidden.SetPixel(0,0,Color.black);hidden.Apply();
            var scene=GameObject.CreatePrimitive(PrimitiveType.Quad);
            scene.transform.localScale=Vector3.one*4;scene.layer=ExplorationMemory.SceneryLayer;
            var mat=new Material(Shader.Find("Sprites/Default")){color=Color.red};
            scene.GetComponent<Renderer>().sharedMaterial=mat;
            var stripes=new Texture2D(160,3,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            for(int i=0;i<stripes.width;i++)
            {
                stripes.SetPixel(i,0,Color.blue);
                stripes.SetPixel(i,1,i%2==0?Color.white:Color.black);
                stripes.SetPixel(i,2,Color.yellow);
            }
            Color[] captured=null;
            bool captureFrame=false;
            stripes.Apply();
            var style=new MemoryAppearance();
            Color Sample(int tier,bool show,bool ready=true,bool sketch=false,float centerY=0)
            {
                style.Select(sketch?MemoryAppearance.Sketch:MemoryAppearance.Picture);
                var target=memory.Prepare(state,actor,tier,view,show?visible:hidden,new Rect(-10,-10,20,20),ready,profilePath:profile,sketchMemory:style.IsSketch);
                int scale=sketch?2:1;
                if(target.width!=483*scale || target.height!=243*scale)
                    throw new Exception($"Память: для кадра 12×6 м с полями ожидалось {483*scale}×{243*scale}, получено {target.width}×{target.height}.");
                int before=memory.Captures;
                camera.Render();
                if(memory.Captures==before)throw new Exception($"Нет события отрисовки камеры, pipeline={GraphicsSettings.currentRenderPipeline}.");
                var read=AsyncGPUReadback.Request(target,0,TextureFormat.RGBAFloat);
                read.WaitForCompletion();
                if(read.hasError)throw new InvalidOperationException("Память: ошибка чтения GPU.");
                var pixels=read.GetData<Color>();
                if(captureFrame)captured=pixels.ToArray();
                var c=pixels[target.width*(target.height/2)+target.width/2];
                if(sketch)
                {
                    int lines=0;bool left=false,right=false;
                    for(int x=0;x<target.width;x++)
                    {
                        Color pixel=pixels[target.width*(target.height/2)+x];
                        if(pixel.a<.99f)throw new Exception("Контуры изменили непрозрачность тумана.");
                        if(pixel.g<.12f)continue;
                        // The recalled quad is centered at world zero. Pages meet at x=0 and y=0.
                        float wx=memory.Bounds.xMin+(x+.5f)*memory.Bounds.width/target.width;
                        if(Mathf.Abs(Mathf.Abs(wx)-2)>.06f || pixel.r<.1f || pixel.b<.1f)
                            throw new Exception($"Ложный контур при x={wx}, цвет {pixel}.");
                        lines++;left|=wx<0;right|=wx>0;
                    }
                    if(!left || !right || lines>4 || c.g>.01f)throw new Exception($"Ожидались две границы и чёрная середина, найдено {lines}, центр {c}.");
                    bool bottom=false,top=false;
                    for(int y=0;y<target.height;y++)
                    {
                        if(pixels[y*target.width+target.width/2].g<.12f)continue;
                        float wy=memory.Bounds.yMin+(y+.5f)*memory.Bounds.height/target.height;
                        if(Mathf.Abs(Mathf.Abs(wy-centerY)-2)>.035f)
                            throw new Exception($"Силуэт смещён или перевёрнут при y={wy}, ожидались края {centerY-2} и {centerY+2}.");
                        bottom|=wy<centerY;top|=wy>centerY;
                    }
                    if(!bottom || !top)throw new Exception("Пропала верхняя или нижняя грань силуэта.");
                }
                Debug.Log($"Проверка памяти: {tier}, видно={show}, {c}");
                return c;
            }
            Color Reload(int tier=3)
            {
                memory.Clear();
                Sample(tier,false);
                if(!System.Threading.SpinWait.SpinUntil(()=>memory.Loaded,5000))throw new Exception("Не загружена память с диска.");
                return Sample(tier,false);
            }
            try
            {
                // A REM1 sample from the old 20 px/m layout, at the end of a page outside the origin.
                actor.level="factory:legacy";
                var archive=new Remains.Persistence.ExplorationArchive(profile,actor.character,state.worldId,state.branchId);
                var data=new uint[Remains.Persistence.ExplorationArchive.Count];
                int last=data.Length-Remains.Persistence.ExplorationArchive.Words;
                data[last]=1u<<15;
                data[last+9]=31u<<16;
                archive.Store(archive.Level(actor.level),1,-1,data);
                archive.Flush();
                view.transform.position=new Vector3(31.9f,-.1f,-10);
                var legacy=Reload();
                view.transform.position+=Vector3.left*.2f;
                if(legacy.r<.75f || legacy.g>.01f || Sample(3,false).r>.01f)
                    throw new Exception("Память: смещение или утечка в соседнюю ячейку старого участка REM1.");
                memory.Clear();
                data[last]|=1u<<14;
                data[last+9]|=31u<<11;
                archive.Store(archive.Level(actor.level),1,-1,data);
                archive.Flush();
                view.transform.position=new Vector3(31.8f,-.1f,-10);
                var blend=Reload();
                if(blend.r<.15f || blend.b<.15f)throw new Exception($"Память REM1: не сглажена граница соседних ячеек {blend}.");
                memory.Clear();
                view.transform.position=new Vector3(0,0,-10);
                actor.level="factory:0";
                var dark=Sample(1,false);
                if(dark.r>.001 || dark.a<.99 || Sample(1,true).a>.01)throw new Exception("Память: неверный туман.");
                mat.color=Color.green;
                var gray=Sample(1,false);
                if(gray.r<.025 || Mathf.Abs(gray.r-gray.g)>.01 || Mathf.Abs(gray.r-gray.b)>.01)throw new Exception("Память: нет серого.");
                view.transform.position+=Vector3.right*.3f;
                var red=Sample(3,false);
                if(red.r<.5f || red.g>.01f)throw new Exception("Память обновилась за стеной.");
                Sample(3,true,false);
                if(Sample(3,false).g>.01)throw new Exception("Запомнена неопубликованная дверь.");
                Sample(3,true);
                if(Sample(3,false).g<.5f)throw new Exception("Нет обновления открытой области.");
                actor.level="hub";
                if(Sample(3,false).g>.01f)throw new Exception("Перенос памяти между уровнями.");
                actor.level="factory:0";
                if(Sample(3,false).g<.5f)throw new Exception("Потеря памяти при возвращении.");
                scene.layer=0;
                Sample(3,true);
                if(Sample(3,false).g>.01f)throw new Exception("Память записала объект вне окружения.");
                var detail=scene.GetComponent<Renderer>();
                ExplorationMemory.SetDetail(detail);
                Sample(1,true);
                if(Sample(1,false).g>.01f)throw new Exception("Смутные воспоминания записали предмет.");
                Sample(2,true);
                var item=Sample(2,false);
                if(item.r<.25f || item.r>.4f || Mathf.Abs(item.r-item.g)>.01f || Mathf.Abs(item.r-item.b)>.01f)
                    throw new Exception($"Хорошая память потеряла предмет или его оттенок серого: {item}.");
                ExplorationMemory.SetDetail(detail,ExplorationMemory.ActorLayer);
                Sample(2,true);
                if(Sample(2,false).g>.01f)throw new Exception("Хорошая память записала игрока или противника.");
                var observer=new ActorState{player=true,id=actor.id};
                ExplorationMemory.SetDetail(detail,ExplorationMemory.LayerForActor(observer,actor.id));
                Sample(3,true);
                if(Sample(3,false).g>.01f)throw new Exception("В памяти осталось лицо наблюдателя.");
                ExplorationMemory.SetDetail(detail,ExplorationMemory.LayerForActor(observer,"another-player"));
                Sample(3,true);
                if(Sample(3,false).g<.5f)throw new Exception("Из памяти исчез второй игрок.");
                // Black on black: contrast detection cannot pass this test.
                mat.color=Color.black;
                scene.transform.position=Vector3.up*.5f;
                Sample(3,true);
                scene.transform.position+=Vector3.right*5;
                Sample(3,false,sketch:true,centerY:.5f);
                scene.transform.position=Vector3.zero;
                mat.color=Color.green;
                Sample(3,true);
                scene.transform.position+=Vector3.right*5;
                Sample(3,false,sketch:true);
                if(Sample(3,false).g<.5f || Reload().g<.5f)
                    throw new Exception("Идеальная память потеряла последнее видимое положение объекта.");
                Sample(3,true);
                if(Sample(3,false).g>.01f)throw new Exception("После осмотра пустого места осталось старое изображение.");
                scene.transform.position=Vector3.zero;
                ExplorationMemory.SetDetail(detail);
                if(scene.layer!=ExplorationMemory.DetailLayer)throw new Exception("Не изменён слой после смены стороны.");
                scene.layer=ExplorationMemory.SceneryLayer;
                Sample(3,true);
                mat.color=Color.red;
                var restored=Reload();
                if(restored.g<.5f || restored.r>.01f)throw new Exception("После загрузки показано скрытое изменение.");
                var files=Directory.GetFiles(profile,"*.mem",SearchOption.AllDirectories);
                Debug.Log($"Память на диске: участков {files.Length}, байт {files.Sum(path=>new FileInfo(path).Length)}.");
                if(files.Length!=5)throw new Exception("Отсутствуют участки по обе стороны от начала координат.");
                var mono=Reload(1);
                if(mono.r<.05 || Mathf.Abs(mono.r-mono.g)>.01f)throw new Exception("После загрузки потеряна чёрно-белая память.");
                if(Sample(3,false).g<.5f)throw new Exception("Улучшенная память не вернула цвет.");
                Sample(3,true);
                if(Reload().r<.5f)throw new Exception("Не сохранён повторный осмотр.");
                string original=actor.character;
                actor.character="other";
                if(Reload().r>.01f)throw new Exception("Чужая память персонажа.");
                actor.character=original;
                string world=state.worldId;
                state.worldId="other";
                if(Reload().r>.01f)throw new Exception("Перенос памяти между мирами.");
                state.worldId=world;
                string branch=state.branchId;
                state.branchId="other";
                if(Reload().r>.01f)throw new Exception("Перенос памяти между ветками.");
                state.branchId=branch;
                if(Reload().r<.5f)throw new Exception("Потеря памяти исходного профиля.");
                state.historyVersion=1;
                WorldHistory.BeginContinuation(state);
                if(Reload().r<.5f)throw new Exception("Продолжение мира не унаследовало память.");
                state.branchId=branch;
                state.ancestors.Clear();
                mat.mainTexture=stripes;mat.color=Color.white;
                Sample(3,true);
                var blurry=Sample(1,false);
                var clear=Sample(2,false);
                if(blurry.r<.035f || blurry.r>.285f || (clear.r>.01f && clear.r<.44f))
                    throw new Exception($"Неверная резкость воспоминаний: {blurry} / {clear}.");
                captureFrame=true;
                var sharp=Sample(3,false);
                var savedFrame=captured;
                // Change the hidden scene so a matching live fingerprint cannot reconstruct the stripes.
                mat.mainTexture=null;mat.color=Color.green;
                var detailed=Reload();
                captureFrame=false;
                if(!savedFrame.SequenceEqual(captured))throw new Exception("Память REM2: изменился кадр на стыке четырёх участков.");
                Debug.Log($"Память REM2: совпали все {captured.Length} пикселей после смены скрытой сцены.");
                if(Mathf.Abs(sharp.r-.4f)<.25f || Mathf.Abs(sharp.r-detailed.r)>.02f)
                    throw new Exception($"Не восстановлены мелкие детали: {sharp} → {detailed}.");
                Sample(3,true);
                // Four pages around the origin per level. Force an eviction without closing the profile.
                for(int i=1;i<=41;i++)
                {
                    actor.level="factory:"+i;
                    Sample(3,false);
                }
                actor.level="factory:0";mat.color=Color.red;
                Sample(3,false);
                if(!System.Threading.SpinWait.SpinUntil(()=>memory.Loaded,5000) || Sample(3,false).g<.5f)
                    throw new Exception("Забыто окружение при вытеснении страницы из видеопамяти.");
                memory.Clear();
                if(Directory.GetFiles(profile,"*.mem",SearchOption.AllDirectories).Length!=5)
                    throw new Exception("Сохранены неисследованные участки.");
                Debug.Log("Память: восстановлены мелкие детали и участок после вытеснения.");
                // A vertical boundary away from page seams. Only its known side
                // can be feathered. The hidden half must never be sampled.
                actor.level="factory:edge";
                view.transform.position=new Vector3(1,1,-10);
                scene.transform.position=new Vector3(1,1,0);
                mat.mainTexture=null;mat.color=Color.green;
                var half=new Texture2D(2,1){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                try
                {
                    half.SetPixels(new[]{Color.clear,Color.black});half.Apply();
                    memory.Prepare(state,actor,3,view,half,new Rect(-9,-9,20,20),true,profilePath:profile);
                    camera.Render();
                    var target=memory.Prepare(state,actor,3,view,hidden,new Rect(-9,-9,20,20),true,profilePath:profile);
                    camera.Render();
                    var read=AsyncGPUReadback.Request(target,0,TextureFormat.RGBAFloat);
                    read.WaitForCompletion();
                    if(read.hasError)throw new Exception("Ошибка чтения границы памяти.");
                    var pixels=read.GetData<Color>();
                    int center=target.width*(target.height/2)+target.width/2;
                    float inner=pixels[center-2].g,edge=pixels[center-1].g,outer=pixels[center].g;
                    if(inner<.75f || edge<.2f || edge>.6f || outer>.01f || pixels[center].a<.99f)
                        throw new Exception($"Граница памяти {inner}/{edge}/{outer}, альфа={pixels[center].a}");
                    var expected=pixels.ToArray();
                    mat.color=Color.red;
                    captureFrame=true;
                    Reload();
                    if(!expected.SequenceEqual(captured))throw new Exception("Память REM2: изменилась граница видимости после загрузки.");
                }
                finally{Object.DestroyImmediate(half);}
            }
            finally
            {
                memory.Shutdown();Object.DestroyImmediate(memory.gameObject);Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(scene);Object.DestroyImmediate(mat);Object.DestroyImmediate(visible);Object.DestroyImmediate(hidden);
                Object.DestroyImmediate(stripes);
                if(Directory.Exists(profile))Directory.Delete(profile,true);
            }
        }
    }
}
