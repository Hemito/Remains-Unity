using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // The mechanisms of the plant templates on the megafactory (user 2026-11-06): moving platforms and their buttons
    // (allact move3, move, pop), buttons that swap a door group (swap) and areas that open one (open). Groups live inside a room, as
    // in Location.allAct. Saved worlds gain them through their own patch, a later visit changes nothing.
    public sealed class FactoryMechanismAdapter : MonoBehaviour
    {
        public const string WorkshopPlatformId="base:platform3";
        public const string TerminalId="base:lift-terminal";
        public const string Patch="base:factory-generated:mechanisms-v1";
        [SerializeField,InspectorName("Платформа: долгий ход (6 с)")] private MovingPlatformAsset platformLong;
        [SerializeField,InspectorName("Платформа: короткий ход (4 с)")] private MovingPlatformAsset platformShort;
        [SerializeField,InspectorName("Кнопка")] private MechanismButtonAsset button;
        [SerializeField,InspectorName("Кнопка, нуждается в ремонте")] private MechanismButtonAsset repairButton;
        private readonly List<RoomSurface> fixedPlatforms=new();
        internal void AddFixedPlatforms(RoomLayout layout)
        {
            if(fixedPlatforms.Count>0)layout.platforms=layout.platforms.Concat(fixedPlatforms).ToArray();
        }
        private readonly List<RoomPortal> portals=new();
        public RoomPortal[] CreatePortals()=>portals.ToArray();

        private void ReadPortals(FactoryLevelRoot root,float cell)
        {
            foreach(var area in root.Objects)
            {
                if(area.Source.Type!="remains:obj:area" || !area.Source.Params.TryGetValue("port",out string raw))continue;
                var pair=raw.Split(':');
                var template=area.Room.Template;
                if(pair.Length!=2 || !int.TryParse(pair[0],out int x) || !int.TryParse(pair[1],out int y) ||
                    x<0 || y<0 || x+1>=template.Width || y>=template.Height)
                    throw new InvalidOperationException($"Портал {area.Id}: неверная точка назначения {raw}.");
                Area(root,area,cell,out var position,out var size);
                // Object cells have already been flipped on import. The port parameter is still top-down.
                int column=area.Room.Cell.Mirror?template.Width-1-x:x+1;
                var feet=root.Offset(area.Room)+new Vector2(column,template.Height-1-y+1f/40f)*cell;
                portals.Add(new RoomPortal(area.Id,new Rect(position-Vector2.right*(size.x*.5f),size),feet));
            }
        }

        private readonly List<RoomLift> lifts=new();
        public RoomLift[] CreateLifts()=>lifts.Select(l=>l.Copy()).ToArray();

        private Dictionary<FactoryPlacedObject,(string action,string group)> ReadLifts(FactoryLevelRoot root,float cell)
        {
            var controls=new Dictionary<FactoryPlacedObject,(string action,string group)>();
            var switches=root.Objects.Where(Button).ToLookup(p=>p.Room);
            foreach(var area in root.Objects.Where(p=>p.Source.Type=="remains:obj:area" && p.Source.Params.ContainsKey("grav")))
            {
                string group=Group(area);
                var toggles=switches[area.Room].Where(p=>
                    group!=null && Group(p)==group && p.Source.Params.TryGetValue("allact",out var action) && action=="onoff" ||
                    p.Source.Links.Any(link=>link.TryGetValue("act",out var act) && act=="onoff" &&
                        link.TryGetValue("targ",out var target) && target==area.Source.Id)).OrderBy(p=>p.Id,StringComparer.Ordinal).ToArray();
                var control=toggles.FirstOrDefault();
                bool on=!area.Source.Params.TryGetValue("off",out string off) || off=="0";
                FactoryPlacedObject Linked(string command)=>switches[area.Room].SingleOrDefault(p=>
                    p.Source.Links.Any(link=>link.TryGetValue("act",out var verb) && verb==command &&
                        link.TryGetValue("targ",out var target) && target==area.Source.Id));
                var enable=Linked("on");var disable=Linked("off");
                if(enable!=null || disable!=null)
                {
                    if(enable==null || disable==null || control!=null || on)
                        throw new InvalidOperationException("Неоднозначное управление подъёмником "+area.Id);
                    controls.Add(enable,("liftOn",area.Source.Id));
                    controls.Add(disable,("liftOff",area.Source.Id));
                    control=enable;
                }
                else if(control!=null)
                {
                    // Stable laboratory uses one toggle for two shafts with opposite initial states.
                    var binding=("lift",group??control.Source.Id);
                    foreach(var toggle in toggles)
                        if(!controls.TryAdd(toggle,binding) && controls[toggle]!=binding)
                            throw new InvalidOperationException($"Кнопка {toggle.Id} связана с разными группами подъёмников, зона {area.Id}.");
                }
                else if(!on || group!=null)throw new InvalidOperationException("Подъёмник без переключателя "+area.Id);
                Area(root,area,cell,out var position,out var size);
                var bounds=new Rect(position-Vector2.right*(size.x*.5f),size);
                lifts.Add(new RoomLift(bounds,float.Parse(area.Source.Params["grav"],CultureInfo.InvariantCulture),
                    control?.Id,on));
            }
            return controls;
        }
        private bool installed;
        public void Configure(MovingPlatformAsset moving,MovingPlatformAsset quick,MechanismButtonAsset plain,MechanismButtonAsset repaired)
        {platformLong=moving;platformShort=quick;button=plain;repairButton=repaired;}
        // A door of this group has something that drives it here, so placing it closed cannot wall the room off for good.
        // AllData door4 has hack=1, once=1. Interact.command("hack") unlocks and activates the field.
        public static bool ResearchField(FactoryPlacedObject door)=>door.Source.Type=="remains:obj:door4" &&
            door.Room.Template.Template.StartsWith("remains:nio:",StringComparison.Ordinal) && door.Source.Params.ContainsKey("allid");

        // A grouped force field with locktip=0 has no local lock. Driven() still requires
        // a real control in the same room before it can become a solid obstacle.
        public static bool SwitchField(FactoryPlacedObject door)=>door.Source.Type=="remains:obj:door4" &&
            Group(door)!=null && (door.Source.Params.TryGetValue("locktip",out var lockType) && lockType=="0" ||
                door.Source.Params.TryGetValue("inter",out string inter) && inter=="0" &&
                door.Room.Template.Template.StartsWith("remains:workshop:",StringComparison.Ordinal));
        public static bool ButtonField(FactoryPlacedObject door)=>EnclaveFieldControl.RemoteOnly(door) || SwitchField(door) || BunkerEncounter.Field(door) ||
            door.Room.Template.Template=="remains:thunder:room_2_2" && Group(door)=="a1" && door.Source.Type=="remains:obj:enclpole" ||
            door.Source.Type=="remains:obj:door4" &&
            door.Source.Params.TryGetValue("allid",out string group) &&
            (door.Room.Template.Template=="remains:art:room_8_1_1" && group=="a1" ||
             door.Source.Params.TryGetValue("hack",out var hack) && hack=="0" &&
             door.Room.Template.Template.StartsWith("remains:minst:",StringComparison.Ordinal));

        public static bool ArtilleryField(FactoryPlacedObject door)=>door.Source.Type=="remains:obj:enclpole" &&
            door.Room.Template.Template=="remains:art:room_9_1" && Group(door)=="a1";

        public static bool Driven(FactoryPlacedObject door,IEnumerable<FactoryPlacedObject> objects)
        {
            if(BunkerEncounter.Field(door))return true;
            if(!door.Source.Params.TryGetValue("allid",out string group)) return false;
            return objects.Any(other=>other.Room==door.Room && Group(other)==group &&
                other.Source.Params.TryGetValue("allact",out string action) &&
                (Button(other) && (action=="close" || action=="swap" || action=="open" || action=="unlock" || action=="hack" && ResearchField(door)) || other.Source.Type=="remains:obj:area" && action=="open"));
        }
        private static string Group(FactoryPlacedObject placement)=>placement.Source.Params.TryGetValue("allid",out string group)?group:null;
        private static bool LiftTerminal(FactoryPlacedObject placement)=>placement.Source.Type=="remains:obj:term" &&
            placement.Source.Params.TryGetValue("allact",out var action) && action=="move3";
        internal static bool OpenButton(FactoryPlacedObject placement)=>Button(placement) && Group(placement)!=null &&
            placement.Source.Params.TryGetValue("allact",out var action) && action=="open";
        internal enum LocalControl { None, PlateCode, DoorCode, Target }

        // Only accept complete, local groups. Keyed, scripted and moving mechanisms have their own rules.
        internal static LocalControl Control(FactoryPlacedObject placement)
        {
            var source=placement.Source;
            if(source.Type is not ("remains:obj:knop4" or "remains:obj:knop2") || source.Params.Count!=2 ||
                Group(placement) is not {} group || !source.Params.TryGetValue("allact",out var action) ||
                action is not ("open" or "swap"))return LocalControl.None;
            bool coded=source.Type=="remains:obj:knop4";
            string template=placement.Room.Template.Template;
            bool local=template.StartsWith("remains:mbase:",StringComparison.Ordinal) ||
                template.StartsWith("remains:canter:",StringComparison.Ordinal) ||
                template.StartsWith("remains:mane:",StringComparison.Ordinal);
            var result=LocalControl.None;
            foreach(var target in placement.Room.Template.Objects)
            {
                if(target.Id==source.Id || !target.Params.TryGetValue("allid",out var id) || id!=group)continue;
                bool plate=target.Type=="remains:obj:platform1";
                LocalControl kind;
                if(coded && plate)kind=LocalControl.PlateCode;
                else if(!local || !TrialDoorRules.Supported(target))return LocalControl.None;
                else if(coded && action=="swap" && target.Params.Count==1 &&
                    target.Type is "remains:obj:hatch2" or "remains:obj:door3" or "remains:obj:door4")
                    kind=LocalControl.DoorCode;
                else if(!coded && action=="open" && (plate || target.Type is "remains:obj:door3" or "remains:obj:door4" &&
                    TrialDoorRules.SignalOnly(target)))kind=LocalControl.Target;
                else return LocalControl.None;
                if(result!=LocalControl.None && result!=kind)return LocalControl.None;
                result=kind;
            }
            return result;
        }
        private static bool Button(FactoryPlacedObject placement)=>
            Control(placement)!=LocalControl.None || EnclaveFieldControl.Code(placement) || EnclaveFieldControl.Target(placement) ||
            placement.Room.Template.Template=="remains:thunder:room_2_2" && placement.Source.Type=="remains:obj:knop4" &&
            placement.Source.Params.TryGetValue("key",out var key) && key=="key_encl" ||
            placement.Source.Type is "remains:obj:knop1" or "remains:obj:knop3";
        private static string Local(FactoryPlacedObject placement)=>$"{placement.Room.Cell.X},{placement.Room.Cell.Y}:{placement.Source.Id}";
        private static string RoomId(FactoryPlacedObject placement)=>$"factory-cell:{placement.Room.Cell.X},{placement.Room.Cell.Y}";
        public void Install(FactoryLevelRoot root)
        {
            if(installed || root==null || root.Prepared==null || root.transform!=transform)
                throw new InvalidOperationException("Адаптер механизмов: нужен подготовленный корень; повторная установка запрещена.");
            if(platformLong==null || platformShort==null || button==null || repairButton==null)
                throw new InvalidOperationException("Адаптер механизмов: не заданы сериализованные определения.");
            var cell=(float)root.Prepared.Grid.Level.Cell;
            var created=new List<GameObject>();
            var platforms=new Dictionary<(FactoryRoomPlacement,string),List<FactoryPlacedObject>>();
            var toggleButtons=new List<string>();
            var terminals=new List<string>();
            var emitters=new List<string>();
            var additions=new List<string>();
            var workshopSignals=new List<string>();
            var panelButtons=new List<string>();
            var plateButtons=new List<string>();
            var localButtons=new List<string>();
            var cycles=root.Objects.Where(p=>Button(p) && p.Source.Params.TryGetValue("allact",out var action) && action is "move" or "pop")
                .Select(p=>(p.Room,Group(p))).ToHashSet();
            bool workshop=root.Prepared.Level=="workshop";
            bool tutorial=root.Prepared.Level=="begin";
            var linkedCycles=new HashSet<(FactoryRoomPlacement,string)>();
            if(workshop)
                foreach(var item in root.Objects)
                    foreach(var link in item.Source.Links)
                        if(link.TryGetValue("act",out var verb) && verb is "pop" or "move" && link.TryGetValue("targ",out var id))
                            linkedCycles.Add((item.Room,id));
            var issues=new List<string>();
            try
            {
                foreach(var placement in root.Objects.Where(p=>p.Source.Type is "remains:obj:platform2" or "remains:obj:platform3"))
                {
                    string group=Group(placement);
                    bool scripted=linkedCycles.Contains((placement.Room,placement.Source.Id));
                    // A shelf without a move element keeps the artwork supplied by the room.
                    if(!scripted && group==null && placement.Source.Type=="remains:obj:platform2" &&
                        placement.Source.Extra?.Items?.Any(item=>item.Text?.Contains("<move")==true)!=true)
                    {
                        var metal=platformShort.CreateDefinition();
                        fixedPlatforms.Add(new RoomSurface {x=placement.Position.x-metal.width*.5f,y=placement.Position.y+Lift,
                            width=metal.width,height=metal.height,texture=metal.surfaceTexture,movementSound=metal.movementSound,
                            oneWay=metal.oneWay,shotsPassThrough=metal.shotsPassThrough});
                        continue;
                    }
                    if(scripted)group=placement.Source.Id;
                    bool repeating=scripted || cycles.Contains((placement.Room,group));
                    if(!Route(placement,cell,repeating,out var delta,out var type,out var travel,out var wait,out bool automatic) || group==null && !automatic) {issues.Add($"{placement.Id}: нет группы или маршрута");continue;}
                    if(automatic) group??=placement.Source.Id;
                    if(scripted || automatic || placement.Source.Type=="remains:obj:platform3")additions.Add(Local(placement));
                    var node=Node("Платформа · "+placement.Id,placement.Position+new Vector2(0,Lift),created);
                    var moving=GeneratedRoomComponent.Add<RoomMovingPlatformPlacement>(node);
                    moving.Configure(Local(placement),RoomId(placement),group,type,delta);
                    moving.Timing(travel,wait,repeating || automatic,automatic);
                    if(!platforms.TryGetValue((placement.Room,group),out var members))
                        platforms.Add((placement.Room,group),members=new List<FactoryPlacedObject>());
                    members.Add(placement);
                    root.HideObjectArtwork(placement);
                }
                ReadPortals(root,cell);
                var liftControls=ReadLifts(root,cell);
                bool trial=root.Prepared.Trial!=null;
                var known=new HashSet<string>(root.GetComponentsInChildren<RoomDoorAuthoring>(true)
                    .Select(d=>d.StableId),StringComparer.Ordinal);
                var generator=trial?root.Objects.SingleOrDefault(p=>p.Source.Type=="remains:obj:generat" &&
                    p.Source.Params.TryGetValue("fun",out var fun) && fun=="generator"):null;
                if(generator!=null)
                {
                    var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(Node("Генератор · "+generator.Id,generator.Position,created));
                    entry.Configure(Local(generator),RoomId(generator),generator.Source.Id,null,repairButton,MechanismRepairStates.NeedsRepair);
                    entry.ConfigureDoors(root.Objects.Where(p=>p.Source.Type is "remains:obj:door4" or "remains:obj:door3" &&
                        p.Source.Params.ContainsKey("off")).Select(Local).Where(known.Contains).ToArray(),Vector2.zero);
                    entry.ConfigureTrial(new TrialSwitch {action="generator",manual=true,size=cell});
                }
                var enclaveControls=new List<string>();
                var switches=root.Prepared.Trial==null?root.Objects.Where(SwitchField).Select(Local).ToHashSet():new HashSet<string>();
                var panels=!trial?root.Objects.Where(CampaignBarriers.GroupedPanel).Select(Local).ToHashSet():new HashSet<string>();
                var doorGroups=root.Objects.Where(p=>Group(p)!=null && known.Contains(Local(p)))
                    .ToLookup(p=>(p.Room,Group(p)),Local);
                foreach(var placement in root.Objects.Where(p=>Button(p) || !trial && LiftTerminal(p) || p.Source.Type=="remains:obj:area" ||
                    (trial || workshop || tutorial) && p.Source.Type=="remains:obj:knop2"))
                {
                    if(workshop && WorkshopSignals.Control(placement))
                    {
                        bool zone=placement.Source.Type=="remains:obj:area";
                        var linkedDoors=WorkshopSignals.Targets(root,placement).Select(Local).ToArray();
                        if(!linkedDoors.All(known.Contains))throw new FormatException("Не найдена цель цеха "+placement.Id);
                        var origin=placement.Position+Vector2.up*Lift;
                        var extent=Vector2.zero;
                        if(zone)Area(root,placement,cell,out origin,out extent);
                        var view=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(Node("Команда цеха · "+placement.Id,origin,created));
                        view.Configure(Local(placement),RoomId(placement),placement.Source.Id,null,zone?button:Type(placement),MechanismRepairStates.Ready);
                        view.ConfigureDoors(linkedDoors,extent);
                        view.ConfigureTrial(new TrialSwitch {action="open",manual=true,size=cell});
                        if(!zone)root.HideObjectArtwork(placement);
                        workshopSignals.Add(Local(placement));
                        continue;
                    }
                    if(workshop && CreateLinkedControl(root,placement,cell,known,created))
                    {
                        additions.Add(Local(placement));
                        continue;
                    }
                    if(liftControls.TryGetValue(placement,out var liftControl))
                    {
                        var node=Node("Переключатель подъёмника · "+placement.Id,placement.Position+Vector2.up*Lift,created);
                        var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node);
                        entry.Configure(Local(placement),RoomId(placement),liftControl.group,null,Type(placement),Repair(placement));
                        entry.ConfigureTrial(new TrialSwitch {action=liftControl.action,manual=true,size=cell,
                            duration=liftControl.action=="liftOff"?1:0});
                        root.HideObjectArtwork(placement);
                        continue;
                    }
                    if(root.Prepared.Trial?.id=="talisman" && placement.Source.Type=="remains:obj:area" &&
                        placement.Source.Params.TryGetValue("allact",out var trigger) && trigger=="activate")continue; // AlicornFields.Bind
                    if((trial || tutorial && placement.Source.Extra?.Items!=null) && placement.Source.Type!="remains:obj:area" &&
                        TrialSwitchLayout.Read(root,placement,known,out var linked) is { } control)
                    {
                        var node=Node("Кнопка испытания · "+placement.Id,placement.Position+new Vector2(0,Lift),created);
                        var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node);
                        entry.Configure(Local(placement),RoomId(placement),Group(placement)??placement.Source.Id,null,Type(placement),Repair(placement));
                        entry.ConfigureDoors(linked,Vector2.zero);
                        entry.ConfigureTrial(control);
                        if(tutorial)additions.Add(Local(placement));
                        if(control.emitter!=null)emitters.Add(Local(placement));
                        root.HideObjectArtwork(placement);
                        continue;
                    }
                    if(!placement.Source.Params.TryGetValue("allact",out string action)) continue;
                    string group=Group(placement);bool isButton=Button(placement) || LiftTerminal(placement);
                    if(action=="hack" && isButton && root.Prepared.Level=="nio" && group!=null &&
                        root.Objects.Any(target=>target.Room==placement.Room && ResearchField(target) && Group(target)==group))
                        action="open";
                    if(group==null) {issues.Add($"{placement.Id}: команда {action} без группы");continue;}
                    if(isButton && action is "move3" or "move" or "pop")
                    {
                        if(!platforms.TryGetValue((placement.Room,group),out var members)) {issues.Add($"{placement.Id}: нет платформы группы {group}");continue;}
                        // move3/move use a representative member. pop pauses every member at its current phase.
                        string platform=action=="pop"?null:Local(members[0]);
                        if(platform!=null && additions.Contains(platform))additions.Add(Local(placement));
                        var node=Node("Кнопка платформы · "+placement.Id,placement.Position+new Vector2(0,Lift),created);
                        var panelType=Type(placement);
                        if(LiftTerminal(placement))
                        {
                            panelType=MechanismCatalogAsset.Load().Button(TerminalId);
                            terminals.Add(Local(placement));
                        }
                        var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node);
                        entry.Configure(Local(placement),RoomId(placement),group,platform,panelType,Repair(placement));
                        if(action=="pop")
                        {
                            entry.ConfigureTrial(new TrialSwitch {action="press",manual=true,size=cell,
                                platform=new PlatformCommand {action=action,targets=members.Select(p=>p.Id).ToArray()}});
                            toggleButtons.Add(Local(placement));
                        }
                        root.HideObjectArtwork(placement);
                    }
                    else if((action=="swap" || action=="unlock" || action=="close") && isButton || action=="open" || action=="close" && BunkerEncounter.Closes(placement))
                    {
                        var doors=doorGroups[(placement.Room,group)].ToArray();
                        if(doors.Length==0) {issues.Add($"{placement.Id}: нет дверей группы {group}");continue;}
                        Vector2 position=placement.Position,area=Vector2.zero;
                        if(!isButton) Area(root,placement,cell,out position,out area);
                        var node=Node((isButton?"Кнопка дверей · ":"Область дверей · ")+placement.Id,position+new Vector2(0,isButton?Lift:0),created);
                        var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node);
                        entry.Configure(Local(placement),RoomId(placement),group,null,isButton?Type(placement):button,isButton?Repair(placement):MechanismRepairStates.Ready);
                        entry.ConfigureDoors(doors,area);
                        var local=Control(placement);
                        if(local!=LocalControl.None)
                        {
                            bool target=local==LocalControl.Target;
                            entry.ConfigureTrial(new TrialSwitch {action=action,manual=true,size=cell,coded=!target,damageType=target?"*":null});
                            (local==LocalControl.PlateCode?plateButtons:localButtons).Add(Local(placement));
                        }
                        else if(action=="close" || doors.All(switches.Contains)) additions.Add(Local(placement));
                        else if(OpenButton(placement) && doors.All(panels.Contains))panelButtons.Add(Local(placement));
                        if(EnclaveFieldControl.Code(placement) || EnclaveFieldControl.Target(placement))
                        {
                            bool coded=EnclaveFieldControl.Code(placement);
                            if(doors.Length!=(coded?2:1))throw new FormatException("Неверная группа барьера "+placement.Id);
                            entry.ConfigureTrial(new TrialSwitch {action=action,manual=true,size=cell,coded=coded,damageType=coded?null:"*"});
                            enclaveControls.Add(Local(placement));
                        }
                        else if(local==LocalControl.None && (action=="close" || isButton && (action=="open" || action=="unlock")))
                            entry.ConfigureTrial(new TrialSwitch {action=action,manual=true,size=cell});
                        if(isButton) root.HideObjectArtwork(placement);
                    }
                    else issues.Add($"{placement.Id}: команда {action} не поддержана");
                }
                if(created.Count>0)
                {
                    if(GetComponent<RoomMechanismContent>()!=null) throw new InvalidOperationException("Корень завода уже содержит механизмы.");
                    var content=GeneratedRoomComponent.Add<RoomMechanismContent>(gameObject);
                    string patch=terminals.Count>0?Patch+"-terminals":generator==null?Patch:Patch+"-generator";
                    ContentExpansion expansion=null;
                    if(terminals.Count>0)expansion=new ContentExpansion {previousPatch=Patch,additions=terminals.ToArray()};
                    if(generator!=null)expansion=new ContentExpansion {previousPatch=Patch,additions=new[]{Local(generator)}};
                    if(emitters.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,emitters.ToArray());
                        patch+="-emitters";
                    }
                    if(additions.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,additions.ToArray());
                        patch+="-routes";
                    }
                    if(enclaveControls.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,enclaveControls.ToArray());
                        patch+="-enclave";
                    }
                    if(workshopSignals.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,workshopSignals.ToArray());
                        patch+="-workshop";
                    }
                    if(panelButtons.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,panelButtons.ToArray());
                        patch+="-panels";
                    }
                    if(plateButtons.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,plateButtons.ToArray());
                        patch+="-plates";
                    }
                    if(localButtons.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,localButtons.ToArray());
                        patch+="-local";
                    }
                    if(toggleButtons.Count>0)
                    {
                        expansion=ContentExpansionRules.Append(patch,expansion,toggleButtons.ToArray());
                        patch+="-pop";
                    }
                    content.Configure(patch);
                    if(expansion!=null)content.ConfigureExpansion(expansion);
                }
                installed=true;
            }
            catch
            {
                foreach(var item in created) {if(Application.isPlaying) Destroy(item);else DestroyImmediate(item);}
                throw;
            }
            if(issues.Count>0) Debug.LogWarning($"Завод {root.Prepared.Physics.id}: механизмы пропущены, {issues.Count}: {string.Join("; ",issues)}",this);
        }
        private bool CreateLinkedControl(FactoryLevelRoot root,FactoryPlacedObject source,float cell,
            HashSet<string> doors,List<GameObject> created)
        {
            if(source.Source.Links.Count!=1)return false;
            var link=source.Source.Links.First();
            if(!link.TryGetValue("act",out var act))return false;
            bool area=source.Source.Type=="remains:obj:area",hit=source.Source.Type=="remains:obj:knop2";
            var control=new TrialSwitch {action="press",manual=!hit,damageType=hit?"*":null,size=cell};
            string[] targets=Array.Empty<string>();
            if(act=="allact" && link.TryGetValue("val",out string move) && move=="move2" && link.TryGetValue("n",out string group))
            {
                control.platform=new PlatformCommand {action=move,targets=root.Objects.Where(p=>p.Room==source.Room &&
                    p.Source.Type=="remains:obj:platform3" && Group(p)==group).Select(p=>p.Id).ToArray()};
            }
            else if(link.TryGetValue("targ",out var target) && act is "open" or "pop" or "move" or "stop")
            {
                var placement=root.Objects.Single(p=>p.Room==source.Room && p.Source.Id==target);
                if(act=="open")
                {
                    if(!doors.Contains(Local(placement)))throw new InvalidOperationException($"Нет люка {target} у кнопки {source.Id}.");
                    control.action="open";
                    targets=new[]{Local(placement)};
                }
                else control.platform=new PlatformCommand {action=act,targets=new[]{placement.Id}};
            }
            else return false;
            Vector2 size=Vector2.zero,position=source.Position+Vector2.up*Lift;
            if(area) Area(root,source,cell,out position,out size);
            var view=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(Node("Команда цеха · "+source.Id,position,created));
            view.Configure(Local(source),RoomId(source),source.Source.Id,null,button,MechanismRepairStates.Ready);
            view.ConfigureDoors(targets,size);
            view.ConfigureTrial(control);
            if(!area)root.HideObjectArtwork(source);
            return true;
        }

        // Workshop 18 stands its records this much above the source cell.
        private const float Lift=.02f;
        private GameObject Node(string title,Vector2 position,List<GameObject> created)
        {
            var node=new GameObject(title);node.transform.SetParent(transform,false);node.transform.localPosition=position;
            created.Add(node);return node;
        }
        private MechanismButtonAsset Type(FactoryPlacedObject placement)=>placement.Source.Type=="remains:obj:knop3"?repairButton:button;
        private static string Repair(FactoryPlacedObject placement)=>
            placement.Source.Type=="remains:obj:knop3"?MechanismRepairStates.NeedsRepair:MechanismRepairStates.Ready;
        // <move dx="21" tstay="30" tmove="180"/>: Interact.as, dx turns with a mirrored room, dy grows downwards.
        internal static bool TryMove(FactoryPlacedObject placement,float cell,out Vector2 delta,out int move,out int stay)
            =>TryMove(placement,cell,out delta,out move,out stay,out _);
        internal static bool TryMove(FactoryPlacedObject placement,float cell,out Vector2 delta,out int move,out int stay,out bool automatic)
        {
            delta=default;move=stay=0;automatic=false;
            string text=placement.Source.Extra?.Items?.FirstOrDefault(item=>item.Text?.Contains("<move")==true)?.Text;
            if(text==null)return false;
            var node=System.Xml.Linq.XElement.Parse(text);
            int dx=(int?)node.Attribute("dx")??0,dy=(int?)node.Attribute("dy")??0;
            // Interact.as sets moveSt=4 when the move element has its on attribute.
            automatic=node.Attribute("on")!=null;
            move=(int?)node.Attribute("tmove")??0;
            stay=(int?)node.Attribute("tstay")??0;
            if(dx==0 && dy==0 || move<=0 || stay<0)return false;
            delta=new Vector2((placement.Room.Cell.Mirror?-dx:dx)*cell,-dy*cell);
            return true;
        }

        private bool Route(FactoryPlacedObject placement,float cell,bool repeating,out Vector2 delta,out MovingPlatformAsset type,out double travel,out double wait,out bool automatic)
        {
            delta=default;type=null;travel=wait=0;
            if(!TryMove(placement,cell,out delta,out int move,out int stay,out automatic))return false;
            double seconds=move/30.0;
            if(placement.Source.Type=="remains:obj:platform3")
            {
                type=MechanismCatalogAsset.Load().Platform(WorkshopPlatformId);
                travel=seconds;
                if(repeating || automatic) wait=stay/30.0;
                return true;
            }
            if(repeating || automatic)
            {
                type=platformShort;
                travel=seconds;
                wait=stay/30.0;
                return true;
            }
            if(move==180)type=platformLong;
            else if(move==120)type=platformShort;
            // The object is still platform2. Routes such as tower2 supply their own
            // duration instead of the standard timing stored on the shared asset.
            else {type=platformShort;travel=seconds;}
            return true;
        }
        // Area.as: from the cell upward and rightward, w and h in cells (two by default).
        private static void Area(FactoryLevelRoot root,FactoryPlacedObject placement,float cell,out Vector2 position,out Vector2 size)
        {
            var bounds=AreaCells(placement.Room,placement.Source);
            position=root.Offset(placement.Room)+new Vector2(bounds.center.x*cell,bounds.yMin*cell);
            size=new Vector2(bounds.width*cell,bounds.height*cell);
        }

        internal static RectInt AreaCells(FactoryRoomPlacement room,RoomObject source)
        {
            int Size(string key)=>source.Params.TryGetValue(key,out string value)?int.Parse(value,CultureInfo.InvariantCulture):2;
            int width=Size("w"),height=Size("h");
            int x=room.Cell.Mirror?room.Template.Width-source.X-width:source.X;
            return new RectInt(x,source.Y,width,height);
        }
    }
}
