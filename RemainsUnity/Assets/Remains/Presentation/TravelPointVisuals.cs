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
        private GameObject boundInstance;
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
            Clear();if(instance==null) return;
            var room=instance.GetComponent<RoomAuthoring>();
            if(room==null)
            {
                boundInstance=instance;
                Debug.LogWarning($"Реестр изображений переходов не заполнен: room={instance.name}, нет сохранённой RoomAuthoring; контуры карты/выхода недоступны.",instance);
                return;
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
            if(instance.TryGetComponent<FactoryLevelRoot>(out var factory))
                foreach(var obj in factory.Objects)
                {
                    if(!factory.Prepared.Interiors.TryDestination(obj.Id,out _))continue;
                    var layers=factory.ObjectArtwork(obj);
                    if(layers==null || layers.Count==0)
                        Debug.LogWarning($"Нет изображения двери в подлокацию {obj.Id}.",factory);
                    else images.Add(obj.Id,layers[0]);
                }
            boundInstance=instance;
        }
        public Renderer Find(string id)=>id!=null && images.TryGetValue(id,out var image)?image:null;
        public void Clear() {images.Clear();mapLights.Clear();finishDoors.Clear();boundInstance=null;}
    }
}
