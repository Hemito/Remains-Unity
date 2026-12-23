using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // Saved room nodes already render maps/exits. Bind once after room creation;
    // queries do not scan the scene, load assets or manufacture another image.
    public sealed class TravelPointVisuals
    {
        private readonly Dictionary<string,Renderer> images=new(StringComparer.Ordinal);
        private readonly Dictionary<string,ITravelDoorView> animatedDoors=new(StringComparer.Ordinal);
        private readonly Dictionary<string,SwingDoorModel> models=new(StringComparer.Ordinal);
        private ITravelDoorView departing,arriving;
        private GameObject boundInstance;

        // Travel still runs immediately. The destination shows the paired door closing even if
        // a fast local host commits the move before the first outgoing frame could render.
        public void RequestVia(Remains.Networking.SessionTravel travel,string id)
        {
            if(travel.Pending)return;
            travel.RequestVia(id);
            if(!travel.Pending)return;
            if(departing!=null && departing!=arriving)departing.SetPhase(0);
            animatedDoors.TryGetValue(id,out departing);
            if(departing==arriving)arriving=null;
        }
        public bool Step(bool pending,bool ready,float dt,Remains.Domain.ActorState actor=null,Remains.Domain.WorldState world=null)
        {
            if(!ready)return false;
            bool activated=false;
            if(checkpoints.Count!=0 && actor!=null && world?.campaign!=null)
                foreach(var checkpoint in checkpoints)activated|=checkpoint.Step(world,actor,dt);
            float speed=Mathf.Min(dt,.05f)/.42f;
            if(departing!=null)
            {
                departing.SetPhase(Mathf.MoveTowards(departing.Phase,pending?1:0,speed));
                if(!pending && departing.Phase<=0)departing=null;
            }
            if(arriving!=null)
            {
                arriving.SetPhase(arriving.Phase-speed);
                if(arriving.Phase<=0)arriving=null;
            }
            return activated;
        }
        private void RefreshStyle()
        {
            foreach(var checkpoint in checkpoints)checkpoint.Refresh();
            foreach(var model in models.Values)model.Prepare();
            foreach(var door in animatedDoors.Values)door.Refresh();
        }

        private readonly List<CheckpointView> checkpoints=new();
        private readonly List<Renderer> finishDoors=new();
        public void RefreshTrial(Remains.Domain.WorldState world,string level)
        {
            if(finishDoors.Count==0)return;
            bool open=Remains.Domain.TravelPoint.FinishOpen(world,level);
            foreach(var image in finishDoors)if(image.enabled!=open)image.enabled=open;
        }
        private readonly List<WorldLightEmission> mapLights=new();
        public void AppendMapLights(List<WorldLightEmission> target,Rect? area)
        {
            foreach(var light in mapLights)
            {
                var b=light.Bounds;
                if(!area.HasValue || area.Value.Overlaps(Rect.MinMaxRect(b.xMin-light.Reach,b.yMin-light.Reach,b.xMax+light.Reach,b.yMax+light.Reach)))
                    target.Add(light);
            }
        }
        public void Bind(GameObject instance)
        {
            if(instance!=null && instance==boundInstance) return;
            string arrival=departing?.Destination;
            Clear();if(instance==null) return;
            var room=instance.GetComponent<RoomAuthoring>();
            if(room==null)
            {
                boundInstance=instance;
                Debug.LogWarning($"Реестр изображений переходов не заполнен: room={instance.name}, нет сохранённой RoomAuthoring; контуры карты/выхода недоступны.",instance);
                return;
            }
            instance.TryGetComponent<FactoryLevelRoot>(out var factory);
            Sprite backSprite=null,exitSprite=null;
            if(factory)
            {
                backSprite=TrialDoors.Load(TrialDoors.Return).GetComponent<SpriteRenderer>().sprite;
                exitSprite=GameAssets.Load<Sprite>("Presentation/Travel/exit") ??
                    throw new InvalidOperationException("Нет исходного изображения выхода Presentation/Travel/exit.");
            }
            foreach(var point in instance.GetComponentsInChildren<RoomTravelPointAuthoring>(true))
            {
                if(!room.Included(point)) continue;
                string id=point.StableId;
                if(string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("У изображения перехода нет ID: "+point.name);
                if(images.ContainsKey(id)) throw new InvalidOperationException("Повторное изображение перехода: "+id);
                var renderer=point.GetComponent<Renderer>();
                if(renderer==null)
                    Debug.LogWarning($"Нет фактического Renderer перехода: room={instance.name}, id={id}, object={point.name}; контур недоступен.",point);
                else if(!point.IsMap)
                    renderer.gameObject.layer=ExplorationMemory.SceneryLayer;
                images.Add(id,renderer);
                if(point.IsTrialFinish && renderer!=null)finishDoors.Add(renderer);
                // TrialDoors also uses invisible return markers for scripted passages.
                if(factory && renderer is SpriteRenderer image && !point.IsMap && (image.enabled || point.IsTrialFinish))
                {
                    if(image.sprite==exitSprite)Register(id,new PassageView(image,"exit",null));
                    else if(image.sprite==backSprite)
                    {
                        bool back=point.IsTrialFinish || id==factory.Prepared.Level+":return";
                        Register(id,new PassageView(image,back?"doorout":"exit",null));
                    }
                }
                if(point.IsMap && renderer!=null)
                {
                    var b=renderer.bounds;
                    var samples=new Vector4[4];
                    for(int i=0;i<4;i++) samples[i]=new Vector4(b.center.x+(i%2-.5f)*b.extents.x,
                        b.center.y+(i/2-.5f)*b.extents.y,.25f,0);
                    mapLights.Add(new WorldLightEmission("map:"+id,samples,new Rect(b.min,b.size),
                        new Color(.015f,.12f,.035f),b.size.x,Mathf.Max(b.size.x,b.size.y)*.9f));
                }
            }
            if(instance.TryGetComponent<HubTemplateLevel>(out var hub))
                foreach(var door in hub.campDoors)images.Add(door.Key,door.Value);
            if(factory)
                foreach(var obj in factory.Objects)
                {
                    if(factory.Checkpoints.TryGetValue(obj,out var checkpoint))
                    {
                        if(checkpoint.hiddenCheckpoint)
                        {
                            factory.HideObjectArtwork(obj);
                            continue;
                        }
                        var view=new CheckpointView(factory.transform,checkpoint);
                        checkpoints.Add(view);
                        images.Add(checkpoint.id,view.Image);
                        if(factory.ReturnPoints.TryGetValue(obj,out var exit))images.Add(exit.id,view.Image);
                        continue;
                    }
                    bool linked=factory.Prepared.Interiors.TryDestination(obj.Id,out string destination);
                    if(factory.Prepared.Level==Remains.Domain.CampRooms.Bar && CampPassages.Rear(obj.Source) is {} front)
                    {
                        linked=true;
                        destination=front;
                    }
                    bool passage=obj.Source.Type is "remains:obj:doorboss" or "remains:obj:doorout" or "remains:obj:exit";
                    if(!linked && !passage)continue;
                    var layers=factory.ObjectArtwork(obj);
                    if(layers==null || layers.Count==0)
                        Debug.LogWarning($"Нет изображения двери в подлокацию {obj.Id}.",factory);
                    else if(passage)
                    {
                        if(!layers[0].enabled || animatedDoors.ContainsKey(obj.Id))continue;
                        Register(obj.Id,new PassageView(layers[0],obj.Source.Type.Substring("remains:obj:".Length),destination));
                    }
                    else if(obj.Source.Type=="remains:obj:indoor3")
                        Register(obj.Id,new VentDoorView(layers[0],factory.Catalog.Art,destination));
                    else if(SwingDoorView.Supports(obj.Source.Type))
                    {
                        if(!models.TryGetValue(obj.Source.Type,out var model))
                        {
                            string artId=factory.Catalog.Definitions.Require(obj.Source.Type,obj.Id).Art;
                            models.Add(obj.Source.Type,model=new SwingDoorModel(artId,factory.Catalog.Art));
                        }
                        Register(factory.Prepared.Level==Remains.Domain.CampRooms.Bar?destination+":return":obj.Id,new SwingDoorView(layers[0],model,destination));
                    }
                    else images.Add(obj.Id,layers[0]);
                }
            void Register(string id,ITravelDoorView view)
            {
                animatedDoors.Add(id,view);
                if(id==arrival){arriving=view;arriving.SetPhase(1);}
            }
            boundInstance=instance;
            if(Application.isPlaying && (animatedDoors.Count>0 || checkpoints.Count>0))EnvironmentGraphics.Changed+=RefreshStyle;
        }
        public Renderer Find(string id)
        {
            if(id==null)return null;
            if(animatedDoors.TryGetValue(id,out var door))return door.Visible;
            return images.TryGetValue(id,out var image)?image:null;
        }
        public void Clear()
        {
            EnvironmentGraphics.Changed-=RefreshStyle;
            foreach(var checkpoint in checkpoints)checkpoint.Release();
            checkpoints.Clear();
            foreach(var door in animatedDoors.Values)door.Release();
            departing=arriving=null;
            animatedDoors.Clear();models.Clear();
            images.Clear();mapLights.Clear();finishDoors.Clear();boundInstance=null;
        }
    }
}
