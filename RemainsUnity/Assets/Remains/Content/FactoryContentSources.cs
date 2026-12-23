using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // Session-owned, inactive authored sources. Prepare is a loading operation;
    // Require only reads already prepared sources and must never generate in a frame loop.
    public static class FactoryContentSources
    {
        private sealed class Entry
        {
            public FactoryLevelRoot root;
            public FactorySecurity security;
            public CampaignAreas campaign;
            public IReadOnlyDictionary<string,string> safeDoors;
            public IReadOnlyDictionary<string,FactoryPlacedObject> doorRacks;
            public HashSet<string> exitDoors;
            public int seed,zombieBiome;
            public string definition,fingerprint,layout,lootLedger;
            public bool Matches(WorldState world,WorldFactory factory)=>root!=null && seed==world.seed && zombieBiome==factory.zombieBiome &&
                definition==factory.definition && fingerprint==factory.contentFingerprint && layout==factory.layout &&
                (FactoryContainerAdapter.LootRecorded(world,root.Prepared.Level) ||
                 lootLedger==Remains.Serialization.StateJson.ToJson(world.factoryLootLimits));
        }
        private static readonly Dictionary<(string world,string level),Entry> sources=new();
        public static bool IsGenerated(WorldState world,string level)=>
            world!=null && WorldRooms.Definition(world,level)==FactoryCatalogAsset.DefinitionId;
        public static void Prepare(WorldState world,IEnumerable<string> levels)
        {
            foreach(string level in levels) Prepare(world,level);
        }
        public static void Prepare(WorldState world,string level)
        {
            if(!IsGenerated(world,level)) return;
            if(string.IsNullOrWhiteSpace(world.worldId)) throw new InvalidOperationException("Подготовка завода: не задан ID мира.");
            var factory=WorldFactories.Find(world,WorldFactories.ParentLevel(level))??throw new InvalidOperationException($"Мир {world.worldId}: отсутствует раскладка {level}.");
            var key=(world.worldId,level);
            if(sources.TryGetValue(key,out var current) && current.Matches(world,factory))
            {
                if(current.root.Catalog.ContentFingerprint!=factory.contentFingerprint)
                    throw new InvalidOperationException($"Мир {world.worldId}: изменился контент подготовленного завода {level}.");
                return;
            }
            // Create validates the stored selection and content before replacing a source.
            FactoryLevelRoot root;
            using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: создание корня")) root=FactoryLevelRoot.Create(world,level);
            try
            {
                root.name=$"Подготовленные данные {world.worldId}: {level}";
                root.gameObject.SetActive(false);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: инстансы комнат")) root.InstantiateRooms();
                if(!root.TryGetComponent<FactoryDoorAdapter>(out var doors))
                    throw new InvalidOperationException("Нет сериализованного адаптера дверей корня: "+level);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: двери")) doors.Install(root,world);
                if(!root.TryGetComponent<FactoryMechanismAdapter>(out var mechanisms))
                    throw new InvalidOperationException("Нет сериализованного адаптера механизмов корня: "+level);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: механизмы")) mechanisms.Install(root);
                if(!root.TryGetComponent<FactoryPropAdapter>(out var props))
                    throw new InvalidOperationException("Нет сериализованного адаптера физических объектов корня: "+level);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: тела")) props.Install(root);
                if(!root.TryGetComponent<FactoryContainerAdapter>(out var containers))throw new InvalidOperationException("Нет сериализованного адаптера контейнеров завода: "+level);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: контейнеры")) containers.Install(root,world);
                // One plan of the random room enemies for the three adapters that place its units.
                bool home=WorldFactories.ParentLevel(level)=="pi";
                List<FactoryRandomEncounters.Encounter> plan;
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: случайные враги")) plan=FactoryRandomEncounters.Plan(root);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: мины")) FactoryMineAdapter.Install(root,plan);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: ловушки")) FactoryHazardAdapter.Install(root,plan,doors.DoorRacks);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: существа")) if(!home)FactoryCreatureAdapter.Install(root,plan,factory.zombieBiome);
                if(home)Debug.LogWarning($"Кампания {level}: мирное Стойло Пи, дружественные жители и охрана пока без отдельных моделей и поведения.");
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: шипы")) FactorySpikeAdapter.Install(root);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: кровати")) FactoryRestAdapter.Install(root);
                var security=new FactorySecurity(root,plan);
                if(world.campaign!=null)security.PlacePhoenixes(root);
                sources[key]=new Entry {root=root,campaign=world.campaign==null?null:new CampaignAreas(root),safeDoors=doors.SafeDoors,doorRacks=doors.DoorRacks,exitDoors=TrialSwitchLayout.ExitDoors(root),security=security,seed=world.seed,zombieBiome=factory.zombieBiome,definition=factory.definition,fingerprint=factory.contentFingerprint,layout=factory.layout,
                    lootLedger=Remains.Serialization.StateJson.ToJson(world.factoryLootLimits)};
            }
            catch {Release(root);throw;}
            if(current!=null) Release(current.root);
        }
        public static RoomAuthoring Require(WorldState world,string level)
        {
            if(world==null) throw new ArgumentNullException(nameof(world));
            var factory=WorldFactories.Find(world,WorldFactories.ParentLevel(level))??throw new InvalidOperationException($"Мир {world.worldId}: отсутствует раскладка {level}.");
            if(!sources.TryGetValue((world.worldId,level),out var entry) || !entry.Matches(world,factory))
                throw new InvalidOperationException($"Завод ещё не подготовлен или изменился: world={world.worldId}, level={level}. Выполните явную подготовку при загрузке.");
            return entry.root.Authoring;
        }
        internal static RoomFormat.RoomFile ListenerRoom(WorldState world,ActorState actor)=>
            world!=null && actor?.level!=null && sources.TryGetValue((world.worldId,actor.level),out var source) &&
            // На стыке пол принадлежит нижней комнате. Слушатель находится внутри корпуса, выше копыт.
            source.root!=null?source.root.Prepared.Grid.At(actor.x,actor.y+Anatomy.Movement(actor).height*.5f)?.Template:null;

        internal static string SceneMusic(WorldState world,string level,RoomFormat.RoomFile room)=>
            room!=null && world?.campaign!=null && level!=null && sources.TryGetValue((world.worldId,level),out var source)
                ?source.campaign?.Music(world.campaign,level,room):null;

        internal static (string key,bool hero) OpponentName(WorldState world,ActorState actor)=>
            world!=null && actor is {player:false,level:not null,id:not null} &&
            sources.TryGetValue((world.worldId,actor.level),out var source) &&
            source.root.OpponentNames.TryGetValue(actor.id,out var name)?name:default;

        internal static CampaignLevelAdvice LevelAdvice(WorldState world,ActorState actor)=>
            actor?.level!=null && world?.campaign!=null &&
                (!WorldFactories.IsResearchExit(actor.level) || world.campaign.Done("storyMain",2)) &&
                sources.TryGetValue((world.worldId,actor.level),out var source)?source.campaign?.Advice:null;

        internal static string TunnelHint(WorldState world,ActorState actor)=>
            actor?.level=="begin" && world?.campaign!=null && sources.TryGetValue((world.worldId,actor.level),out var source)
                ?source.campaign?.TunnelHint(world.campaign,actor):null;

        internal static bool InEndingMusicZone(WorldState world,ActorState actor)=>
            actor.level=="grave" && sources.TryGetValue((world.worldId,actor.level),out var source) &&
            source.campaign?.InEndingMusicZone(actor)==true;

        public static bool EnterCampaignArea(WorldState world,ActorState actor,TrialControls controls=null,double? levelTime=null,
            Func<string,RoomLayout> currentRoom=null)=>
            sources.TryGetValue((world.worldId,actor.level),out var source) &&
            source.campaign!=null && source.campaign.Observe(world,actor,controls?.Supply,levelTime,currentRoom);

        public static TrialControls CreateTrialControls(WorldState world)
        {
            var controls=new TrialControls(world,door=>sources.TryGetValue((world.worldId,door.level),out var source) &&
                source.exitDoors?.Contains(door.id)==true);
            if(sources.TryGetValue((world.worldId,WorkshopSignals.Level),out var workshop))
                WorkshopSignals.Bind(workshop.root,world,controls);
            if(sources.TryGetValue((world.worldId,WorkshopSignals.Rear),out var rearShop))
                rearShop.root.Prepared.Terrain.BindAreas(world,WorkshopSignals.Rear,controls);
            if(world.campaign?.training==true && world.Find(SurfaceIntroduction.Raider) is { } firstRaider)
                SurfaceIntroduction.Observe(world.campaign,firstRaider);
            if(world.campaign!=null && sources.TryGetValue((world.worldId,CampaignCaptives.Level),out var falls))
                controls.Falls=new FallsAlarm(world,falls.root);
            if(world.campaign!=null && sources.TryGetValue((world.worldId,EnclavePostState.Level),out var post))
                controls.BindSupport(EnclavePostState.Level,new EnclavePost(world,post.root).Step);
            foreach(var pair in sources)
                if(pair.Key.world==world.worldId && WorldFactories.BaseRegion(pair.Key.level)=="bunker")
                    BunkerEncounter.Bind(pair.Value.root,world,controls);
            if(world.campaign!=null)
                foreach(var group in world.actors.Where(GuardTelekinesis.Guard).GroupBy(actor=>actor.level))
                {
                    if(!sources.TryGetValue((world.worldId,group.Key),out var floor))continue;
                    var authored=floor.root.Authoring;
                    var movable=authored.GetComponentsInChildren<RoomPhysicalPlacement>(true).Where(authored.Included)
                        .Select(p=>group.Key+":"+p.Read(authored).id).ToHashSet(StringComparer.Ordinal);
                    var candidates=floor.root.Objects.Where(p=>movable.Contains(p.Id)).OrderBy(p=>p.Index)
                        .ToLookup(p=>p.Room,p=>p.Id);
                    var guards=group.Select(g=>g.id).ToHashSet(StringComparer.Ordinal);
                    foreach(var point in floor.root.Objects.Where(p=>guards.Contains(p.Id)))
                        controls.GuardMagic.Add(group.Key,point.Id,candidates[point.Room].ToArray());
                    if(group.Key=="mtn")
                    {
                        var marker=floor.root.Objects.FirstOrDefault(p=>p.Source.Type=="remains:obj:enspawn");
                        if(marker==null)throw new InvalidOperationException("В МТН нет точек вызова охраны.");
                        controls.Relief=GuardRelief.Prepare(world,floor.root,controls.GuardMagic,candidates[marker.Room].ToArray(),
                            FactoryRandomEncounters.VariantRandom(floor.root,"mtn:alarm-limit"));
                    }
                }
            void BindAlicorn(AlicornFight fight)
            {
                if(world.campaign==null || !sources.TryGetValue((world.worldId,fight.Level),out var hall))return;
                var point=hall.root.Objects.SingleOrDefault(p=>p.Id==fight.Boss);
                if(point==null)return;
                var authored=hall.root.Authoring;
                var boxes=authored.GetComponentsInChildren<RoomPhysicalPlacement>(true).Where(authored.Included)
                    .Select(p=>fight.Level+":"+p.Read(authored).id).ToHashSet(StringComparer.Ordinal);
                controls.AlicornProps.Add(fight.Level,hall.root.Objects.Where(p=>p.Room==point.Room && boxes.Contains(p.Id))
                    .OrderBy(p=>p.Index).Select(p=>p.Id).ToArray());
            }
            BindAlicorn(AlicornFight.Story);
            if(world.trials?.ContainsKey(AlicornFight.Arena)==true)BindAlicorn(AlicornFight.Practice);
            void BindMinistry(MinistryFight fight)
            {
                if(world.campaign==null || !sources.TryGetValue((world.worldId,fight.Level),out var hall))return;
                var point=hall.root.Objects.SingleOrDefault(p=>p.Id==fight.Boss);
                if(point==null)return;
                var markers=hall.root.Objects.Where(p=>p.Room==point.Room && p.Source.Type=="remains:obj:enspawn")
                    .OrderBy(p=>p.Index).Select(p=>p.Position).ToArray();
                if(markers.Length!=3)
                    throw new InvalidOperationException($"Зал Мчави {point.Id}. Точек призыва {markers.Length} вместо трёх.");
                controls.MinistryMarkers.Add(fight.Level,markers);
            }
            BindMinistry(MinistryFight.Story);
            if(world.trials?.ContainsKey(MinistryFight.Arena)==true)BindMinistry(MinistryFight.Practice);
            if(sources.TryGetValue((world.worldId,"mbase"),out var military))
                DroneEncounter.Bind(military.root,world,controls);
            if(sources.TryGetValue((world.worldId,EnclaveEncounter.Level),out var hangar))
                EnclaveEncounter.Bind(hangar.root,world,controls);
            void BindUnlocks(FactoryLevelRoot root)
            {
                foreach(var (id,door) in root.DefeatUnlocks)
                    if(world.Find(id) is {} actor)controls.BindDefeatUnlock(actor,door);
            }
            if(sources.TryGetValue((world.worldId,"begin"),out var tunnels))BindUnlocks(tunnels.root);
            if(sources.TryGetValue((world.worldId,"mtn"),out var tower) && world.actors.Exists(a=>a.level=="mtn" && !a.player))
                AlicornFields.Bind(tower.root,world,controls);
            if(world.trials!=null)
                foreach(var level in world.trials.Keys)
                    if(sources.TryGetValue((world.worldId,level),out var entry))
                    {
                        entry.root.Prepared.Terrain?.BindAreas(world,level,controls);
                        entry.security.BindGenerator(world,controls);
                        BindUnlocks(entry.root);
                        if(level==EnclaveBattle.Arena)EnclaveEncounter.Bind(entry.root,world,controls);
                        if(level==DroneEncounter.Arena)DroneEncounter.Bind(entry.root,world,controls);
                        TrialSensors.Bind(entry.root,world,controls);
                        if(world.campaign!=null)CampaignOrderAreas.Bind(entry.root,world,controls);
                        if(world.trials[level].id=="talisman")AlicornFields.Bind(entry.root,world,controls);
                    }
            return controls;
        }

        internal static SurfaceEncounter Rescue(WorldState world)=>
            sources.TryGetValue((world.worldId,"surf"),out var surface)?surface.root.Rescue:null;
        internal static ChiefReinforcements Reinforcements(WorldState world,string level)
            =>sources.TryGetValue((world.worldId,level),out var source)?source.root.Reinforcements:null;
        public static TrialWavePlan Waves(WorldState world,string level)
            =>sources.TryGetValue((world.worldId,level),out var source)?source.root.Waves:null;
        internal static void ActivateDoorTrap(WorldState world,DoorState door)
        {
            if(!sources.TryGetValue((world.worldId,door.level),out var source) ||
                !source.doorRacks.TryGetValue(door.id,out var rack))return;
            LinkedTraps.Activate(world,door.id,door.level,rack.Id,null);
        }

        public static void OpenSafeDoor(WorldState world,ContainerState safe)
        {
            if(!sources.TryGetValue((world.worldId,safe.level),out var source) ||
                !source.safeDoors.TryGetValue(safe.id,out var id)) return;
            var door=world.doors.Find(d=>d.id==id && d.level==safe.level);
            if(door==null)
            {
                Debug.LogWarning($"Сейф {safe.id}: нет связанной плиты {id} на уровне {safe.level}.");
                return;
            }
            if(door.open || door.Destroyed || door.trialSealed) return;
            door.open=true;door.revision++;WorldChanges.Mark(world,door);
        }

        public static FactorySecurity Security(WorldState world,string level)
            =>sources.TryGetValue((world.worldId,level),out var source)?source.security:null;

        internal static void Discard(WorldState world,string level)
        {
            if(sources.Remove((world.worldId,level),out var entry))Release(entry.root);
        }

        public static void Clear()
        {
            foreach(var entry in sources.Values) Release(entry.root);
            sources.Clear();
        }
        private static void Release(FactoryLevelRoot root)
        {if(root!=null) {root.gameObject.SetActive(false);if(Application.isPlaying) UnityEngine.Object.Destroy(root.gameObject);else UnityEngine.Object.DestroyImmediate(root.gameObject);}}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()=>Clear();
    }
}
