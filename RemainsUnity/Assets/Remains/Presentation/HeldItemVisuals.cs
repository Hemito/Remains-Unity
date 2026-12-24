using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;
using Remains.Content;

namespace Remains.Presentation
{
    // Inventory/asset resolution runs on selection and transaction changes, not in Update.
    [DefaultExecutionOrder(1000)]
    public sealed class HeldItemVisuals : MonoBehaviour
    {
        private CoopSession session;
        public Func<ActorState,ActorState> PresentationActor {get;set;}
        private ActorVisualLayers layers;
        private InventoryArtwork artwork;
        private SpriteRenderer prefab;
        private readonly Dictionary<string,SpriteRenderer> views=new();
        private readonly Dictionary<string,string> definitions=new();
        private readonly HashSet<string> missing=new();
        private readonly HashSet<string> retained=new(StringComparer.Ordinal);
        private readonly List<string> removed=new();
        public SpriteRenderer Find(string actorId)=>views.TryGetValue(actorId,out var view)?view:null;
        public void Initialize(CoopSession value,ActorVisualLayers visualLayers)
        {
            session=value;layers=visualLayers;artwork=new InventoryArtwork();artwork.PrepareWorldMaterials();
            prefab=GameAssets.Load<SpriteRenderer>("Presentation/HeldItem");
            if(prefab==null) throw new InvalidOperationException("Нет сохранённого префаба удерживаемой вещи Presentation/HeldItem.");
            session.Changed+=Refresh;session.Deposits.Reconciled+=Refresh;
            Refresh();
        }
        private SpriteRenderer floorLight;
        private void RefreshFloorLight()
        {
            var state=session.World?.campaign;
            var actor=session.LocalActor;
            if(TunnelFlashlight.For(state,actor) is not {collected:false} lamp || TunnelOpening.Protected(state,actor))
            {
                if(floorLight)floorLight.enabled=false;
                return;
            }
            if(!floorLight)
            {
                if(!artwork.TryGet(LightTestItems.Flashlight,out var sprite))
                {
                    if(missing.Add(LightTestItems.Flashlight))
                        Debug.LogWarning($"Нет изображения {LightTestItems.Flashlight} на полу тоннеля для {actor.id}.",this);
                    return;
                }
                floorLight=Instantiate(prefab);
                floorLight.name=nameof(TunnelFlashlight);
                SpriteArtworkMaterial.Apply(floorLight,sprite);
                float scale=.6f/sprite.bounds.size.x;
                floorLight.transform.localScale=new Vector3(scale,scale,1);
            }
            var bounds=floorLight.sprite.bounds;
            float size=floorLight.transform.localScale.x;
            floorLight.transform.position=new Vector3(lamp.x-bounds.center.x*size,lamp.y+.02f-bounds.min.y*size,0);
            floorLight.enabled=true;
        }
        private void Refresh()
        {
            RefreshFloorLight();
            retained.Clear();
            if(session.World!=null)
            foreach(var actor in session.World.actors)
            {
                if(actor.level!=session.LocalActor?.level || !ActorPresence.IsPresent(actor) || ActorSessionRules.IsPassive(actor)) continue;
                var item=HeldItemSelection.Selected(actor);
                if(item==null || InventoryAvailability.Count(actor,item)<=0) continue;
                if(!artwork.TryGet(item.definition,out var sprite))
                {
                    if(missing.Add(actor.id+":"+item.definition))
                        Debug.LogWarning($"Нет графики удерживаемой вещи: actor={actor.id}, item={item.id}, definition={item.definition}. Изображение пропущено.",this);
                    continue;
                }
                retained.Add(actor.id);
                if(!views.TryGetValue(actor.id,out var view))
                {
                    view=Instantiate(prefab);view.name="Предмет в копытах "+actor.id;
                    layers.Attach(actor.id,view.transform);views.Add(actor.id,view);
                }
                if(!definitions.TryGetValue(actor.id,out var previous) || previous!=item.definition)
                {
                    SpriteArtworkMaterial.Apply(view,sprite);
                    // A held mine keeps its world size (original artwork scale); other items are shown icon-sized.
                    float scale=MineRules.PlacedWeapon(item.definition)!=null?1:DroppedItemTransfer.Width/sprite.bounds.size.x;
                    view.transform.localScale=new Vector3(scale,scale,1);
                    definitions[actor.id]=item.definition;
                }
                view.enabled=actor.heldItemPoseValid;
            }
            removed.Clear();
            foreach(var id in views.Keys) if(!retained.Contains(id)) removed.Add(id);
            foreach(var id in removed)
            {views[id].gameObject.SetActive(false);Destroy(views[id].gameObject);views.Remove(id);definitions.Remove(id);}
        }
        private void LateUpdate()
        {
            using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("HeldItemVisuals.LateUpdate");
            if(session?.World==null) return;
            foreach(var pair in views)
            {
                var canonical=session.World.Find(pair.Key);
                var actor=PresentationActor?.Invoke(canonical)??canonical;
                pair.Value.enabled=actor!=null && !RatForm.Active(actor) && HeldItemSelection.HasSelection(actor) && actor.heldItemPoseValid &&
                    ActorPresence.IsPresent(actor) && !ActorSessionRules.IsPassive(actor) && actor.level==session.LocalActor?.level;
                if(!pair.Value.enabled) continue;
                pair.Value.transform.position=HeldItemPose.Mount(actor);
                pair.Value.transform.rotation=Quaternion.Euler(0,0,actor.weaponAngle);pair.Value.flipY=actor.weaponFlipY;
            }
        }
        private void OnDestroy()
        {
            if(floorLight)Destroy(floorLight.gameObject);
            if(session==null) return;
            session.Changed-=Refresh;session.Deposits.Reconciled-=Refresh;
        }
    }
}
