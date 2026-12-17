using System;
using System.Collections.Generic;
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
            public IReadOnlyDictionary<string,string> safeDoors;
            public HashSet<string> exitDoors;
            public int seed;
            public string definition,fingerprint,layout,lootLedger;
            public bool Matches(WorldState world,WorldFactory factory)=>root!=null && seed==world.seed &&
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
                List<FactoryRandomEncounters.Encounter> plan;
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: случайные враги")) plan=FactoryRandomEncounters.Plan(root);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: мины")) FactoryMineAdapter.Install(root,plan);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: ловушки")) FactoryHazardAdapter.Install(root,plan);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: существа")) FactoryCreatureAdapter.Install(root,plan);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: шипы")) FactorySpikeAdapter.Install(root);
                using(Remains.Diagnostics.FrameHitchLog.Section("Источники завода: кровати")) FactoryRestAdapter.Install(root);
                sources[key]=new Entry {root=root,safeDoors=doors.SafeDoors,exitDoors=TrialSwitchLayout.ExitDoors(root),security=new FactorySecurity(root,plan),seed=world.seed,definition=factory.definition,fingerprint=factory.contentFingerprint,layout=factory.layout,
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
        public static TrialControls CreateTrialControls(WorldState world)
        {
            var controls=new TrialControls(world,door=>sources.TryGetValue((world.worldId,door.level),out var source) &&
                source.exitDoors?.Contains(door.id)==true);
            if(world.trials!=null)
                foreach(var level in world.trials.Keys)
                    if(sources.TryGetValue((world.worldId,level),out var entry))
                    {
                        entry.root.Prepared.Terrain?.BindAreas(world,level,controls);
                        entry.security.BindGenerator(world,controls);
                        TrialSensors.Bind(entry.root,world,controls);
                    }
            return controls;
        }

        public static TrialWavePlan Waves(WorldState world,string level)
            =>sources.TryGetValue((world.worldId,level),out var source)?source.root.Waves:null;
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
