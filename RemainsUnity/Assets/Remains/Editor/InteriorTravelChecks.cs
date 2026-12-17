using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class InteriorTravelChecks
    {
        internal static void CheckPointer(WorldState world,TravelPoint point,ActorState actor,TravelPoint[] points)
        {
            var room=FactoryContentSources.Require(world,actor.level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var panels=FactoryContentSources.Security(world,actor.level).Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
            var hit=InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),point.Bounds.center,
                points,panels,room.beds,room);
            if(hit.kind!=InteractionKind.Exit || hit.id!=point.id)
                throw new InvalidOperationException($"Курсор над {point.id} выбрал {hit.kind}/{hit.id}.");
        }

        internal static void CheckRoundTrip(WorldState world,TravelPoint entrance,TravelPoint back)
        {
            var trial=FactoryContentSources.Require(world,back.level).GetComponent<FactoryLevelRoot>().Prepared.Trial;
            if(entrance.trialId!=trial?.id || back.trialId!=null)
                throw new InvalidOperationException("Неверная подпись входа "+entrance.id);
            if(trial!=null)
            {
                string name=Remains.Presentation.InteractionHint.TravelTitle(entrance,false);
                string done=Remains.Presentation.InteractionHint.TravelTitle(entrance,true);
                if(string.IsNullOrWhiteSpace(name) || name==trial.id || name!=TrialInstructions.Title(trial.id) ||
                    done==name || !done.Contains(name) || done.Contains("@1"))
                    throw new InvalidOperationException("Подпись испытания "+trial.id);
            }
            var traveler=new ActorState {id="visitor",player=true,connected=true,anatomy="pony",
                level=entrance.level,Position=entrance.Arrival,climbing=true,vy=1,jumpSupportRemaining=.08f};
            // Exercise the player delta separately from the populated world's placement and interaction checks.
            traveler.owner="guest";
            var observer=new ActorState {id="host",owner="host",connected=true,player=true,level=entrance.level};
            var authority=new WorldState {worldId=world.worldId,seed=world.seed};
            authority.actors.Add(observer);authority.actors.Add(traveler);
            var guest=StateJson.Copy(authority);
            var baseline=new WorldTickTexts(guest);
            var composer=new WorldTickComposer();
            composer.Next(authority,_=>true);
            void Cross(TravelPoint from,TravelPoint to)
            {
                int sequence=traveler.lifecycleSequence;
                string Reject(int lifecycle,TravelPoint point)=>TravelRules.Rejection(traveler,from.level,to.level,
                    traveler.generation,lifecycle,false,point,world);
                LevelTimeMigration.Prepare(world,new[]{to.level});
                var room=TravelLanding.Preview(world,to.level,RoomLayout.Load(to.level,world));
                if(!TravelRules.MatchesInterior(from,to) || from.Rejection(traveler)!=null ||
                    Reject(sequence,null)==null || Reject(sequence,from)!=null || !to.HasLanding(room,Anatomy.Movement(traveler)))
                    throw new InvalidOperationException("Неверный переход "+from.id+" → "+to.id);
                CheckPointer(world,from,traveler,FactoryContentSources.Require(world,from.level).TravelPoints(from.level));
                TravelRules.Apply(traveler,to.level,room,to);
                var tick=composer.Next(authority,_=>true);
                if(tick==null)throw new InvalidOperationException("Не отправлен переход "+from.id);
                var wire=StateJson.FromJson<WorldTick>(StateJson.ToJson(tick));
                WorldTickApplier.Apply(guest,WorldTickApplier.Parse(guest,wire,baseline),null);
                baseline.Apply(wire);
                var received=guest.Find(traveler.id);
                if(received.level!=to.level || received.Position!=to.Arrival || received.lifecycleSequence!=sequence+1 ||
                    guest.Find(observer.id).level!=entrance.level || guest.Find(observer.id).lifecycleSequence!=0 ||
                    baseline.Composition(WorldTickLists.Template(authority)).Json!=StateJson.ToJson(authority))
                    throw new InvalidOperationException("Переход гостя разошёлся с хостом "+from.id);
                if(traveler.level!=to.level || traveler.Position!=to.Arrival || traveler.lifecycleSequence!=sequence+1 ||
                    traveler.vx!=0 || traveler.vy!=0 || traveler.climbing || traveler.jumpSupportRemaining!=0 ||
                    BedRest.Active(traveler) || traveler.restPose!=null)
                    throw new InvalidOperationException("Неверное состояние после перехода "+from.id);
            }
            Cross(entrance,back);
            traveler.rest="prior-bed";
            traveler.restPose=BedRest.Belly;
            Cross(back,entrance);
            if(TravelRules.Rejection(traveler,entrance.level,back.level,traveler.generation,0,false,entrance,world)==null)
                throw new InvalidOperationException("Повторный запрос прежнего посещения "+entrance.id);
        }

        internal static void CheckFinish(WorldState world,RoomAuthoring room,TravelPoint[] points,TravelPoint entrance)
        {
            string level=entrance.destination;
            var root=room.GetComponent<FactoryLevelRoot>();
            if(root.Prepared.Trial==null)return;
            var markers=root.Objects.Where(p=>p.Source.Type=="remains:obj:doorout").ToArray();
            if(points.Count(p=>p.kind==TravelPointKind.TrialFinish)!=markers.Length)
                throw new InvalidOperationException("Неверное число финишных дверей "+level);
            if(markers.Length==0)return;
            var visuals=new Remains.Presentation.TravelPointVisuals();
            visuals.Bind(root.gameObject);
            var completed=Remains.Persistence.WorldTickLists.ShallowCopy(world);
            completed.trials=new System.Collections.Generic.Dictionary<string,TrialProgress>
                {[level]=Remains.Serialization.StateJson.Copy(new TrialProgress {id=root.Prepared.Trial.id,completed=true})};
            foreach(var marker in markers)
            {
                var point=points.Single(p=>p.kind==TravelPointKind.TrialFinish && p.id==marker.Id);
                var actor=new ActorState {id="visitor",player=true,connected=true,level=level,Position=marker.Position};
                var image=visuals.Find(point.id);
                bool Allowed(WorldState state)=>TravelRules.Rejection(actor,level,entrance.level,0,0,false,point,state)==null;
                visuals.RefreshTrial(world,level);
                if(image==null || image.enabled || Allowed(world) || point.Available(world) ||
                    !TravelRules.MatchesInterior(point,entrance) || point.Rejection(actor)!=null)
                    throw new InvalidOperationException("Недоступный или преждевременный выход "+point.id);
                visuals.RefreshTrial(completed,level);
                CheckPointer(completed,point,actor,points);
                if(!image.enabled || !Allowed(completed) || !point.Available(completed) ||
                    TravelRules.MatchesInterior(point,new TravelPoint {kind=TravelPointKind.Interior,id=entrance.id,
                        level=entrance.level,destination=level,arrivalPoint="other"}))
                    throw new InvalidOperationException("Ошибочный адрес выхода "+point.id);
                visuals.RefreshTrial(world,level);
                if(image.enabled)throw new InvalidOperationException("Выход остался видимым "+point.id);
            }
            Debug.Log("Trial finish PASS "+root.Prepared.Trial.id);
        }

        static void CheckChangedLanding()
        {
            var hull=Anatomy.Movement("pony");
            var point=new TravelPoint {level="entry",arrivalX=5,arrivalY=1};
            var block=new RoomWallBlock {id="floor",x=3,y=0,width=4,height=1,maxHealth=40,texture="wood"};
            var room=new RoomLayout {id="entry",spawnX=5,spawnY=1,left=0,right=10,bottom=-2,top=6,platforms=Array.Empty<RoomSurface>(),
                wallBlocks=new[]{block},ladders=Array.Empty<RoomLadder>()};
            var world=new WorldState();
            var floor=new WallBlockState {id=block.WorldId(room.id),health=40,maxHealth=40,level=room.id};
            world.wallBlocks.Add(floor);
            var door=new DoorState {id="entry:test",definition="door",surfaceTexture="metal",level=room.id,
                x=4,y=1,width=2,height=4};
            world.doors.Add(door);
            void Check(string expected)
            {
                string before=StateJson.ToJson(world);
                var projected=TravelLanding.Preview(world,room.id,room);
                if(TravelPoint.LandingRejection(projected,hull,point)!=expected ||
                    TravelPoint.LandingRejection(projected,hull,null)!=expected || room.platforms.Length!=0 || StateJson.ToJson(world)!=before)
                    throw new InvalidOperationException($"Прибытие: дверь {door.open}, опора {floor.health}, ожидалось {expected}.");
            }
            Check(TravelNotice.Blocked);door.open=true;Check(null);floor.health=0;Check(TravelNotice.Unsupported);
            Debug.Log("Travel landing PASS: дверь, целый и разрушенный пол, исходный мир не изменён.");
        }

        public static void ImportTravelNotices()
        {
            var fields=typeof(TravelNotice).GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static);
            WorldCatalogUiAuthoring.RegisterStrings();
            foreach(var field in fields)LocalizationOwnAuthoring.Apply("travel."+field.Name.ToLowerInvariant());
            LocalizationOwnAuthoring.ValidateCoverage();
            var ui=UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection(GameLocalization.UiTable);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(ui.SharedData);
            foreach(var table in ui.StringTables)UnityEditor.AssetDatabase.SaveAssetIfDirty(table);
            GameLocalization.Initialize();
            string original=GameLocalization.CurrentLanguage;
            int count=0;
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    GameLocalization.Select(language.code);
                    foreach(var field in fields)
                    {
                        string ru=(string)field.GetRawConstantValue();
                        string value=TravelNotice.Localize(TravelNotice.ForReply(ru));
                        if(TravelNotice.ForReply(ru)!=ru || string.IsNullOrWhiteSpace(value) || (language.code=="ru")!=(value==ru))
                            throw new InvalidOperationException($"Переход {field.Name}, язык {language.code}, текст {value}");
                        count++;
                    }
                }
            }
            finally{GameLocalization.Select(original);}
            if(TravelNotice.ForReply("debug-id")!=TravelNotice.Unavailable || TravelNotice.ForReply(null)!=null)
                throw new InvalidOperationException("Ошибка фильтрации ответов перехода.");
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            CheckChangedLanding();
            Debug.Log($"Travel notices PASS: {count}");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();GameLocalization.Initialize();
            FactoryEntranceAuthoring.Check();
            CheckChangedLanding();
            var world=new WorldState {seed=104,worldId="interior-check",mechanismVersion=1};
            const string parent="factory:0";
            var actor=new ActorState {id="viewer",player=true,connected=true,level=parent};
            var hull=Anatomy.Movement(actor);
            try
            {
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                TravelPoint[] Load(string level)
                {
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    var batch=RoomContentBatch.Read(room,level);
                    var layout=RoomLayout.Load(level,world);
                    var projected=TravelLanding.Preview(world,level,layout,batch);
                    RoomContentInstaller.Apply(world,batch);
                    LevelTimeMigration.Prepare(world,new[]{level});
                    var installed=TravelLanding.Preview(world,level,layout);
                    RoomSurface[] Surfaces(RoomLayout check)=>check.platforms.Concat(Enumerable.Range(0,check.dynamicSurfaces.Count)
                        .Select(i=>check.dynamicSurfaces.Pose(i).Current)).ToArray();
                    if(!Surfaces(projected).Select(p=>(p.x,p.y,p.width,p.height,p.sourceDoorId,p.sourceWallBlockId))
                        .SequenceEqual(Surfaces(installed).Select(p=>(p.x,p.y,p.width,p.height,p.sourceDoorId,p.sourceWallBlockId))))
                        throw new InvalidOperationException("После установки изменилась геометрия входа "+level);
                    var root=room.GetComponent<FactoryLevelRoot>();
                    var visuals=new Remains.Presentation.TravelPointVisuals();
                    visuals.Bind(root.gameObject);
                    var points=layout.travelPoints;
                    if(!ReferenceEquals(points,room.TravelPoints(level)) ||
                        !points.Select(p=>p.id).SequenceEqual(RoomTravelPointAuthoring.ReadAll(room,level).Select(p=>p.id)))
                        throw new InvalidOperationException("Точки геометрии не совпадают с источником "+level);
                    foreach(var p in points.Where(p=>p.kind==TravelPointKind.Interior))
                    {
                        if(visuals.Find(p.id)==null)throw new InvalidOperationException("Нет изображения "+p.id);
                        string error=FactoryArrival.Rejection(root.Prepared.Physics,hull,p.Arrival);
                        if(error!=null)throw new InvalidOperationException(p.id+" "+error);
                    }
                    return points;
                }
                var front=Load(parent);
                var routes=front.Where(p=>p.kind==TravelPointKind.Interior).ToArray();
                int trials=routes.Count(p=>p.destination.StartsWith(parent+":trial:",StringComparison.Ordinal));
                if(trials!=14 || routes.Count(p=>WorldFactories.IsExitRoom(p.destination))!=2 || routes.Length-trials!=33 || front.Count(p=>p.kind==TravelPointKind.Exit)!=1)
                    throw new InvalidOperationException("Нет входов или выхода в хаб.");
                foreach(var group in routes.GroupBy(p=>p.destination))
                {
                    var back=Load(group.Key);
                    CheckFinish(world,FactoryContentSources.Require(world,group.Key),back,group.First());
                    if(WorldFactories.IsExitRoom(group.Key) && !back.Any(p=>p.kind==TravelPointKind.Exit && p.destination==WorldFactories.Sewer))
                        throw new InvalidOperationException("Нет перехода в канализацию "+group.Key);
                    if(back.Count(p=>p.kind!=TravelPointKind.TrialFinish)!=group.Count()+(WorldFactories.IsExitRoom(group.Key)?1:0))throw new InvalidOperationException("Лишний выход "+group.Key);
                    foreach(var p in group)
                    {
                        var exit=back.Single(q=>q.id==p.arrivalPoint && q.arrivalPoint==p.id && q.destination==parent);
                        CheckRoundTrip(world,p,exit);
                    }
                }
                var savedBox=world.containers.First(c=>c.level!=parent && c.items.Count!=0);
                savedBox.items.Clear();
                string id=savedBox.id;
                var previous=FactoryContentSources.Require(world,savedBox.level).TravelPoints(savedBox.level);
                FactoryContentSources.Clear();
                world=Remains.Serialization.StateJson.Copy(world);
                var reloaded=Load(savedBox.level);
                if(ReferenceEquals(previous,reloaded) || world.containers.Single(c=>c.id==id).items.Count!=0 ||
                    !reloaded.Any(p=>p.destination==parent && routes.Any(r=>r.id==p.arrivalPoint && r.arrivalPoint==p.id)))
                    throw new InvalidOperationException("Повторный вход изменил содержимое или связь дверей "+id);
                Debug.Log($"InteriorTravelChecks PASS: пар {routes.Length}, испытаний {trials}, комнат {routes.Select(p=>p.destination).Distinct().Count()}.");
            }
            finally {FactoryContentSources.Clear();}
        }
    }
}
