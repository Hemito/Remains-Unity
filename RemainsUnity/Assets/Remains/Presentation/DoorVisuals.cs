using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using Remains.Content;

namespace Remains.Presentation
{
    public sealed class DoorVisuals : MonoBehaviour
    {
        private sealed class Entry
        {
            public DoorView view;public long revision;public bool open,destroyed,pendingArtwork;
            public long? predictedFromRevision;
            public AudioClip pendingSound;public long soundRevision;public string soundLevel;public Vector2 soundPosition;
        }
        private readonly Dictionary<string,Entry> views=new(StringComparer.Ordinal);
        private readonly Dictionary<string,DoorView> prefabs=new(StringComparer.Ordinal);
        private CoopSession session;
        private GameplayAudio playback;
        private WorldVisualOrderTable orders;
        private Func<bool> canPublishArtwork;
        private bool hasPendingArtwork;
        private string worldId,branchId,level;
        public int SoundChanges {get;private set;}
        public int PlayedSounds {get;private set;}
        // Read-only observation of a started voice; observers must not reconcile views here.
        // The version identifies its transition, including if a later HP-only version arrived.
        public event Action<string,long> SoundPlayed;
        internal event Action<DoorState> Shattered;
        public int Count=>views.Count;
        public DoorView Find(string id)=>views.TryGetValue(id,out var entry)?entry.view:null;
        // Explicit registration supports startup content/mods and isolated checks.
        // Missing IDs still require their exact Resources prefab; no substitute is chosen.
        public void RegisterPrefab(DoorView prefab)
        {
            if(prefab==null || prefab.Definition==null || prefab.Artwork==null) throw new ArgumentException("Регистрация проёма требует определение и изображение.");
            prefab.Definition.Validate();
            if(prefabs.ContainsKey(prefab.Definition.Id)) throw new InvalidOperationException("Повторный префаб проёма: "+prefab.Definition.Id);
            prefabs.Add(prefab.Definition.Id,prefab);
        }
        public void Initialize(CoopSession value,GameplayAudio audio,WorldVisualOrderTable orderTable,Func<bool> canPublishArtwork=null)
        {
            session=value;playback=audio;orders=orderTable??throw new ArgumentNullException(nameof(orderTable));
            this.canPublishArtwork=canPublishArtwork;session.Changed+=Refresh;Refresh();
        }
        public void PublishPreparedArtwork()
        {
            if(!hasPendingArtwork || canPublishArtwork?.Invoke()==false)return;
            foreach(var pair in views)
            {
                var entry=pair.Value;
                if(entry.pendingArtwork)
                {
                    entry.view.Show(entry.open,entry.destroyed);entry.view.Artwork.enabled=true;entry.pendingArtwork=false;
                    PlayPendingSound(pair.Key,entry);
                }
            }
            hasPendingArtwork=false;
        }
        private void PlayPendingSound(string id,Entry entry)
        {
            var clip=entry.pendingSound;entry.pendingSound=null;
            if(clip!=null && playback!=null && playback.PlayContact(clip,entry.soundLevel,entry.soundPosition,1))
            {PlayedSounds++;SoundPlayed?.Invoke(id,entry.soundRevision);}
        }
        public void SetOrders(WorldVisualOrderTable value,Func<bool> artworkReady=null)
        {
            orders=value??throw new ArgumentNullException(nameof(value));
            if(session==null) canPublishArtwork=artworkReady;
        }
        // Door revisions and queued transitions are local to a single branch.
        private bool SameContext(WorldState world,string visibleLevel)=>
            worldId==world?.worldId && branchId==world?.branchId && level==visibleLevel;
        // Door views change only with doors, the visible level or the world (CoopSession.LastChange).
        private void Refresh()
        {
            if(!session.LastChange.Any(WorldChangeKind.Doors) && SameContext(session.World,session.LocalActor?.level)) return;
            Reconcile(session.World,session.LocalActor?.level);
        }
        public void Reconcile(WorldState world,string visibleLevel)
        {
            if(session==null)
            {
                if(orders==null) throw new InvalidOperationException("Изолированная проверка проёмов требует явную таблицу SetOrders.");
                orders.Reconcile(world,visibleLevel);
            }
            if(!SameContext(world,visibleLevel))
            {Clear();worldId=world?.worldId;branchId=world?.branchId;level=visibleLevel;}
            if(world==null || visibleLevel==null) {Clear();return;}
            bool publish=canPublishArtwork?.Invoke()!=false;
            var selected=world.doors.Where(d=>d.level==visibleLevel).ToArray();
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var door in selected)
            {
                door.Validate();
                if(!ids.Add(door.id)) throw new InvalidOperationException("Повторный ID изображения двери: "+door.id);
            }
            foreach(string id in views.Keys.Where(id=>!ids.Contains(id)).ToArray()) Remove(id);
            foreach(var door in selected)
            {
                // Урон и команда укрытия могут независимо получить один номер.
                // Снимок хоста заменяет локальный прогноз вплоть до его исходной ревизии.
                bool correction=false;
                if(views.TryGetValue(door.id,out var old))
                {
                    correction=old.predictedFromRevision.HasValue && !door.predictedFromRevision.HasValue;
                    if(door.revision<(correction ? old.predictedFromRevision.Value : old.revision))continue;
                    if(!correction && old.destroyed && !door.Destroyed)
                        throw new InvalidOperationException($"Проём {door.id}: новая версия {door.revision} пытается отменить разрушение.");
                    if(old.view.Definition.Id!=door.definition)
                    {
                        if(door.revision==old.revision) throw new InvalidOperationException($"Проём {door.id}: определение изменилось без новой версии {door.revision}.");
                        Remove(door.id);
                    }
                }
                bool exists=views.TryGetValue(door.id,out var entry);
                if(!exists)
                {
                    if(!prefabs.TryGetValue(door.definition,out var prefab))
                    {
                        prefab=GameAssets.Load<DoorView>("Presentation/Doors/"+door.definition);
                        if(prefab==null || prefab.Definition==null || prefab.Definition.Id!=door.definition)
                            throw new InvalidOperationException($"Нет префаба двери: id={door.id}, type={door.definition}, level={door.level}.");
                        prefab.Definition.Validate();prefabs.Add(door.definition,prefab);
                    }
                    entry=new Entry {view=Instantiate(prefab,transform),revision=door.revision,open=door.open,destroyed=door.Destroyed};
                    if(orders==null) throw new InvalidOperationException("Изображения проёмов требуют общую таблицу слоёв.");
                    entry.view.BindOrder(orders,door.id);
                    entry.view.name="Дверь: "+door.id;views.Add(door.id,entry);
                }
                if(exists && !correction && door.revision==entry.revision && (entry.open!=door.open || entry.destroyed!=door.Destroyed))
                    throw new InvalidOperationException($"Проём {door.id}: снимок противоречит необратимому состоянию или версии {entry.revision}/{door.revision}.");
                if(EnclaveBattle.Hangar(door.level))
                    entry.view.Artwork.color=door.Destroyed || door.coverSignal==0?Color.white:
                        door.coverSignal>0?new Color(1,.36f,.36f):new Color(.36f,1,.46f);
                entry.view.transform.localPosition=new Vector3(door.x+door.width*.5f,door.y,0);
                var size=entry.view.Definition.Size;
                entry.view.transform.localScale=new Vector3(door.width/size.x,door.height/size.y,1);
                if(publish)
                {
                    entry.view.Show(door);entry.view.Artwork.enabled=true;entry.pendingArtwork=false;
                }
                else
                {
                    if(!exists)entry.view.Artwork.enabled=false;
                    entry.pendingArtwork=true;hasPendingArtwork=true;
                }
                if(exists && (correction || door.revision>entry.revision))
                {
                    if(!entry.destroyed && door.Destroyed) Shattered?.Invoke(door);
                    bool transition=entry.destroyed!=door.Destroyed || entry.open!=door.open;
                    var clip=!entry.destroyed && door.Destroyed?entry.view.Definition.DestroySound:
                        !door.Destroyed && door.open!=entry.open?(door.open?entry.view.Definition.OpenSound:entry.view.Definition.CloseSound):null;
                    // Only the latest unpublished transition is audible; an obsolete open must
                    // not play after a newer close/destroy, including transitions without a clip.
                    if(transition)entry.pendingSound=null;
                    if(clip!=null)
                    {
                        SoundChanges++;
                        entry.pendingSound=clip;entry.soundRevision=door.revision;entry.soundLevel=door.level;
                        entry.soundPosition=new Vector2(door.x+door.width*.5f,door.y+door.height*.5f);
                    }
                }
                entry.predictedFromRevision=door.predictedFromRevision;
                entry.revision=door.revision;entry.open=door.open;entry.destroyed=door.Destroyed;
                if(publish)PlayPendingSound(door.id,entry);
            }
        }
        private void Remove(string id)
        {var entry=views[id];entry.view.gameObject.SetActive(false);if(Application.isPlaying) Destroy(entry.view.gameObject);else DestroyImmediate(entry.view.gameObject);views.Remove(id);}
        private void Clear() {foreach(string id in views.Keys.ToArray()) Remove(id);hasPendingArtwork=false;}
        private void OnDestroy() {if(session!=null) session.Changed-=Refresh;}
    }
}
