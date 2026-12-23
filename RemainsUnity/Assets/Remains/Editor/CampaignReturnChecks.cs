using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignReturnChecks
    {
        public static void CheckArtwork()
        {
            Anatomy.Load();
            WeaponCatalog.Load();
            ActorTypes.Load();
            PropImpactCatalog.Load();
            int count=CheckLevels(WorldMode.OriginalStory,new[]{"begin","surf"});
            count+=CheckLevels(WorldMode.StorySkipIntro,new[]{"nio","raiders","core","garages","mtn","minst","workshop","hql","comm","art","post","hql:back:1"});
            if(count!=52)throw new InvalidOperationException("Проверено точек "+count);
            Debug.Log($"CampaignReturnChecks Artwork PASS, изображений {count}.");
        }

        static int CheckLevels(WorldMode mode,string[] levels)
        {
            var world=NewGameWorld.Create(104,mode);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            int count=0;
            var updated=GameAssets.Load<Material>("Presentation/Passages/CheckpointUpdated");
            CheckMaterial(updated,12);
            foreach(string level in levels)
            {
                if(level!="begin" && level==WorldFactories.ParentLevel(level))FactoryPreparation.CreateRegion(world,level);
                var root=FactoryLevelRoot.Create(world,level);
                var visuals=new Remains.Presentation.TravelPointVisuals();
                try
                {
                    Layout(root,root.Authoring.TravelPoints(level,world));
                    root.InstantiateRooms();
                    visuals.Bind(root.gameObject);
                    var actor=new ActorState {id="viewer",player=true,connected=true,health=100,level=level,x=-100,y=-100};
                    visuals.Step(false,true,1,actor,world);
                    LevelTimeMigration.Prepare(world,new[]{level});
                    FactoryContentSources.Prepare(world,level);
                    if(level=="art")CheckpointLockChecks.Run(world,root,visuals,actor);
                    CheckpointChecks.Run(world,FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>());
                    foreach(var pair in root.Checkpoints)
                    {
                        var image=visuals.Find(pair.Value.id) as SpriteRenderer;
                        if(!image || !image.enabled || !image.sprite || image.gameObject.layer!=ExplorationMemory.SceneryLayer ||
                            Vector2.Distance(image.bounds.center,pair.Value.Bounds.center)>.001f ||
                            Vector2.Distance(image.bounds.size,pair.Value.Bounds.size)>.001f)
                            throw new InvalidOperationException("Не найдено изображение перехода "+pair.Value.id);
                        CheckMaterial(image.sharedMaterial,EnvironmentGraphics.Updated?12:1);
                        var block=new MaterialPropertyBlock();
                        image.GetPropertyBlock(block);
                        if(block.GetVector("_Motion").x!=-16.5f)
                            throw new InvalidOperationException("Створки не закрыты "+pair.Value.id);
                        actor.x=pair.Value.Bounds.center.x;
                        actor.y=pair.Value.y;
                        if(!CampaignCheckpoints.Select(world,actor,pair.Value,false))
                            throw new InvalidOperationException("Не выбрана точка "+pair.Value.id);
                        if(!visuals.Step(false,true,.5f,actor,world))
                            throw new InvalidOperationException("Нет сообщения активации "+pair.Value.id);
                        image.GetPropertyBlock(block);
                        if(block.GetVector("_Motion").x!=-27.95f)
                            throw new InvalidOperationException("Створки не раздвинулись "+pair.Value.id);
                        actor.x=-100;
                        if(visuals.Step(false,true,1,actor,world))
                            throw new InvalidOperationException("Повтор сообщения активации "+pair.Value.id);
                        image.GetPropertyBlock(block);
                        if(block.GetVector("_Motion").z!=1 || block.GetVector("_Star").z!=1)
                            throw new InvalidOperationException("Не завершилась активация "+pair.Value.id);
                        count++;
                    }
                }
                finally
                {
                    FactoryContentSources.Discard(world,level);
                    visuals.Clear();
                    UnityEngine.Object.DestroyImmediate(root.gameObject);
                }
            }
            return count;
        }

        static void CheckMaterial(Material material,int scale)
        {
            if(!material || !material.shader || material.shader.name!="Remains/Checkpoint" ||
                UnityEditor.ShaderUtil.ShaderHasError(material.shader))
                throw new InvalidOperationException("Не загружен материал контрольной точки, масштаб "+scale);
            foreach(var (key,width) in new[]{("_Panel",80),("_Left",47),("_Right",47),("_Rail",12),("_Lock",34)})
            {
                var image=material.GetTexture(key);
                if(!image || image.width!=width*scale || image.height!=(key=="_Lock"?34:120)*scale)
                    throw new InvalidOperationException($"Нет слоя {key} {width*scale}×{(key=="_Lock"?34:120)*scale} у {material.name}.");
            }
        }

        internal static void Layout(FactoryLevelRoot root,TravelPoint[] points)
        {
            string level=root.Prepared.Level;
            int expected=level switch
            {
                "art" or "garages" or "hql" or "minst"=>1,
                "comm" or "core" or "mtn" or "nio"=>2,
                "raiders" or "workshop"=>3,
                _=>0
            };
            if(root.ReturnPoints.Count!=expected || points.Count(p=>p.requiresOverlap && p.kind==TravelPointKind.Exit)!=expected)
                throw new InvalidOperationException($"Точки возврата {level}, ожидалось {expected}, найдено {root.ReturnPoints.Count}.");
            foreach(var pair in root.ReturnPoints)
            {
                var point=pair.Value;
                var marker=pair.Key;
                if(marker.Source.Type!="remains:obj:checkpoint" || !marker.Source.Params.TryGetValue("tele",out var flag) ||
                    flag!="1" || points.Single(p=>p.id==point.id)!=point || point.kind!=TravelPointKind.Exit ||
                    point.level!=level || point.destination!="hub" || point.arrivalPoint!="original:hub:worldMap" ||
                    point.holdSeconds!=1 || !point.requiresOverlap || Mathf.Abs(point.width-1.6f)>.001f ||
                    Mathf.Abs(point.height-2.4f)>.001f || Vector2.Distance(point.Bounds.center,marker.Position+Vector2.up*1.2f)>.001f ||
                    points.Any(p=>p!=point && p.destination=="hub" && p.Bounds.Overlaps(point.Bounds)))
                    throw new InvalidOperationException($"Неверная или дублированная точка возврата {level} {marker.Id} {point.Bounds}.");
            }
            if(expected>0)Debug.Log($"CampaignReturnChecks PASS {level}, точек возврата {expected}.");
        }

        internal static void Return(CampaignWalk route)
        {
            var actor=route.walker;
            var world=route.world;
            string level=actor.level;
            var points=FactoryContentSources.Require(world,level).TravelPoints(level,world);
            FactoryContentSources.EnterCampaignArea(world,actor);
            var exit=points.Single(p=>p.kind==TravelPointKind.Exit && p.requiresOverlap && p.Bounds.Overlaps(InventorySource.BodyBounds(actor)));
            route.CheckExit(exit);
            var target=InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),exit.Bounds.center,points,room:route.room);
            route.Check(target.kind==InteractionKind.Exit && target.id==exit.id && target.holdSeconds==1,"Выбор точки "+exit.id);
            var visitor=actor.Copy();
            visitor.x=exit.Bounds.xMax+Anatomy.Movement(visitor).width*.5f+.05f;
            route.Check(exit.Distance(visitor)<exit.range && exit.Rejection(visitor)==TravelNotice.Closer,
                "Возврат снаружи области "+exit.id);
            var hold=new TerminalHold();
            bool Step(bool start,bool held,double time)=>hold.Step(world,actor,exit.id,0,target.holdSeconds,
                start,held,false,time,out _);
            route.Check(!exit.AcceptsDuration(.99) && !Step(true,true,0) && !Step(false,true,.99) &&
                !Step(false,false,.01) && !Step(false,true,1) && !Step(true,true,0) && !Step(false,true,.5) &&
                hold.Step(world,actor,exit.id,0,target.holdSeconds,false,true,false,.5,out var duration) &&
                exit.AcceptsDuration(duration),"Удержание у "+exit.id);
            var map=RoomAuthoring.Load("hub",world).TravelPoints("hub",world).Single(p=>p.id==exit.arrivalPoint);
            var destination=RoomLayout.Load("hub",world);
            route.Check(map.HasLanding(destination,Anatomy.Movement(actor)),"Прибытие к карте из "+level);
            var position=actor.Position;
            TravelRules.Apply(actor,exit.destination,destination,map);
            route.Check(actor.level=="hub" && map.Interactable(world,actor,destination),"Карта после возвращения из "+level);
            route.Check(TravelRules.RegionOnMap(world,map,level) &&
                CampaignCheckpoints.MapLayer(world.campaign,actor,map,level)==level &&
                CampaignReturns.FromMap(world.campaign,actor,map,level,points)?.checkpointCode==exit.checkpointCode,
                "Повторный вход через карту "+level);
            Debug.Log($"CampaignReturnChecks Walk PASS {exit.id} {position} → {map.id} {actor.Position}.");
        }
    }
}
