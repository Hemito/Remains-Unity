using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    [DefaultExecutionOrder(1000)] // Publish light after the actors have drawn their LateUpdate poses.
    public sealed class InteractionVisuals : MonoBehaviour
    {
        private CoopSession session;
        internal event Action<ContainerState> Shattered;
        public Func<ActorState,ActorState> PresentationActor {get;set;}
        private InteractionAdapter interactions;
        private GrenadeController grenades;
        private SimulationGeometry geometry;
        private ActorFrameIndex frameActors;
        // Flight prefabs per grenade, loaded when a flight of that grenade first appears.
        private readonly System.Collections.Generic.Dictionary<string,SpriteRenderer> grenadePrefabs=new(StringComparer.Ordinal);
        private ActorVisualLayers layers;
        private PropArtwork propArtwork;
        private WeaponShotAnimation shotAnimation;
        private Action<IReadOnlyList<SpriteEmission>> muzzleLighting;
        private readonly List<SpriteEmission> muzzleEmissions=new();
        private readonly List<string> muzzleSourceIds=new();
        private Action<AttackEvent,SpriteEmission> prepareMuzzleShadow;
        public IReadOnlyList<string> MuzzleSourceIds=>muzzleSourceIds;
        public void ConfigureMuzzleLighting(Action<IReadOnlyList<SpriteEmission>> publish,
            Action<AttackEvent,SpriteEmission> prepare=null)
        {muzzleLighting=publish;prepareMuzzleShadow=prepare;}
        private WeaponReloadAnimation reloadAnimation;
        private CasingEffects casingEffects;
        public CasingEffects Casing=>casingEffects;
        private HeldPropColorSource heldColors;
        private string refreshedWorld,refreshedBranch,refreshedLevel;private long refreshedHolders=-1;
        private PonyMagicActivitySource ponyMagic;
        public WeaponReloadAnimation ReloadAnimation=>reloadAnimation;
        private readonly Dictionary<string,Sprite> sprites=new();
        private readonly Dictionary<string,PropView> props=new();
        private readonly Dictionary<string,PropView> containers=new();
        private readonly Dictionary<string,WeaponView> weapons=new();
        private readonly Dictionary<string,SpriteRenderer> flights=new();
        private readonly HashSet<string> missingGraphics=new();
        private readonly HashSet<string> retainedProps=new(),retainedContainers=new(),retainedWeapons=new(),retainedFlights=new();
        private readonly List<string> removed=new();
        private readonly HashSet<string> movingBodies=new(StringComparer.Ordinal);
        private readonly List<string> settledBodies=new();
        public WeaponView FindWeapon(string actorId)=>weapons.TryGetValue(actorId,out var view)?view:null;
        public void ConfigureActorFrame(ActorFrameIndex actors)=>frameActors=actors;
        public void HideActorWeapon(string actorId)=>FindWeapon(actorId)?.SetVisible(false);
        public void AppendWeaponLightOccluders(List<LightOccluder> output)
            =>AppendWeaponLightOccluders(null,output);
        public void AppendWeaponLightOccluders(string actorId,List<LightOccluder> output)
        {
            if(actorId!=null)
            {
                if(weapons.TryGetValue(actorId,out var view)) AppendWeaponOccluder(actorId,view,output);
                return;
            }
            foreach(var pair in weapons) AppendWeaponOccluder(pair.Key,pair.Value,output);
        }
        private void AppendWeaponOccluder(string actorId,WeaponView view,List<LightOccluder> output)
        {
            var renderer=view.Artwork;
            if(!view.gameObject.activeInHierarchy || !renderer.enabled || renderer.forceRenderingOff || renderer.color.a<=0) return;
            // Only the cached physical weapon silhouette absorbs. Shot art may include emissive pixels.
            if(!sprites.TryGetValue(view.Id,out var sprite))
            {if(missingGraphics.Add("shadow:"+view.Id)) Debug.LogWarning($"Нет силуэта оружия для тени: actor={actorId}, weapon={view.Id}.",this);return;}
            output.Add(new LightOccluder(sprite,renderer.transform.localToWorldMatrix,renderer.color.a));
        }
        public PropView FindProp(string id)=>props.TryGetValue(id,out var view)?view:null;
        public PropView FindContainer(string id)=>containers.TryGetValue(id,out var view)?view:null;
        private readonly BodyShadowIndex bodyShadows=new();
        internal void CollectBodyShadowCasters(Rect area,float maxOffset,float maxScale,
            List<(WorldVisualKind Kind,string Id,Vector2 Center,LightOccluder Shape,bool WallMounted)> output)
            =>bodyShadows.Collect(area,maxOffset,maxScale,output);
        // Install once before a world is presented. This source is rebuilt in
        // the same event as view binding, before any first draw of a new epoch.
        public void ConfigureHeldAppearance(HeldPropColorSource source)
            =>ConfigureHeldAppearance(source,null);
        public void ConfigureHeldAppearance(HeldPropColorSource source,PonyMagicActivitySource magic)
        {
            if(session==null) throw new InvalidOperationException("Цвет удержания подключён до инициализации представлений.");
            if(heldColors!=null) throw new InvalidOperationException("Повторный источник цветов удержания в представлениях.");
            heldColors=source??throw new ArgumentNullException(nameof(source));ponyMagic=magic;Refresh();
        }
        public void Initialize(CoopSession session,InteractionAdapter adapter,GrenadeController grenades,SimulationGeometry geometry,ActorVisualLayers layers)
            =>Initialize(session,adapter,grenades,geometry,layers,null);
        public void Initialize(CoopSession session,InteractionAdapter adapter,GrenadeController grenades,SimulationGeometry geometry,ActorVisualLayers layers,WeaponReloadController reload)
        {
            this.session=session;interactions=adapter;this.grenades=grenades;this.layers=layers;this.geometry=geometry;
            propArtwork=new PropArtwork();
            grenadePrefabs["grenade"]=GrenadeArtwork.LoadPrefab();
            foreach(var pair in WeaponArtwork.Load()) sprites.Add(pair.Key,pair.Value);
            shotAnimation=gameObject.AddComponent<WeaponShotAnimation>();shotAnimation.Initialize(session);
            reloadAnimation=gameObject.AddComponent<WeaponReloadAnimation>();reloadAnimation.Initialize(session,reload);
            casingEffects=gameObject.AddComponent<CasingEffects>();casingEffects.Initialize(session,layers.Orders);
            ShotArtwork.Prepare();
            // World representations refresh after PrototypeRuntime publishes the shared visual order.
            // Deposit reservations can reconcile earlier within the same Changed event.
            session.Changed+=Refresh;
            if(interactions!=null) interactions.PropMoved+=OnPropMoved;
            grenades.Created+=OnGrenadeCreated;
            session.AttackReceived+=OnAttackReceived;
        }
        private void OnGrenadeCreated(GrenadeFlight flight)=>RefreshFlights(session.LocalActor?.level);
        private void OnAttackReceived(AttackEvent attack)
        {
                if(prepareMuzzleShadow!=null && shotAnimation.TryAttackEmission(attack,out var emission))
                    prepareMuzzleShadow(attack,emission);
                if(NpcNaturalAttack.IsNatural(attack) || attack.weapon=="mtrap-bite") return;
                if(Remains.Content.WeaponCatalog.IsMelee(attack.weapon) || Remains.Content.WeaponCatalog.IsExplosive(attack.weapon) || attack.level!=session.LocalActor?.level) return;
                if(Remains.Content.WeaponCatalog.Get(attack.weapon).projectileSpeed>0) return;
                float limit=Remains.Content.WeaponCatalog.Get(attack.weapon).stopAtTerrain?
                    ShotObstacles.Limit(geometry.Get(attack.level),attack.Origin,attack.End):1;
                if(Remains.Content.WeaponCatalog.Get(attack.weapon).stopAtFirstActor)
                    limit=AttackContacts.VisualLimit(session.World.actors,attack,session.World.friendlyFire,limit);
                if(!ShotArtwork.TryGet(attack.weapon,out var artwork)) return;
                var shot=new GameObject("Выстрел "+attack.id).AddComponent<ShotVisual>();
                shot.transform.SetParent(transform,true);
                shot.Initialize(attack,limit,artwork,session,layers.Orders);
        }
        private void OnDestroy()
        {
            if(interactions!=null) interactions.PropMoved-=OnPropMoved;
            if(session!=null) {session.Changed-=Refresh;session.AttackReceived-=OnAttackReceived;}
            if(grenades!=null) grenades.Created-=OnGrenadeCreated;
        }
        private void OnPropMoved(PropState prop,Vector2 previous)
        {
            if(props.ContainsKey(prop.id) || containers.ContainsKey(prop.id)) movingBodies.Add(prop.id);
        }
        private SpriteRenderer CreateGrenade(string name,string weapon)
        {
            if(!grenadePrefabs.TryGetValue(weapon,out var prefab)) grenadePrefabs[weapon]=prefab=GrenadeArtwork.LoadPrefab(weapon);
            var renderer=Instantiate(prefab,transform);renderer.name=name;
            ExplorationMemory.SetDetail(renderer);
            return renderer;
        }
        public int AppearanceRefreshes {get;private set;}
        private void Refresh()
        {
            string level=session.LocalActor?.level;
            // Flight removal is independent of actor and held-item appearance.
            if(level!=null && session.World!=null && level==refreshedLevel &&
                session.World.worldId==refreshedWorld && session.World.branchId==refreshedBranch &&
                !session.LastChange.Any(WorldChangeKind.Actors|WorldChangeKind.Containers|WorldChangeKind.Props|WorldChangeKind.Mines))
            {
                RefreshFlights(level);
                return;
            }
            AppearanceRefreshes++;
            if(session.World!=null && level!=null && heldColors==null)
                throw new InvalidOperationException("Не подключён источник цвета удержания: world="+session.World.worldId+", level="+level+".");
            heldColors?.Rebuild(session.World);
            var held=session.HeldBodiesForRefresh();
            ponyMagic?.Rebuild(session.World,heldColors,held);
            retainedProps.Clear();retainedContainers.Clear();retainedWeapons.Clear();retainedFlights.Clear();
            // The same body ID can resolve to a different sprite and motion history in another branch.
            // A new snapshot of the same branch must still reuse the current views.
            if(session.World==null || level==null || refreshedWorld!=session.World.worldId || refreshedBranch!=session.World.branchId)
            {
                Prune(props,retainedProps);Prune(containers,retainedContainers);
                movingBodies.Clear();settledBodies.Clear();
                refreshedWorld=session.World?.worldId;refreshedBranch=session.World?.branchId;
                refreshedLevel=null;
                if(session.World==null || level==null)
                {
                    Prune(weapons,retainedWeapons);Prune(flights,retainedFlights);
                    return;
                }
            }
            bool sameContext=level==refreshedLevel && !session.LastChange.Any(WorldChangeKind.Identity);
            bool holdersChanged=heldColors.Revision!=refreshedHolders;
            bool bodies=session.LastChange.Any(WorldChangeKind.Containers|WorldChangeKind.Props) || !sameContext;
            refreshedLevel=level;refreshedHolders=heldColors?.Revision??-1;
            // Only some bodies changed (physics moves a few every snapshot): update those views, not all ~1400.
            if(bodies && sameContext && session.LastChangedParts!=null)
            {
                bodies=false;
                foreach(string key in session.LastChangedParts)
                {
                    bool container=key.StartsWith("containers:",StringComparison.Ordinal);
                    if(!container && !key.StartsWith("props:",StringComparison.Ordinal)) continue;
                    string id=key.Substring(container?11:6);
                    var part=WorldProps.Find(session.World,id);
                    if(part==null) throw new InvalidOperationException($"Изменённое тело отсутствует в мире: {key}.");
                    if(part.level!=level) {Remove(container?(Dictionary<string,PropView>)containers:props,id);continue;}
                    if(part is ContainerState state) UpdateContainer(state,level);else UpdateProp(part,level);
                }
            }
            // A holder can move to another level before the release arrives. Only held views depend on holder metadata.
            if(!bodies && holdersChanged)
                foreach(var body in held)
                {
                    if(body.level!=level) continue;
                    var views=body is ContainerState?(Dictionary<string,PropView>)containers:props;
                    if(views.TryGetValue(body.id,out var view)) view.ApplyHeldAppearance(body,heldColors);
                }
            if(bodies)
            {
            foreach(var prop in session.World.props) if(prop.level==level) retainedProps.Add(prop.id);
            foreach(var container in session.World.containers) if(container.level==level) retainedContainers.Add(container.id);
            Prune(props,retainedProps);Prune(containers,retainedContainers);
            }
            foreach(var actor in session.World.actors)
                if(ActorPresence.IsPresent(actor) && !string.IsNullOrEmpty(actor.weapon) && Remains.Content.ActorTypes.Get(actor.actorType).hasWeapon && actor.level==level) retainedWeapons.Add(actor.id);
            Prune(weapons,retainedWeapons);
            if(bodies)
            {
            foreach(var container in session.World.containers) if(container.level==level) UpdateContainer(container,level);
            foreach(var prop in session.World.props) if(prop.level==level) UpdateProp(prop,level);
            }
            foreach(var actor in session.World.actors)
                if(ActorPresence.IsPresent(actor) && !string.IsNullOrEmpty(actor.weapon) && Remains.Content.ActorTypes.Get(actor.actorType).hasWeapon && actor.level==level)
                {
                    if(weapons.TryGetValue(actor.id,out var previous))
                    {
                        if(previous.Id==actor.weapon) {PrepareGrip(previous,actor);continue;}
                        previous.gameObject.SetActive(false);Destroy(previous.gameObject);
                    }
                    var created=CreateWeapon(actor);
                    if(frameActors!=null) created.SetVisible(false);
                    weapons[actor.id]=created;
                    PrepareGrip(created,actor);
                }
            RefreshFlights(level);
        }
        private void RefreshFlights(string level)
        {
            retainedFlights.Clear();
            if(level!=null)
                foreach(var flight in grenades.Flights)
                    if(flight.state.level==level)retainedFlights.Add(flight.state.id);
            Prune(flights,retainedFlights);
            if(level==null)return;
            foreach(var flight in grenades.Flights)
                if(flight.state.level==level && !flights.ContainsKey(flight.state.id))
                {
                    var view=CreateGrenade("Граната "+flight.state.id,flight.state.weapon);
                    view.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(layers.Orders,WorldVisualKind.Grenade,flight.state.id,null,view,flight.state.level,true);
                    flights.Add(flight.state.id,view);
                }
        }
        private void UpdateContainer(ContainerState container,string level)
        {
            if(!containers.TryGetValue(container.id,out var view))
            {view=propArtwork.CreateContainerView(container);if(view==null)return;view.transform.SetParent(transform,true);view.BindOrder(layers.Orders,WorldVisualKind.Container,container.id);containers.Add(container.id,view);}
            if(view.ObserveShellBreak(container)) Shattered?.Invoke(container);
            view.ApplyContainerAppearance(container);
            view.ApplyHeldAppearance(container,heldColors);
            BindBodyMotion(container,view,level);
        }
        private void UpdateProp(PropState prop,string level)
        {
            if(!props.TryGetValue(prop.id,out var view))
            {view=propArtwork.CreateView(prop.definition,prop.id,prop.width);view.transform.SetParent(transform,true);view.BindOrder(layers.Orders,WorldVisualKind.Prop,prop.id);props.Add(prop.id,view);}
            view.ApplyHeldAppearance(prop,heldColors);
            BindBodyMotion(prop,view,level);
        }
        private void BindBodyMotion(PropState body,PropView view,string level)
        {
            ExplorationMemory.SetDetail(view.Artwork);
            view.DrawMotion(body,session.LocalOwner,session.Pause.IsPaused(body.level),0);
            view.SetVisible(body.level==level);
            bodyShadows.Track(view,body is ContainerState?WorldVisualKind.Container:WorldVisualKind.Prop,body.id);
            if(view.MotionPending) movingBodies.Add(body.id);
        }
        private void Remove<T>(Dictionary<string,T> views,string id) where T:Component
        {
            if(!views.TryGetValue(id,out var view)) return;
            if(view is PropView body)bodyShadows.Forget(body);
            // Retire the order subscription before delayed destruction (or an EditMode removal without OnDestroy).
            if(view.TryGetComponent<WorldVisualOrderBinding>(out var binding))binding.Unbind();
            view.gameObject.SetActive(false);
            if(Application.isPlaying) Destroy(view.gameObject);else DestroyImmediate(view.gameObject);
            views.Remove(id);
        }
        private void Prune<T>(Dictionary<string,T> views,HashSet<string> retained) where T:Component
        {
            removed.Clear();
            foreach(var id in views.Keys) if(!retained.Contains(id)) removed.Add(id);
            foreach(var id in removed)
                Remove(views,id);
        }
        private WeaponView CreateWeapon(ActorState actor)
        {
            var view=Instantiate(Remains.Content.WeaponRigs.Prefab(actor.weapon));view.name="Оружие "+actor.id;
            var rest=view.ResolveRestSprite();SpriteArtworkMaterial.Prepare(rest);view.SetFrame(rest);
            sprites[actor.weapon]=rest;
            layers.Attach(actor.id,view.transform);return view;
        }
        private static bool LevitatedWeapon(ActorState actor)=>WeaponGripGlow.UsesLevitatedWeapon(actor);
        private void PrepareGrip(WeaponView view,ActorState actor)
        {
            ExplorationMemory.SetDetail(view.Artwork,ExplorationMemory.LayerForActor(actor,session.LocalActorId));
            if(!WeaponPose.FromHorn(actor) && LevitatedWeapon(actor)) view.PrepareGrip(Remains.Content.PonyAppearance.FromRgb(Remains.Content.PonyAppearance.Snapshot(actor).Magic));
        }
        private void DrawMovingBodies(string shownLevel,string localOwner)
        {
            settledBodies.Clear();
            foreach(string id in movingBodies)
            {
                var view=FindProp(id)??FindContainer(id);
                var body=view!=null?WorldProps.Find(session.World,id):null;
                if(body!=null)
                {
                    view.DrawMotion(body,localOwner,session.Pause.IsPaused(body.level),Time.deltaTime);
                    view.SetVisible(body.level==shownLevel);
                    bodyShadows.Track(view,body is ContainerState?WorldVisualKind.Container:WorldVisualKind.Prop,id);
                    if(view.MotionPending) continue;
                }
                settledBodies.Add(id);
            }
            foreach(string id in settledBodies) movingBodies.Remove(id);
        }
        private void Update()
        {
            using var frameSection=Remains.Diagnostics.FrameHitchLog.Section("InteractionVisuals.Update");
            muzzleEmissions.Clear();
            muzzleSourceIds.Clear();
            if(session?.World==null) return;
            string shownLevel=session.LocalActor?.level,localOwner=session.LocalOwner;
            using(Remains.Diagnostics.FrameHitchLog.Section("Тела: представления"))
                DrawMovingBodies(shownLevel,localOwner);
            int count=frameActors?.Frame.Count??session.World.actors.Count;
            for(int i=0;i<count;i++)
            {
                var canonicalActor=frameActors==null?session.World.actors[i]:frameActors.CurrentAt(i);
                if(canonicalActor==null || !weapons.TryGetValue(canonicalActor.id,out var view)) continue;
                var actor=PresentationActor?.Invoke(canonicalActor)??canonicalActor;
                if(!ActorPresence.IsPresent(actor) || ActorSessionRules.IsPassive(actor) || actor.level!=shownLevel)
                {view.SetVisible(false);continue;}
                if(RatForm.Active(actor) || string.IsNullOrEmpty(actor.weapon) || HeldItemSelection.HasSelection(actor) || Remains.Content.WeaponCatalog.IsGrenade(actor.weapon) && !actor.heldItemPoseValid) {view.SetVisible(false);continue;}
                if(!sprites.TryGetValue(actor.weapon,out var sprite))
                { if(missingGraphics.Add(actor.id+":"+actor.weapon)) Debug.LogWarning($"Отсутствует графика оружия {actor.weapon} у {actor.id}.",this);view.SetVisible(false);continue; }
                if(view.Id!=actor.weapon)
                {
                    if(missingGraphics.Add("binding:"+actor.id+":"+actor.weapon))
                        Debug.LogWarning($"Представление оружия не обновлено событием: actor={actor.id}, view={view.Id}, weapon={actor.weapon}.",this);
                    view.SetVisible(false);continue;
                }
                view.SetVisible(true);
                var artKey=view.RestKey;
                sprite=shotAnimation.Select(actor,sprite,ref artKey);
                sprite=reloadAnimation.Select(actor,sprite,ref artKey);
                view.SetFrame(sprite,artKey);
                var direction=WeaponPose.Direction(actor);
                var pose=WeaponPose.SampleRanged(actor);
                // A melee weapon in the hooves lies along its reach; a levitated one (WClub) hangs at its held point with the
                // blade toward the tip; one in an atlas socket (teeth) and firearms take the ranged pose.
                var melee=Remains.Content.WeaponCatalog.IsMelee(actor.weapon) && !Remains.Content.AtlasWeaponSockets.Enabled(actor)?Remains.Content.WeaponCatalog.Get(actor.weapon):null;
                if(melee!=null && melee.meleeAroundHold)
                {
                    var tip=new Vector2(actor.weaponTipX,actor.weaponTipY);var blade=tip-WeaponPose.HeldPoint(actor);
                    if(blade.sqrMagnitude<.000001f) blade=direction;
                    view.transform.position=tip-blade.normalized*melee.range;
                    view.transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(blade.y,blade.x)*Mathf.Rad2Deg);
                }
                else
                {
                    view.transform.position=melee!=null?WeaponPose.Origin(actor)+direction*(actor.weaponReach-sprite.bounds.max.x):pose.Root;
                    view.transform.rotation=Quaternion.Euler(0,0,pose.Angle);
                }
                view.SetMirrored(WeaponPose.Flip(actor));
                view.DrawGrip(!WeaponPose.FromHorn(actor) && LevitatedWeapon(actor) && view.gameObject.activeInHierarchy);
                if(view.gameObject.activeInHierarchy && shotAnimation.TryEmission(actor,sprite,view.transform.localToWorldMatrix,out var emission))
                {muzzleEmissions.Add(emission);muzzleSourceIds.Add("flash:"+shotAnimation.EmissionId(actor));}
            }
            foreach(var pair in flights) pair.Value.enabled=false;
            foreach(var flight in grenades.Flights) if(flights.TryGetValue(flight.message.id,out var view))
            {
                view.enabled=flight.message.level==shownLevel;view.transform.position=flight.position;
                view.transform.rotation=Quaternion.Euler(0,0,flight.state.angle);view.flipY=flight.state.mirrored;
            }
            shotAnimation.Step(Time.deltaTime);
            reloadAnimation.Step(Time.deltaTime);
            casingEffects.Step(Time.deltaTime);
        }
        private void LateUpdate() {using(Remains.Diagnostics.FrameHitchLog.Section("InteractionVisuals.LateUpdate")) muzzleLighting?.Invoke(muzzleEmissions);}
    }

}
