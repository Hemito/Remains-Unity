using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    public sealed class MechanismVisuals : MonoBehaviour
    {
        private readonly Dictionary<string,GameObject> platforms=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(GameObject closed,GameObject opened)> buttons=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(Renderer closed,Renderer opened)> buttonRenderers=new(StringComparer.Ordinal);
        public Renderer FindButtonRenderer(string id)=>buttonRenderers.TryGetValue(id,out var renderers)?
            (renderers.opened.gameObject.activeInHierarchy?renderers.opened:renderers.closed):null;
        private CoopSession session;
        private PlatformSimulation simulation;
        private SimulationGeometry geometry;
        private RoomLayout visibleRoom;
        private readonly List<LiftFlowView> flows=new();
        private readonly List<(MechanismButtonState button,Transform closed,Transform opened)> targets=new();
        private void RefreshFlows()
        {
            if(flows.Count==0)return;
            bool paused=session.Pause.IsPaused(level);
            foreach(var flow in flows)flow.Refresh(paused);
        }
        private void BindFlows(RoomLayout room)
        {
            if(ReferenceEquals(room,visibleRoom))return;
            foreach(var flow in flows)Remove(flow.gameObject);
            flows.Clear();
            visibleRoom=room;
            if(room==null || (room.lifts.Length==0 && room.portals.Length==0))return;
            var prefab=GameAssets.Load<LiftFlowView>(LiftFlowView.Resource);
            if(prefab==null)throw new InvalidOperationException("Нет префаба потока "+LiftFlowView.Resource);
            foreach(var field in room.lifts)
            {
                if(field.Gravity>0)continue; // Reduced gravity has no upward stream.
                var flow=Instantiate(prefab,transform,false);
                flow.Bind(field);
                flows.Add(flow);
            }
            foreach(var portal in room.portals)
            {
                var flow=Instantiate(prefab,transform,false);
                flow.Bind(portal);
                flows.Add(flow);
            }
        }
        private WorldVisualOrderTable orders;
        private string worldId,level;
        private WorldState boundWorld;
        public void Initialize(CoopSession value,PlatformSimulation poses,WorldVisualOrderTable orderTable,SimulationGeometry rooms)
        {session=value;simulation=poses;geometry=rooms;session.Pause.Changed+=RefreshFlows;orders=orderTable??throw new ArgumentNullException(nameof(orderTable));session.Changed+=Reconcile;Reconcile();}
        private void Reconcile()
        {
            var world=session.World;string visible=session.LocalActor?.level;
            if(ReferenceEquals(world,boundWorld) && level==visible && !session.LastChange.Any(WorldChangeKind.Skeleton)) return;
            boundWorld=world;
            if(worldId!=world?.worldId || level!=visible) {Clear();worldId=world?.worldId;level=visible;}
            if(world==null || visible==null) return;
            BindFlows(geometry.Find(visible));
            RefreshFlows();
            var selectedPlatforms=world.movingPlatforms.Where(p=>!p.removed && p.level==visible).ToArray();
            var selectedButtons=world.mechanismButtons.Where(b=>!b.removed && !b.IsArea && b.trial?.action!="generator" && b.level==visible).ToArray();
            foreach(string id in platforms.Keys.Where(id=>!selectedPlatforms.Any(p=>p.id==id)).ToArray())
            {Remove(platforms[id]);platforms.Remove(id);}
            foreach(string id in buttons.Keys.Where(id=>!selectedButtons.Any(b=>b.id==id)).ToArray())
            {var old=buttons[id];Remove(old.closed);Remove(old.opened);buttons.Remove(id);buttonRenderers.Remove(id);}
            var catalog=MechanismCatalogAsset.Load();
            foreach(var platform in selectedPlatforms)
                if(!platforms.ContainsKey(platform.id)) platforms.Add(platform.id,Create(catalog.Platform(platform.definition).Prefab,"Платформа: "+platform.id,WorldVisualKind.Platform,platform.id));
            targets.Clear();
            foreach(var button in selectedButtons)
            {
                if(!buttons.TryGetValue(button.id,out var view))
                {
                    var type=catalog.Button(MechanismCatalogAsset.ArtworkId(button));
                    view=(Create(type.ClosedPrefab,"Кнопка: "+button.id,WorldVisualKind.Button,button.id),Create(type.OpenedPrefab,"Подсветка кнопки: "+button.id,WorldVisualKind.Button,button.id));buttons.Add(button.id,view);
                    var closed=view.closed.GetComponentInChildren<Renderer>(true);var opened=view.opened.GetComponentInChildren<Renderer>(true);
                    if(closed==null || opened==null) throw new InvalidOperationException("Кнопка без renderer: "+button.id);
                    closed.gameObject.layer=opened.gameObject.layer=ExplorationMemory.DetailLayer;
                    MechanismArtwork.Bind(type.Id,closed,opened);
                    buttonRenderers.Add(button.id,(closed,opened));
                }
                view.closed.transform.localPosition=view.opened.transform.localPosition=new Vector3(button.x,button.y,0);
                if(button.trial?.motion!=null)targets.Add((button,view.closed.transform,view.opened.transform));
                view.closed.SetActive(!button.pressed);view.opened.SetActive(button.pressed);
            }
            DrawPlatforms();
        }
        private GameObject Create(GameObject prefab,string title,WorldVisualKind kind,string id)
        {
            if(prefab==null) throw new InvalidOperationException("Нет сохранённой графики механизма: "+title);
            var view=Instantiate(prefab,transform);view.name=title;
            var group=view.GetComponent<SortingGroup>();if(group==null) group=view.AddComponent<SortingGroup>();
            view.AddComponent<WorldVisualOrderBinding>().Initialize(orders,kind,id,group);
            return view;
        }
        private void LateUpdate() {using(Remains.Diagnostics.FrameHitchLog.Section("MechanismVisuals.LateUpdate")) DrawPlatforms();}
        private void DrawPlatforms()
        {
            if(targets.Count>0 && session.LevelTime.HasLocal(level))
            {
                double now=session.LevelTime.ReadLocal(level);
                foreach(var target in targets)
                {
                    var offset=target.button.trial.motion.Offset(now);
                    target.closed.localPosition=target.opened.localPosition=new Vector3(target.button.x+offset.x,target.button.y+offset.y,0);
                }
            }
            foreach(var pair in platforms)
                if(simulation.TrySample(pair.Key,out var sample)) pair.Value.transform.localPosition=new Vector3(sample.Anchor.x,sample.Anchor.y,0);
                else throw new InvalidOperationException("Нет физического положения изображения платформы: "+pair.Key);
        }
        private static void Remove(GameObject view) {view.SetActive(false);Destroy(view);}
        private void Clear()
        {targets.Clear();BindFlows(null);foreach(var view in platforms.Values) Remove(view);foreach(var view in buttons.Values) {Remove(view.closed);Remove(view.opened);}platforms.Clear();buttons.Clear();buttonRenderers.Clear();}
        private void OnDestroy() {if(session!=null){session.Changed-=Reconcile;session.Pause.Changed-=RefreshFlows;}}
    }
}
