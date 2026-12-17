using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Content
{
    // All factory doors and hatches. Original locks (explicit or randomized) and unsupported door parameters are
    // ignored for now by the user's decision (2026-10-14: no lock mechanic yet, doors must work); every such door
    // is listed in a warning. They are added by the doors-v3 content step, so saved worlds gain them and keep the
    // states of doors they already have. The further kinds of the original (user 2026-11-06) come with doors-v4.
    [Serializable] public sealed class FactoryDoorKind
    {
        [InspectorName("Тип исходного объекта")] public string type;
        [InspectorName("Префаб")] public DoorView prefab;
        [InspectorName("Поверхность для попаданий")] public string surface;
        [InspectorName("Лежит вдоль пола: отражается с комнатой")] public bool horizontal;
    }
    public sealed class FactoryDoorAdapter : MonoBehaviour
    {
        [SerializeField,InspectorName("Деревянная дверь")] private DoorView wood;
        [SerializeField,InspectorName("Металлическая дверь")] private DoorView metal;
        [SerializeField,InspectorName("Большая металлическая дверь")] private DoorView large;
        [SerializeField,InspectorName("Напольный люк")] private DoorView hatch;
        [SerializeField,InspectorName("Прочие двери и преграды")] private FactoryDoorKind[] kinds=Array.Empty<FactoryDoorKind>();
        private bool installed;
        internal readonly Dictionary<string,string> SafeDoors=new(StringComparer.Ordinal);
        public int Installed {get;private set;}
        public void Configure(DoorView wooden,DoorView metallic,DoorView big,DoorView floorHatch)
        {wood=wooden;metal=metallic;large=big;hatch=floorHatch;}
        public void ConfigureKinds(FactoryDoorKind[] value)=>kinds=value;
        private FactoryDoorKind Kind(string type)
        {
            foreach(var kind in kinds) if("remains:obj:"+kind.type==type) return kind;
            return null;
        }
        internal static int AlarmLevel(FactoryPlacedObject item,WorldState world,double difficulty)
        {
            var parameters=item.Source.Params;
            bool standard=item.Source.Type is "remains:obj:stdoor" or "remains:obj:basedoor" or "remains:obj:encldoor";
            if(parameters.TryGetValue("minetip",out var type)?type!="6":!standard) return 0;
            if(parameters.TryGetValue("mine",out var value))
                return Math.Max(0,int.Parse(value,CultureInfo.InvariantCulture));
            if(!standard || parameters.TryGetValue("lock",out var raw) && raw=="0") return 0;
            var roll=new FactoryContainerLoot.Stream(world.worldId+"|"+world.seed+"|"+item.Id+"|door-signal-v1");
            if(roll.Next()>=.2) return 0;
            int rank=(int)Math.Floor(roll.Next()*(2+roll.Next()*difficulty/4));
            return rank>=2 && roll.Next()<.25?rank-1:rank;
        }

        public void Install(FactoryLevelRoot root,WorldState world=null)
        {
            if(installed || root==null || root.Prepared==null || root.transform!=transform || root.Rooms.childCount!=root.Prepared.Grid.Rooms.Count)
                throw new InvalidOperationException("Адаптер дверей: нужен подготовленный корень; повторная установка запрещена.");
            if(wood==null || metal==null || large==null || hatch==null)
                throw new InvalidOperationException("Адаптер дверей: не заданы сериализованные префабы дверей и люка.");
            var skipped=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            foreach(var kind in kinds)
                if(kind==null || string.IsNullOrWhiteSpace(kind.type) || string.IsNullOrWhiteSpace(kind.surface) || kind.prefab==null)
                    throw new InvalidOperationException("Адаптер дверей: неполное описание вида двери: "+kind?.type);
            var accepted=new List<(FactoryPlacedObject source,DoorView prefab,bool open,DoorSkillLock skillLock)>();
            var waiting=new List<string>();   // Driven by a mechanism that is not connected: closed for good, they would wall rooms off.
            var fieldControllers=root.Objects.Where(p=>root.Prepared.Trial==null && FactorySecurity.OpensFields(p,out _))
                .ToDictionary(p=>(p.Room,p.Source.Params["allid"]));
            var controlledFields=new HashSet<FactoryPlacedObject>();
            var relaxed=new HashSet<FactoryPlacedObject>();   // accepted only because locks/parameters are ignored (doors-v3)
            foreach(var placement in root.Objects)
            {
                var obj=placement.Source;
                var kind=Kind(obj.Type);
                var prefab=kind?.prefab??obj.Type switch {"remains:obj:door1"=>wood,"remains:obj:door2"=>metal,"remains:obj:door3"=>large,"remains:obj:hatch1"=>hatch,_=>null};
                if(prefab==null) continue;
                FactoryPlacedObject controller=null;
                if(obj.Type=="remains:obj:door4" && root.Prepared.Trial==null)
                {
                    if(!obj.Params.TryGetValue("allid",out var fieldGroup) ||
                        !fieldControllers.TryGetValue((placement.Room,fieldGroup),out controller))continue;
                    controlledFields.Add(placement);
                }
                bool safeOpened=false,safeDoor=false;
                if(obj.Type=="remains:obj:platform1" && root.Prepared.Trial==null && obj.Params.TryGetValue("allid",out var group))
                {
                    var safe=root.Objects.SingleOrDefault(p=>p.Room==placement.Room && p.Source.Type=="remains:obj:wallsafe" &&
                        p.Source.Params.TryGetValue("allact",out var action) && action=="open" &&
                        p.Source.Params.TryGetValue("allid",out var link) && link==group);
                    if(safe!=null)
                    {
                        var saved=world?.containers.SingleOrDefault(c=>c.id==safe.Id);
                        if(saved==null && world!=null && FactoryContainerAdapter.LootRecorded(world,root.Prepared.Level))
                        {
                            Debug.LogWarning($"Нет сейфа {safe.Id} в сохранённой расстановке {root.Prepared.Level}, плита {placement.Id} пропущена.",this);
                            continue;
                        }
                        SafeDoors.Add(safe.Id,placement.Id);safeDoor=true;
                        safeOpened=saved?.appearance?.opened==true;
                    }
                }
                if(kind!=null && controller==null && !safeDoor && root.Prepared.Trial==null && obj.Params.ContainsKey("allid") && !FactoryMechanismAdapter.Driven(placement,root.Objects)) {waiting.Add($"{placement.Id} ({obj.Type}, {placement.Room.Template.Template})");continue;}
                string reason=null;
                var skillLock=ExplicitLock(placement,prefab,controller!=null);
                if(controller!=null && skillLock==null)
                    throw new FormatException($"Не задан замок поля {placement.Id} терминала {controller.Id}.");
                if(obj.Type=="remains:obj:window2" && obj.Params.Keys.All(key=>key=="indestruct" && root.Prepared.Trial!=null))
                    reason=null; // No lock or interaction. TrialSwitchLayout owns indestructibility.
                else if(!safeDoor && skillLock==null && (!obj.Params.TryGetValue("lock",out var value) || value!="0"))
                    reason="Исходный замок (в том числе случайный замок типа) ещё не поддержан";
                else if(skillLock==null && (obj.Items.Count!=0 || obj.Links.Count!=0 || obj.Extra!=null || obj.Params.Keys.Any(key=>key!="lock" && key!="open" && !(safeDoor && key=="allid"))))
                    reason="Параметры, содержимое или связи двери ещё не поддержаны";
                if(skillLock!=null) relaxed.Add(placement); // The installation patch still owns the same door IDs.
                if(reason!=null)
                {
                    reason+=" — проигнорировано, дверь подключена обычной (решение пользователя 2026-10-14)";
                    if(!skipped.TryGetValue(reason,out var ids)) skipped.Add(reason,ids=new List<string>());
                    ids.Add($"{placement.Id} ({obj.Type}, {placement.Room.Template.Template}, code={obj.Code})");
                    relaxed.Add(placement);
                }
                if(prefab.Definition==null) throw new InvalidOperationException("Адаптер дверей: у префаба нет определения: "+obj.Type);
                prefab.Definition.Validate();
                if(prefab.Definition.CapabilityVersion!=1 || prefab.Definition.Id!=obj.Type.Substring("remains:obj:".Length))
                    throw new InvalidOperationException("Адаптер дверей: префаб не соответствует типу "+obj.Type);
                // Interact.as treats presence of @open as the initial open instruction.
                bool fieldOpened=controller!=null && world!=null && FactorySecurity.Disabled(world,controller.Id);
                accepted.Add((placement,prefab,fieldOpened || safeOpened || obj.Params.ContainsKey("open"),skillLock));
            }
            // The same door twice in one cell of the source data: keep the first ID in ordinal order (DoorDuplicates).
            string Local(FactoryPlacedObject placed)=>$"{placed.Room.Cell.X},{placed.Room.Cell.Y}:{placed.Source.Id}";
            var duplicates=accepted.GroupBy(entry=>(entry.source.Source.Type,Mathf.RoundToInt(entry.source.Position.x*1000),Mathf.RoundToInt(entry.source.Position.y*1000)))
                .Where(group=>group.Count()>1).SelectMany(group=>group.OrderBy(entry=>Local(entry.source),StringComparer.Ordinal).Skip(1)).ToList();
            foreach(var duplicate in duplicates) accepted.Remove(duplicate);
            if(duplicates.Count>0)
                Debug.LogWarning($"Завод {root.Prepared.Physics.id}: дубли дверей в одной клетке исходных данных пропущены: {string.Join("; ",duplicates.Select(d=>$"{d.source.Id} ({d.source.Source.Type}, {d.source.Room.Template.Template})"))}.",this);
            var created=new List<GameObject>();
            try
            {
                foreach(var entry in accepted)
                {
                    var view=Instantiate(entry.prefab,transform,false);created.Add(view.gameObject);
                    view.name="Дверь: "+entry.source.Id;
                    view.transform.localPosition=entry.source.Position;
                    var kind=Kind(entry.source.Source.Type);
                    if(entry.prefab==hatch || kind?.horizontal==true) view.Artwork.flipX=entry.source.Room.Cell.Mirror;
                    string localId=$"{entry.source.Room.Cell.X},{entry.source.Room.Cell.Y}:{entry.source.Source.Id}";
                    var authoring=GeneratedRoomComponent.Add<RoomDoorAuthoring>(view.gameObject);
                    authoring.Configure(localId,entry.open,kind?.surface??(entry.prefab==wood || entry.prefab==hatch?"door:wood":"floor"));
                    authoring.ConfigureSkillLock(entry.skillLock);
                    if(world!=null && !entry.open && entry.prefab.Definition.Interactive)
                        authoring.ConfigureAlarm(AlarmLevel(entry.source,world,
                            root.GetComponent<FactoryContainerAdapter>().Difficulty(root.Prepared.Level,entry.source.Room.Cell.Floor)));
                }
                if(GetComponent<RoomDoorContent>()!=null) throw new InvalidOperationException("Корень завода уже содержит расстановку дверей.");
                // A new additive patch installs hatches in existing worlds; the installer
                // validates and preserves all previously installed door states.
                var content=GeneratedRoomComponent.Add<RoomDoorContent>(gameObject);
                string LocalId(FactoryPlacedObject placed)=>$"{placed.Room.Cell.X},{placed.Room.Cell.Y}:{placed.Source.Id}";
                // v1: unlocked doors; v2: + unlocked hatches; v3: + doors/hatches whose locks or parameters are ignored.
                // v4: + the other kinds of the original.
                var hatches=accepted.Where(entry=>entry.prefab==hatch && !relaxed.Contains(entry.source)).Select(entry=>LocalId(entry.source)).ToArray();
                var unlocked=accepted.Where(entry=>relaxed.Contains(entry.source) && Kind(entry.source.Source.Type)==null).Select(entry=>LocalId(entry.source)).ToArray();
                var windows=accepted.Where(entry=>entry.source.Source.Type=="remains:obj:window2").Select(entry=>LocalId(entry.source)).ToArray();
                var further=accepted.Where(entry=>Kind(entry.source.Source.Type)!=null && entry.source.Source.Type!="remains:obj:window2")
                    .Select(entry=>LocalId(entry.source)).ToArray();
                void InstallKinds(string patch,ContentExpansion expansion=null)
                {
                    if(windows.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,windows);
                        patch="base:factory-generated:doors-v7";
                    }
                    content.Configure(patch);
                    if(expansion!=null)content.ConfigureExpansion(expansion);
                }
                if(further.Length>0)
                {
                    var linkedIds=SafeDoors.Values.ToHashSet(StringComparer.Ordinal);
                    var linked=accepted.Where(e=>linkedIds.Contains(e.source.Id)).Select(e=>LocalId(e.source)).ToArray();
                    var expansion=new ContentExpansion {previousPatch="base:factory-generated:doors-v3",additions=further,
                        earlierVersions=new[]{
                            new ContentExpansionStep {previousPatch="base:factory-generated:doors-v2",additions=unlocked.Concat(further).ToArray()},
                            new ContentExpansionStep {previousPatch="base:factory-generated:doors-v1",additions=hatches.Concat(unlocked).Concat(further).ToArray()}}};
                    var fields=accepted.Where(e=>controlledFields.Contains(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    string patch="base:factory-generated:doors-v4";
                    void Extend(string next,string[] additions)
                    {
                        if(additions.Length==0)return;
                        var prior=new ContentExpansionStep {previousPatch=expansion.previousPatch,additions=expansion.additions};
                        expansion=new ContentExpansion {previousPatch=patch,additions=additions,
                            earlierVersions=new[]{prior}.Concat(expansion.earlierVersions).ToArray()};
                        patch=next;
                    }
                    Extend("base:factory-generated:doors-v5",linked.Length==0?linked:linked.Concat(fields).ToArray());
                    Extend("base:factory-generated:doors-v6",fields);
                    InstallKinds(patch,expansion);
                }
                else if(unlocked.Length>0)
                {
                    InstallKinds("base:factory-generated:doors-v3",new ContentExpansion {previousPatch="base:factory-generated:doors-v2",additions=unlocked,
                        // Each step lists everything added since its version: from v1 that is the hatches and these doors.
                        earlierVersions=new[]{new ContentExpansionStep {previousPatch="base:factory-generated:doors-v1",additions=hatches.Concat(unlocked).ToArray()}}});
                }
                else
                {
                    if(hatches.Length==0)InstallKinds("base:factory-generated:doors-v1");
                    else InstallKinds("base:factory-generated:doors-v2",new ContentExpansion {previousPatch="base:factory-generated:doors-v1",additions=hatches});
                }
                Installed=accepted.Count;installed=true;
            }
            catch
            {
                foreach(var item in created) {if(Application.isPlaying) Destroy(item);else DestroyImmediate(item);}
                throw;
            }
            foreach(var entry in accepted.Concat(duplicates)) root.HideObjectArtwork(entry.source);
            foreach(var pair in skipped)
                Debug.LogWarning($"Завод {root.Prepared.Physics.id}: {pair.Key}; дверей {pair.Value.Count}. ID: {string.Join("; ",pair.Value)}",this);
            if(waiting.Count>0)
                Debug.LogWarning($"Завод {root.Prepared.Physics.id}: преграды с группой механизма не поставлены, пока механизм не подключён; {waiting.Count}. ID: {string.Join("; ",waiting)}",this);
        }

        private static DoorSkillLock ExplicitLock(FactoryPlacedObject placement,DoorView prefab,bool controlledField)
        {
            var source=placement.Source;
            if(prefab.Definition?.Interactive!=true || source.Links.Count!=0 || source.Extra!=null || source.Items.Count!=0 ||
                source.Params.Keys.Any(key=>!(controlledField && key=="allid") && key is not ("lock" or "locktip" or "locklevel" or "lockhp" or "open" or "mine" or "minetip")) ||
                !source.Params.TryGetValue("lock",out string raw) ||
                !int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out int difficulty) || difficulty<=0 || difficulty>=100)
                return null;
            int kind=source.Type is "remains:obj:door4" or "remains:obj:enclpole" ? LockSkillRules.Panel : LockSkillRules.Mechanical;
            if(source.Params.TryGetValue("locktip",out raw) &&
                !int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out kind)) return null;
            if(!LockSkillRules.Supported(kind)) return null;
            int rank=0;
            if(source.Params.TryGetValue("locklevel",out raw) &&
                !int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out rank)) return null;
            float? health=null;
            if(source.Params.TryGetValue("lockhp",out raw))
            {
                if(!float.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out float value) ||
                   !float.IsFinite(value) || value<=0) return null;
                health=value;
            }
            return new DoorSkillLock {kind=kind,difficulty=difficulty,masterRank=rank,lockHealth=health};
        }
    }
}
