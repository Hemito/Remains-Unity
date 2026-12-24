using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Content
{
    // Keep legacy patch membership even when the corresponding mechanics are restored.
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
        internal readonly Dictionary<string,FactoryPlacedObject> DoorRacks=new(StringComparer.Ordinal);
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
            var directFields=root.Objects.Where(FactorySecurity.DirectFieldTerminal)
                .ToDictionary(p=>FactorySecurity.DirectField(root,p));
            var fieldControllers=root.Objects.Where(p=>root.Prepared.Trial==null && FactorySecurity.OpensFields(p,out _))
                .ToDictionary(p=>(p.Room,p.Source.Params["allid"]));
            var unlockControllers=root.Objects.Where(p=>root.Prepared.Trial==null && CampaignBarriers.UnlockTerminal(p))
                .ToDictionary(p=>(p.Room,p.Source.Params["allid"]));
            var buttonGroups=root.Objects.Where(FactoryMechanismAdapter.OpenButton)
                .Select(p=>(p.Room,p.Source.Params["allid"])).ToHashSet();
            var localGroups=root.Objects.Select(p=>(point:p,kind:FactoryMechanismAdapter.Control(p)))
                .Where(e=>e.kind!=FactoryMechanismAdapter.LocalControl.None)
                .ToDictionary(e=>(e.point.Room,e.point.Source.Params["allid"]),e=>e.kind);
            var linkedDoors=new HashSet<FactoryPlacedObject>();
            var linkedPlates=new HashSet<FactoryPlacedObject>();
            var linkedPanels=new HashSet<FactoryPlacedObject>();
            var barriers=new HashSet<FactoryPlacedObject>();
            var implicitBarriers=new HashSet<FactoryPlacedObject>();
            var workshopFields=new HashSet<FactoryPlacedObject>();
            var hackedRooms=root.Objects.Where(p=>world!=null && CampaignBarriers.RoomLockTerminal(p) &&
                FactorySecurity.Disabled(world,p.Id)).Select(p=>p.Room).ToHashSet();
            var coreFields=new HashSet<FactoryPlacedObject>();
            var droneFields=DroneEncounter.Fields(root,out _);
            var enclaveFields=new HashSet<FactoryPlacedObject>();
            var switches=new HashSet<FactoryPlacedObject>();
            var controlledFields=new HashSet<FactoryPlacedObject>();
            var relaxed=new HashSet<FactoryPlacedObject>();   // doors-v3
            foreach(var placement in root.Objects)
            {
                var obj=placement.Source;
                var kind=Kind(obj.Type);
                var prefab=kind?.prefab??obj.Type switch {"remains:obj:door1"=>wood,"remains:obj:door2"=>metal,"remains:obj:door3"=>large,"remains:obj:hatch1"=>hatch,_=>null};
                if(prefab==null) continue;
                var local=FactoryMechanismAdapter.LocalControl.None;
                if(root.Prepared.Trial==null && obj.Params.TryGetValue("allid",out var groupId))
                    localGroups.TryGetValue((placement.Room,groupId),out local);
                bool localDoor=local is FactoryMechanismAdapter.LocalControl.DoorCode or FactoryMechanismAdapter.LocalControl.Target;
                if(localDoor && kind!=null)linkedDoors.Add(placement);
                FactoryPlacedObject controller=null;
                bool direct=directFields.TryGetValue(placement,out var terminal);
                bool armored=CampaignBarriers.Armored(placement);
                bool localField=root.Prepared.Trial==null && CampaignBarriers.LocalField(placement);
                if(root.Prepared.Trial==null && obj.Type=="remains:obj:door4" && obj.Params.TryGetValue("allid",out var unlockGroup) &&
                    unlockControllers.TryGetValue((placement.Room,unlockGroup),out controller))localField=true;
                bool droneField=droneFields.Contains(placement);
                bool cogitatorField=root.Prepared.Level=="core" && obj.Id=="coreD5" && obj.Type=="remains:obj:door4";
                bool coreField=root.Prepared.Level=="core" && obj.Type=="remains:obj:door4" &&
                    obj.Id is "coreD1" or "coreD2" or "coreD3" or "coreD4";
                bool defaultField=!direct && root.Prepared.Trial==null && !coreField && !droneField && !cogitatorField &&
                    (CampaignBarriers.DefaultField(placement) || CampaignBarriers.GroupedPanel(placement) &&
                        (localDoor || buttonGroups.Contains((placement.Room,obj.Params["allid"]))) &&
                        !fieldControllers.ContainsKey((placement.Room,obj.Params["allid"])));
                if(defaultField && obj.Params.ContainsKey("allid"))linkedPanels.Add(placement);
                bool commandDoor=CampaignBarriers.CommandPostDoor(placement);
                if(defaultField || commandDoor)implicitBarriers.Add(placement);
                else if(armored || localField)barriers.Add(placement);
                if(coreField)coreFields.Add(placement);
                if(direct)controller=terminal;
                else if(WorkshopSignals.Field(placement))workshopFields.Add(placement);
                else if(obj.Type=="remains:obj:door4" && root.Prepared.Trial==null && !cogitatorField && !coreField && !droneField && !localField && !defaultField)
                {
                    if(!obj.Params.TryGetValue("allid",out var fieldGroup))continue;
                    if(!fieldControllers.TryGetValue((placement.Room,fieldGroup),out controller) &&
                        !FactoryMechanismAdapter.ResearchField(placement) && !FactoryMechanismAdapter.ButtonField(placement))continue;
                    if(controller==null && FactoryMechanismAdapter.SwitchField(placement))switches.Add(placement);
                    else controlledFields.Add(placement);
                }
                bool enclave=EnclaveFieldControl.Field(placement);
                if(enclave && !FactoryMechanismAdapter.Driven(placement,root.Objects))
                    throw new FormatException("Не найдена кнопка барьера "+placement.Id);
                if(enclave)enclaveFields.Add(placement);
                bool safeOpened=false,safeDoor=false;
                if(obj.Type=="remains:obj:platform1" && root.Prepared.Trial==null && obj.Params.TryGetValue("allid",out var group))
                {
                    if(local==FactoryMechanismAdapter.LocalControl.PlateCode)linkedPlates.Add(placement);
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
                bool ward=AlicornFields.IsField(placement);
                bool hangar=EnclaveBattle.Hangar(root.Prepared.Level) && EnclaveEncounter.Cover(placement);
                if(kind!=null && !commandDoor && !hangar && !ward && !droneField && controller==null && !safeDoor && !FactoryMechanismAdapter.ArtilleryField(placement) && root.Prepared.Trial==null && obj.Params.ContainsKey("allid") && !FactoryMechanismAdapter.Driven(placement,root.Objects)) {waiting.Add($"{placement.Id} ({obj.Type}, {placement.Room.Template.Template})");continue;}
                string reason=null;
                bool campaignGate=obj.Type=="remains:obj:door3" && obj.Params.ContainsKey("allid") &&
                    root.Prepared.Level is "core" or "mtn" or "minst";
                bool switchOnly=TrialDoorRules.SignalHatch(obj) ||
                    campaignGate && obj.Params.TryGetValue("locktip",out var lockType) && lockType=="0";
                bool priorUnlock=controller!=null && world!=null && FactorySecurity.Disabled(world,controller.Id);
                bool trialDoor=(root.Prepared.Trial!=null || localDoor) && TrialDoorRules.Supported(obj);
                bool roomHacked=(defaultField || commandDoor || trialDoor && TrialDoorRules.Hackable(obj)) &&
                    hackedRooms.Contains(placement.Room);
                var skillLock=defaultField?CampaignBarriers.DefaultFieldLock(placement,root.Prepared.Level,world)
                    :armored?CampaignBarriers.ArmoredLock(placement,root.Prepared.Level,world)
                    :localField?CampaignBarriers.FieldLock(placement,priorUnlock)
                    :campaignGate && !switchOnly
                    ?new DoorSkillLock {kind=LockSkillRules.Mechanical,difficulty=3,lockHealth=16}
                    :coreField || FactoryMechanismAdapter.ResearchField(placement) || enclave && !EnclaveFieldControl.RemoteOnly(placement)
                    ?new DoorSkillLock {kind=LockSkillRules.Panel,difficulty=3,lockHealth=10}
                    :trialDoor?TrialDoorRules.Roll(placement,root.Prepared.Level,world)
                    :ExplicitLock(placement,prefab,controller!=null,root.Prepared.Trial!=null);
                if(roomHacked && skillLock!=null)skillLock.unlocked=true;
                if(!direct && controller!=null && skillLock==null)
                    throw new FormatException($"Не задан замок поля {placement.Id} терминала {controller.Id}.");
                if(direct || linkedPlates.Contains(placement) || workshopFields.Contains(placement) || armored || defaultField || hangar || ward || droneField || switchOnly || FactoryMechanismAdapter.ArtilleryField(placement) || FactoryMechanismAdapter.ButtonField(placement) || cogitatorField || obj.Params.TryGetValue("key",out var keyId) && CampaignKeys.Door(root.Prepared.Level,keyId))
                {
                    relaxed.Add(placement); // RoomContentBatch installs the key restriction from the same marker.
                }
                else if(trialDoor)
                {
                    if(!obj.Params.TryGetValue("lock",out var original) || original!="0" ||
                        obj.Params.Keys.Any(k=>k is not ("lock" or "open" or "autoclose" or "time" or "light")))
                        relaxed.Add(placement);
                }
                else if(TrialDoorRules.Passive(obj.Type) && obj.Params.Count==0 && obj.Links.Count==0 && obj.Items.Count==0 && obj.Extra==null)
                    reason=null;
                else if(root.Prepared.Trial!=null && obj.Params.TryGetValue("key",out var missingKey))
                    reason="Не подключён ключ испытания "+missingKey;
                else if(!safeDoor && skillLock==null && (!obj.Params.TryGetValue("lock",out var value) || value!="0"))
                    reason="Исходный замок (в том числе случайный замок типа) ещё не поддержан";
                else if(skillLock==null && obj.Items.Count==0 && obj.Links.Count==0 && obj.Params.Keys.All(key=>key=="lock" || key=="open") &&
                    FactoryHazardLinks.DoorRack(root,placement,out var rack))
                {
                    relaxed.Add(placement); // Keep the original doors-v3 membership.
                    DoorRacks.Add(placement.Id,rack);
                }
                else if(skillLock==null && (obj.Items.Count!=0 || obj.Links.Count!=0 || obj.Extra!=null || obj.Params.Keys.Any(key=>key!="lock" && key!="open" &&
                    !(root.Prepared.Trial!=null && FactorySecurity.TimedDoor(obj.Type) && key is "time" or "autoclose") && !(key=="light" && obj.Params[key]=="1") && !(safeDoor && key=="allid"))))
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
                bool fieldOpened=priorUnlock && !localField || defaultField && roomHacked;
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
                    bool target=entry.source.Source.Params.TryGetValue("allid",out var signalGroup) &&
                        localGroups.TryGetValue((entry.source.Room,signalGroup),out var code) &&
                        code==FactoryMechanismAdapter.LocalControl.Target;
                    if((root.Prepared.Trial!=null || TrialDoorRules.SignalHatch(entry.source.Source) || target) &&
                        TrialDoorRules.SignalOnly(entry.source.Source) &&
                        !(TrialDoorRules.Hackable(entry.source.Source) && hackedRooms.Contains(entry.source.Room)))
                        authoring.RequireSignal(target && FactoryMechanismAdapter.SwitchField(entry.source));
                    if(CampaignBarriers.Armored(entry.source))authoring.ConfigureCloseDelay(TrialSwitchLayout.Delay(entry.source.Source));
                    if(world!=null && !entry.open && !directFields.ContainsKey(entry.source) && entry.prefab.Definition.Interactive && !workshopFields.Contains(entry.source) &&
                        !(CampaignBarriers.Armored(entry.source) && CampaignBarriers.Home(root.Prepared.Level)) &&
                        !(implicitBarriers.Contains(entry.source) && hackedRooms.Contains(entry.source.Room)))
                        authoring.ConfigureAlarm(AlarmLevel(entry.source,world,
                            root.GetComponent<FactoryContainerAdapter>().Difficulty(root.Prepared,entry.source.Room.Cell.Floor)));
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
                var further=accepted.Where(entry=>Kind(entry.source.Source.Type)!=null && entry.source.Source.Type is not ("remains:obj:window2" or "remains:obj:hgrate") && !linkedPlates.Contains(entry.source) && !linkedDoors.Contains(entry.source) && !barriers.Contains(entry.source) && !implicitBarriers.Contains(entry.source) && !workshopFields.Contains(entry.source) && !droneFields.Contains(entry.source) && !enclaveFields.Contains(entry.source) && !coreFields.Contains(entry.source) && !switches.Contains(entry.source) && !AlicornFields.IsField(entry.source))
                    .Select(entry=>LocalId(entry.source)).ToArray();
                void InstallKinds(string patch,ContentExpansion expansion=null)
                {
                    if(windows.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,windows);
                        patch="base:factory-generated:doors-v7";
                    }
                    if(coreFields.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,accepted.Where(e=>coreFields.Contains(e.source))
                            .Select(e=>LocalId(e.source)).ToArray());
                        patch="base:factory-generated:doors-v8";
                    }
                    var added=accepted.Where(e=>switches.Contains(e.source) && !linkedDoors.Contains(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    if(added.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,added);
                        patch="base:factory-generated:doors-v9";
                    }
                    var wards=accepted.Where(e=>AlicornFields.IsField(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    if(wards.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,wards);
                        patch="base:factory-generated:doors-v10";
                    }
                    if(droneFields.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,droneFields.Select(LocalId).ToArray());
                        patch="base:factory-generated:doors-v11";
                    }
                    if(enclaveFields.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,enclaveFields.Select(LocalId).ToArray());
                        patch="base:factory-generated:doors-v12";
                    }
                    var newBarriers=accepted.Where(e=>barriers.Contains(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    if(newBarriers.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,newBarriers);
                        patch="base:factory-generated:doors-v13";
                    }
                    var addedFields=accepted.Where(e=>implicitBarriers.Contains(e.source) && !linkedPanels.Contains(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    if(addedFields.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,addedFields);
                        patch="base:factory-generated:doors-v14";
                    }
                    var grates=accepted.Where(e=>e.source.Source.Type=="remains:obj:hgrate").Select(e=>LocalId(e.source)).ToArray();
                    if(grates.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,grates);
                        patch="base:factory-generated:doors-v15";
                    }
                    if(workshopFields.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,workshopFields.Select(LocalId).ToArray());
                        patch="base:factory-generated:doors-v16";
                    }
                    var linkedPanelIds=accepted.Where(e=>linkedPanels.Contains(e.source) && !linkedDoors.Contains(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    if(linkedPanelIds.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,linkedPanelIds);
                        patch="base:factory-generated:doors-v17";
                    }
                    var plateIds=accepted.Where(e=>linkedPlates.Contains(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    if(plateIds.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,plateIds);
                        patch="base:factory-generated:doors-v18";
                    }
                    var linkedIds=accepted.Where(e=>linkedDoors.Contains(e.source)).Select(e=>LocalId(e.source)).ToArray();
                    if(linkedIds.Length>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,linkedIds);
                        patch="base:factory-generated:doors-v19";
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

        private static DoorSkillLock ExplicitLock(FactoryPlacedObject placement,DoorView prefab,bool controlledField,bool trial)
        {
            var source=placement.Source;
            bool hintsOnly=placement.Room.Template.Template.StartsWith("remains:begin:",StringComparison.Ordinal) &&
                source.Links.All(link=>link.TryGetValue("act",out var action) && action=="off" &&
                    link.TryGetValue("targ",out var target) && TrialSwitchLayout.IsHint(placement,target));
            if(prefab.Definition?.Interactive!=true || source.Links.Count!=0 && !hintsOnly || source.Extra!=null || source.Items.Count!=0 ||
                source.Params.Keys.Any(key=>!(controlledField && key=="allid") &&
                    !(trial && (key=="noruna" || key=="indestruct" && source.Params[key]=="1")) &&
                    key is not ("lock" or "locktip" or "locklevel" or "lockhp" or "open" or "mine" or "minetip")) ||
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
            return new DoorSkillLock {kind=kind,difficulty=difficulty,masterRank=rank,lockHealth=health,
                blocksRune=source.Params.ContainsKey("noruna")};
        }
    }
}
