using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Presentation;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class RegionJourneyChecks
    {
        // Local playtest only. The distribution build still runs the full contract suite.
        public static void BuildLocalPlayer()
        {
            Run();
            RoomLoadingViewChecks.Run();
            PrototypeBuild.BuildTo("Builds/RegionPlaytest/Remains.exe",development:false,runContractChecks:false);
        }

        private static string PrepareVisit(SessionTravel travel,ActorState actor,TravelPoint point,string level,
            out TravelPoint arrival,out RoomLayout layout,out RoomContentBatch content)
        {
            var method=typeof(SessionTravel).GetMethod("PrepareDestination",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            var args=new object[]{actor,point,level,null,null,null,null};
            string error=(string)method.Invoke(travel,args);
            arrival=(TravelPoint)args[3];layout=(RoomLayout)args[4];content=(RoomContentBatch)args[5];
            return error;
        }

        public static void CheckFirstVisit()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();GameLocalization.Initialize();
            var root=new GameObject("Проверка первого входа");root.SetActive(false);
            try
            {
                var session=root.AddComponent<CoopSession>();session.ConfigureRules(WeaponCatalog.Rules);
                var world=new WorldState {seed=104,mechanismVersion=1,worldId="first-visit"};
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                typeof(CoopSession).GetProperty(nameof(CoopSession.ServerWorld)).SetValue(session,world);
                var travel=new SessionTravel(session);
                var map=travel.Points("hub",true).Single(p=>p.kind==TravelPointKind.Map);
                var actor=new ActorState {id="visitor",player=true,connected=true,anatomy="pony"};
                foreach(string level in new[]{WorldFactories.Sewer,WorldFactories.Stable,WorldFactories.Level(7)})
                {
                    bool region=WorldFactories.IsRegion(level);
                    string Prepare(string arrival)
                    {
                        var point=new TravelPoint {kind=region?TravelPointKind.Exit:TravelPointKind.Map,
                            destination=level,arrivalPoint=arrival};
                        return PrepareVisit(travel,actor,point,level,out _,out _,out _);
                    }
                    string before=StateJson.ToJson(world);
                    if(Prepare("missing")!=TravelNotice.Destination || StateJson.ToJson(world)!=before ||
                        FactoryContentSources.Security(world,level)!=null || !WorldFactories.RequiresCreation(world,level) ||
                        TravelRules.RegionOnMap(world,map,level))
                        throw new InvalidOperationException("Неудачный первый вход изменил мир: "+level);
                    string error=Prepare(null);
                    if(error!=null || WorldFactories.RequiresCreation(world,level) ||
                        region && !TravelRules.RegionOnMap(world,map,level))
                        throw new InvalidOperationException($"Повторный вход в {level} отклонён: {error}");
                    var source=FactoryContentSources.Security(world,level);
                    string visited=StateJson.ToJson(world);
                    if(source==null || Prepare("missing")!=TravelNotice.Destination || StateJson.ToJson(world)!=visited ||
                        !ReferenceEquals(source,FactoryContentSources.Security(world,level)))
                        throw new InvalidOperationException("При отказе потеряна посещённая локация: "+level);
                }
                Debug.Log("Первый вход PASS: отказ, повтор, сохранение посещённого региона и данных карты для sewer, stable, factory:7.");
            }
            finally {FactoryContentSources.Clear();UnityEngine.Object.DestroyImmediate(root);}
        }

        public static void CheckDebugMenu()
        {
            GameLocalization.Initialize();WeaponCatalog.Load();
            string original=GameLocalization.CurrentLanguage;
            bool saved=PlayerPrefs.HasKey(GameLocalization.Preference);
            var root=new GameObject("Меню DEBUG",typeof(RectTransform));
            try
            {
                var session=root.AddComponent<CoopSession>();
                var host=new WorldState {seed=104,mechanismVersion=1,worldId="debug-panel"};
                FactoryPreparation.Create(host,FactoryCatalogAsset.Load(),0);
                var server=typeof(CoopSession).GetProperty("ServerWorld");
                server.SetValue(session,host);
                var view=DebugItemsView.Create(root.transform);
                var catalog=ItemTextCatalog.Load();
                string Title(string id)=>catalog.Name(id,nameof(RegionJourneyChecks));
                var panel=new DebugItemsPanel(view,session,new InventoryArtwork(),Title,()=>{},new MemoryAppearance());
                foreach(string code in new[]{"ru","en","ja","ru"})
                {
                    GameLocalization.Select(code);
                    panel.Open();
                    LocalizedUiText.BindTree(view.transform);
                    var rows=view.Content.GetComponentsInChildren<DebugItemRow>(true);
                    var maps=rows.Single(row=>row.name=="OpenRegions");
                    string label=GameLocalization.UiText("debug.openMaps","Открыть все карты",nameof(RegionJourneyChecks));
                    maps.Name.SetVerticesDirty();
                    if(!maps.gameObject.activeInHierarchy || !maps.Button.interactable || maps.Name.text!=label)
                        throw new InvalidOperationException($"DEBUG {code}: «{maps.Name.text}» вместо «{label}».");
                    view.Search.text=label;
                    if(!maps.gameObject.activeInHierarchy)throw new InvalidOperationException("Не найдена кнопка карт "+code);
                    view.Search.text=Title(LightTestItems.Flashlight);
                    var lamp=rows.Single(row=>row.name==LightTestItems.Flashlight);
                    if(!lamp.gameObject.activeInHierarchy || lamp.Name.text!=view.Search.text || maps.gameObject.activeSelf)
                        throw new InvalidOperationException($"DEBUG {code}: поиск фонарика «{view.Search.text}», строка «{lamp.Name.text}».");
                    view.Search.text="";
                    foreach(var row in rows)
                        if(row!=view.Row && row!=maps && row.Name.text!=Title(row.name))
                            throw new InvalidOperationException($"DEBUG {code}: неверное название {row.name} «{row.Name.text}».");
                    panel.Close();
                }
                var button=view.Content.GetComponentsInChildren<DebugItemRow>(true).Single(row=>row.name=="OpenRegions");
                session.ConfigureRules(WeaponCatalog.Rules);
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                var composer=(WorldTickComposer)typeof(CoopSession).GetField("tickComposer",flags).GetValue(session);
                WorldChanges.Track(host);
                composer.Next(host,_=>true);
                var seq=composer.Seq;
                var revision=host.revision;
                panel.Open();
                if(!button.Button.IsActive() || !button.Button.IsInteractable())
                    throw new InvalidOperationException("Команда открытия карт недоступна хосту.");
                // Не записывать контрольный мир на диск во время проверки меню.
                typeof(CoopSession).GetField("lastRecoveryAt",flags).SetValue(session,Time.unscaledTimeAsDouble);
                button.Button.onClick.Invoke();
                if(button.Button.interactable || host.revision!=revision+1 || composer.Seq!=seq+1 ||
                    WorldFactories.Find(host,WorldFactories.Sewer)==null || WorldFactories.Find(host,WorldFactories.Stable)==null ||
                    composer.Composition(WorldTickLists.Template(host)).Json!=StateJson.ToJson(host))
                    throw new InvalidOperationException("DEBUG не опубликовал обе карты одним изменением мира.");
                button.Button.onClick.Invoke();
                if(host.revision!=revision+1 || composer.Seq!=seq+1)
                    throw new InvalidOperationException("Повтор команды изменил уже открытые карты.");
                panel.Close();server.SetValue(session,null);panel.Open();
                if(button.gameObject.activeSelf)throw new InvalidOperationException("Гостю доступна команда хоста.");
                Debug.Log($"Debug menu PASS: {DebugItems.Build().Count} названий, поиск и карты хоста, ru/en/ja/ru.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);GameLocalization.Select(original);
                if(!saved){PlayerPrefs.DeleteKey(GameLocalization.Preference);PlayerPrefs.Save();}
            }
        }

        public static void CheckGuestMap()
        {
            GameLocalization.Initialize();Anatomy.Load();
            var host=new WorldState {seed=104,mechanismVersion=1,worldId="guest-regions"};
            FactoryPreparation.Create(host,FactoryCatalogAsset.Load(),0);
            FactoryPreparation.Create(host,FactoryCatalogAsset.Load(),1);
            host=StateJson.Copy(host);
            string originalFactories=StateJson.ToJson(host.factories.ToArray());
            var point=RoomTravelPointAuthoring.ReadAll(RoomAuthoring.Load("hub",host),"hub").Single(p=>p.kind==TravelPointKind.Map);
            var guest=new ActorState {id="guest",actorType="pony",anatomy="pony",player=true,connected=true,
                owner="guest",level="hub",health=100,Position=point.Bounds.center};
            host.actors.Add(guest);
            WorldChanges.Track(host);
            var sender=new WorldTickComposer();
            sender.Next(host,part=>WorldChanges.IsMarked(host,part));
            var receiver=new WorldTickReceiver();
            receiver.Reset(StateJson.Copy(host),sender.Seq);
            var live=StateJson.Copy(host);
            var root=new GameObject("Карта гостя",typeof(RectTransform));
            try
            {
                var session=root.AddComponent<CoopSession>();
                var worldProperty=typeof(CoopSession).GetProperty("World");
                worldProperty.SetValue(session,live);
                typeof(CoopSession).GetProperty("LocalActorId").SetValue(session,guest.id);
                var panel=new Remains.Presentation.WorldMapPanel(root.transform,session);
                var view=root.GetComponentInChildren<Remains.Presentation.WorldMapView>(true);
                ((RectTransform)root.transform).sizeDelta=new Vector2(1280,720);
                panel.Open(point);
                if(!panel.IsOpen || view.Sewer.gameObject.activeSelf || view.Stable.gameObject.activeSelf)
                    throw new InvalidOperationException("Карта до открытия регионов.");
                view.Factory.onClick.Invoke();
                if(!panel.CanTravel)throw new InvalidOperationException("Завод недоступен.");
                view.Visited[1].onClick.Invoke();
                if(view.Index.text!="1")throw new InvalidOperationException("Не выбран второй посещённый завод.");
                if(!FactoryPreparation.OpenDebugRegions(host))throw new InvalidOperationException("Регионы не созданы.");
                host.revision++;
                var tick=sender.Next(host,part=>WorldChanges.IsMarked(host,part));
                WorldTick accepted=null;
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,part=>
                {
                    if(receiver.Receive(part,out var received)==WorldTickReceiver.Result.Applied)accepted=received;
                });
                if(accepted==null)throw new InvalidOperationException("Не получены изменения регионов.");
                live=WorldTickLists.ShallowCopy(live);
                WorldTickApplier.Apply(live,receiver.LastParsed,ValidatedStateCopy.Copy);
                worldProperty.SetValue(session,live);
                var changes=WorldTickReceiver.Changes(accepted);
                typeof(CoopSession).GetMethod("DeliverChanged",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                    .Invoke(session,new object[]{changes,WorldTickReceiver.ChangedParts(accepted)});
                if(!panel.IsOpen || !panel.CanTravel || !view.Index.gameObject.activeSelf ||
                    !view.Sewer.gameObject.activeInHierarchy || !view.Stable.gameObject.activeInHierarchy)
                    throw new InvalidOperationException($"Карта гостя не обновилась. Изменения {changes}, регионов с заводом {live.factories.Count}.");
                if(view.Index.text!="1" || view.Visited.Count(b=>b.gameObject.activeInHierarchy)!=2 ||
                    StateJson.ToJson(live.factories.Take(2).ToArray())!=originalFactories)
                    throw new InvalidOperationException("Открытие регионов изменило посещённые заводы или выбор гостя.");
                panel.Close();
                panel.Open(point);
                CheckMapLabels(root.transform,panel,view);
                foreach(var land in new[]{WorldFactories.Sewer,WorldFactories.Stable})
                {
                    var button=land==WorldFactories.Sewer?view.Sewer:view.Stable;
                    button.onClick.Invoke();
                    if(!button.interactable || !panel.CanTravel || view.Index.gameObject.activeSelf ||
                        !view.Description.text.StartsWith(Remains.Presentation.WorldMapPanel.RegionName(land),StringComparison.Ordinal))
                        throw new InvalidOperationException("Не выбрана локация "+land);
                }
                panel.Close();
                Debug.Log($"Guest map PASS: {changes}, всего {live.factories.Count}");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        private static void CheckMapLabels(Transform root,WorldMapPanel panel,WorldMapView view)
        {
            var apply=typeof(GameLocalization).GetMethod("Apply",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            string previous=GameLocalization.CurrentLanguage;
            var failures=new List<string>();
            using var generator=new TextGenerator();
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    LocalizationFonts.ApplyTree(root);
                    LocalizedUiText.BindTree(root);
                    foreach(var button in new[]{view.Factory,view.Sewer,view.Stable})
                    {
                        button.onClick.Invoke();
                        if(!panel.CanTravel)throw new InvalidOperationException("Утерян маршрут "+button.name);
                        var label=button.GetComponentInChildren<UnityEngine.UI.Text>();
                        label.SetVerticesDirty();
                        LocalizedUiText.Bind(label);
                        if(button!=view.Factory)
                        {
                            string land=button==view.Sewer?WorldFactories.Sewer:WorldFactories.Stable;
                            if(label.text!=WorldMapPanel.RegionName(land))
                                throw new InvalidOperationException($"Подпись {land} на {language.code}: {label.text}");
                        }
                        Check(label);Check(view.Description);
                        void Check(UnityEngine.UI.Text text)
                        {
                            var size=text.rectTransform.rect.size;
                            generator.Populate(text.text,text.GetGenerationSettings(size));
                            if(string.IsNullOrWhiteSpace(text.text) || generator.characterCountVisible<text.text.TrimEnd().Length)
                                failures.Add($"{language.code} {button.name}/{text.name} {size} {generator.characterCountVisible}/{text.text.Length}");
                        }
                    }
                }
            }
            finally
            {
                apply.Invoke(null,new object[]{previous});
                LocalizationFonts.ApplyTree(root);view.Factory.onClick.Invoke();
            }
            if(failures.Count>0)throw new InvalidOperationException("Обрезан текст карты: "+string.Join(" | ",failures));
            Debug.Log($"Map labels PASS: {GameLocalization.Languages.Count} × 3, два сохранённых завода.");
        }

        public static void CheckDebugRegions()
        {
            WorldCatalogUiAuthoring.RegisterStrings();
            LocalizationOwnAuthoring.Apply("debug.openMaps");
            LocalizationOwnAuthoring.ValidateCoverage();
            var ui=UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection(GameLocalization.UiTable);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(ui.SharedData);
            foreach(var table in ui.StringTables)UnityEditor.AssetDatabase.SaveAssetIfDirty(table);
            var world=new WorldState {seed=104,mechanismVersion=1,worldId="debug-regions"};
            FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
            var point=RoomTravelPointAuthoring.ReadAll(RoomAuthoring.Load("hub",world),"hub").Single(p=>p.kind==TravelPointKind.Map);
            var original=StateJson.Copy(world);
            foreach(bool visited in new[]{false,true})
            {
                world=StateJson.Copy(original);
                if(visited)FactoryPreparation.CreateRegion(world,WorldFactories.Sewer);
                var existing=world.factories.ToArray();
                if(!FactoryPreparation.OpenDebugRegions(world) || world.factories.Count!=3 ||
                    existing.Any(f=>!world.factories.Contains(f)) || world.trials is {Count:>0})
                    throw new InvalidOperationException("Ошибка открытия регионов из DEBUG.");
                world=StateJson.Copy(world);
                if(FactoryPreparation.OpenDebugRegions(world) || !TravelRules.RegionOnMap(world,point,WorldFactories.Sewer) ||
                    !TravelRules.RegionOnMap(world,point,WorldFactories.Stable))
                    throw new InvalidOperationException("Не сохранены регионы DEBUG.");
            }
            Debug.Log("Debug regions PASS");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();GameLocalization.Initialize();
            var world=new WorldState {seed=104,mechanismVersion=1,worldId="region-journey"};
            var route=new[]{("factory:0","labirint","sewer"),("sewer","camp","stable"),("stable","telekin","hub")};
            var bedsBefore=new Dictionary<string,string>();
            void CheckBeds(string level,bool reloaded)
            {
                int count=level switch {"factory:0"=>55,"sewer"=>3,"stable"=>14,_=>throw new ArgumentException(level)};
                var beds=RoomLayout.Load(level,world).beds;
                if(beds.Length!=count || beds.Select(b=>b.id).Distinct().Count()!=count)
                    throw new InvalidOperationException($"Места отдыха {level}: ожидалось {count} разных ID, получено {beds.Length} мест.");
                foreach(var bed in beds)
                foreach(var pose in new[]{BedRest.Belly,BedRest.Back})
                {
                    var probe=new ActorState {level=level,connected=true,x=bed.x+bed.width*.5f,y=bed.y};
                    BedRest.LieDown(probe,bed,pose);
                    if(!BedRest.Active(probe) || probe.rest!=bed.id || probe.restPose!=pose || !Mathf.Approximately(probe.y,bed.y+bed.height) ||
                        probe.x<bed.x || probe.x>bed.x+bed.width)
                        throw new InvalidOperationException($"Ошибка отдыха {level}/{bed.id}, поза {pose}, получено {probe.rest}/{probe.restPose} ({probe.x:R},{probe.y:R}), опора [{bed.x:R},{bed.x+bed.width:R}] высота {bed.y+bed.height:R}.");
                }
                string data=StateJson.ToJson(beds);
                if(!reloaded) bedsBefore.Add(level,data);
                else if(bedsBefore[level]!=data) throw new InvalidOperationException($"Изменились места отдыха {level} после загрузки.");
            }
            var claims=new Dictionary<string,(string room,string box,string item)>();
            TravelPoint[] Points(string level)=>RoomTravelPointAuthoring.ReadAll(RoomAuthoring.Load(level,world),level);
            TravelPoint Map()=>Points("hub").Single(p=>p.kind==TravelPointKind.Map && WorldFactories.IsFactoryLevel(p.destination));

            var root=new GameObject("Маршрут по регионам");root.SetActive(false);
            var session=root.AddComponent<CoopSession>();
            var server=typeof(CoopSession).GetProperty(nameof(CoopSession.ServerWorld));
            var travel=new SessionTravel(session);
            void Cross(ActorState actor,TravelPoint point,string choice=null)
            {
                string to=choice??point.destination;
                actor.Position=point.kind==TravelPointKind.Interior?point.Arrival:point.Bounds.center;
                string error=point.Rejection(actor)??TravelRules.Rejection(actor,point.level,to,actor.generation,
                    actor.lifecycleSequence,false,point,world);
                if(error!=null || choice!=null && !TravelRules.RegionOnMap(world,point,to))
                    throw new InvalidOperationException($"Переход {point.id} в {to} отклонён. {error}");
                if(WorldFactories.RequiresCreation(world,to) && (!WorldFactories.IsExitRoom(point.level) || !WorldFactories.IsRegion(to)))
                    throw new InvalidOperationException("Неожиданная генерация "+to);
                error=PrepareVisit(travel,actor,point,to,out var arrival,out var layout,out var content);
                if(error!=null)throw new InvalidOperationException($"Прибытие {point.id} в {to} отклонено: {error}");
                if(!string.IsNullOrEmpty(point.arrivalPoint) && arrival?.id!=point.arrivalPoint)
                    throw new InvalidOperationException("Неверная точка прибытия "+point.arrivalPoint);
                RoomContentInstaller.Apply(world,content);
                LevelTimeMigration.Prepare(world,new[]{to});
                layout??=RoomLayout.Load(to,world);
                TravelRules.Apply(actor,to,layout,arrival);
            }

            try
            {
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                foreach(string id in new[]{"one","two"})
                    world.actors.Add(new ActorState {id=id,owner=id,level="hub",connected=true,player=true,anatomy="pony"});
                server.SetValue(session,world);
                var first=world.Find("one");
                Cross(first,Map());
                foreach(var (land,id,next) in route)
                {
                    if(first.level!=land || TravelRules.RegionOnMap(world,Map(),next))
                        throw new InvalidOperationException("Нарушена последовательность регионов на "+land);
                    CheckBeds(land,false);
                    var gate=Points(land).Single(p=>p.trialId==id);
                    Cross(first,gate);
                    var trial=world.trials[first.level];
                    var box=world.containers.Single(c=>c.id==trial.remaining.Keys.Single());
                    first.Position=box.Position;
                    ContainerInspectionRules.Apply(world,first,new ContainerInspectionContext(world,first,box),false,null,null,out var reason);
                    if(!trial.completed)throw new InvalidOperationException($"Не завершено {id}. {reason}");
                    string item=box.items.First(i=>ContainerAccess.VisibleTo(first,i)).id;
                    var inventory=new SharedInventory(world);
                    if(!inventory.PrepareClaim("take:"+id,box.id,item,first,out reason))
                        throw new InvalidOperationException($"Награда {id}. {reason}");
                    inventory.CommitGrant(world.pendingGrants.Single());
                    claims.Add(id,(first.level,box.id,item));
                    Cross(first,Points(first.level).Single(p=>p.id==gate.arrivalPoint));
                    Cross(first,Points(land).First(p=>WorldFactories.IsExitRoom(p.destination)));
                    Cross(first,Points(first.level).Single(p=>p.kind==TravelPointKind.Exit && p.destination==next));
                }
                FactoryContentSources.Clear();
                world=StateJson.Copy(world);
                server.SetValue(session,world);
                var second=world.Find("two");
                foreach(var (land,id,_) in route)
                {
                    if(land=="factory:0")Cross(second,Map());
                    else Cross(second,Map(),land);
                    CheckBeds(land,true);
                    Cross(second,Points(land).Single(p=>p.trialId==id));
                    var saved=claims[id];
                    var box=world.containers.Single(c=>c.id==saved.box);
                    second.Position=box.Position;
                    if(second.level!=saved.room || !world.trials[second.level].completed ||
                        box.items.Any(i=>i.id==saved.item) || InventoryStacks.Find(world.Find("one"),saved.item)==null ||
                        new SharedInventory(world).PrepareClaim("repeat:"+id,box.id,saved.item,second))
                        throw new InvalidOperationException("Изменился результат испытания "+id);
                    Cross(second,Points(second.level).Single(p=>p.kind==TravelPointKind.Interior && p.destination==land));
                    Cross(second,Points(land).Single(p=>p.kind==TravelPointKind.Exit && p.destination=="hub"));
                }
                if(world.Find("one").level!="hub" || second.level!="hub")
                    throw new InvalidOperationException("Игроки не вернулись в хаб.");
                Debug.Log("Region journey PASS: factory:0 -> sewer -> stable -> hub, 3 shared trials after reload.");
            }
            finally {FactoryContentSources.Clear();UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
