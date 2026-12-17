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
    // (allact move3), buttons that swap a door group (swap) and areas that open one (open). Groups live inside a room, as
    // in Location.allAct. Saved worlds gain them through their own patch, a later visit changes nothing.
    public sealed class FactoryMechanismAdapter : MonoBehaviour
    {
        public const string TerminalId="base:lift-terminal";
        public const string Patch="base:factory-generated:mechanisms-v1";
        [SerializeField,InspectorName("Платформа: долгий ход (6 с)")] private MovingPlatformAsset platformLong;
        [SerializeField,InspectorName("Платформа: короткий ход (4 с)")] private MovingPlatformAsset platformShort;
        [SerializeField,InspectorName("Кнопка")] private MechanismButtonAsset button;
        [SerializeField,InspectorName("Кнопка, нуждается в ремонте")] private MechanismButtonAsset repairButton;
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

        private HashSet<FactoryPlacedObject> ReadLifts(FactoryLevelRoot root,float cell)
        {
            var controls=new HashSet<FactoryPlacedObject>();
            var switches=root.Objects.Where(Button).ToLookup(p=>p.Room);
            foreach(var area in root.Objects.Where(p=>p.Source.Type=="remains:obj:area" && p.Source.Params.ContainsKey("grav")))
            {
                string group=Group(area);
                var control=switches[area.Room].SingleOrDefault(p=>
                    group!=null && Group(p)==group && p.Source.Params.TryGetValue("allact",out var action) && action=="onoff" ||
                    p.Source.Links.Any(link=>link.TryGetValue("act",out var act) && act=="onoff" &&
                        link.TryGetValue("targ",out var target) && target==area.Source.Id));
                bool on=!area.Source.Params.TryGetValue("off",out string off) || off=="0";
                if(control!=null)controls.Add(control);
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
        public static bool Driven(FactoryPlacedObject door,IEnumerable<FactoryPlacedObject> objects)
        {
            if(!door.Source.Params.TryGetValue("allid",out string group)) return false;
            return objects.Any(other=>other.Room==door.Room && Group(other)==group &&
                other.Source.Params.TryGetValue("allact",out string action) &&
                (Button(other) && (action=="swap" || action=="open") || other.Source.Type=="remains:obj:area" && action=="open"));
        }
        private static string Group(FactoryPlacedObject placement)=>placement.Source.Params.TryGetValue("allid",out string group)?group:null;
        private static bool LiftTerminal(FactoryPlacedObject placement)=>placement.Source.Type=="remains:obj:term" &&
            placement.Source.Params.TryGetValue("allact",out var action) && action=="move3";
        private static bool Button(FactoryPlacedObject placement)=>placement.Source.Type is "remains:obj:knop1" or "remains:obj:knop3";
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
            var platforms=new Dictionary<(FactoryRoomPlacement,string),string>();
            var terminals=new List<string>();
            var emitters=new List<string>();
            var cycles=root.Objects.Where(p=>Button(p) && p.Source.Params.TryGetValue("allact",out var action) && action=="move")
                .Select(p=>(p.Room,Group(p))).ToHashSet();
            var issues=new List<string>();
            try
            {
                foreach(var placement in root.Objects.Where(p=>p.Source.Type=="remains:obj:platform2"))
                {
                    string group=Group(placement);
                    bool repeating=cycles.Contains((placement.Room,group));
                    if(group==null || !Route(placement,cell,repeating,out var delta,out var type,out var travel,out var wait)) {issues.Add($"{placement.Id}: нет группы или маршрута");continue;}
                    var node=Node("Платформа · "+placement.Id,placement.Position+new Vector2(0,Lift),created);
                    var moving=GeneratedRoomComponent.Add<RoomMovingPlatformPlacement>(node);
                    moving.Configure(Local(placement),RoomId(placement),group,type,delta);
                    moving.Timing(travel,wait,repeating);
                    if(!platforms.TryAdd((placement.Room,group),Local(placement)) && !repeating)
                        throw new InvalidOperationException("Адаптер механизмов: вторая платформа одиночного подъёмника: "+placement.Id);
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
                var doorGroups=root.Objects.Where(p=>Group(p)!=null && known.Contains(Local(p)))
                    .ToLookup(p=>(p.Room,Group(p)),Local);
                foreach(var placement in root.Objects.Where(p=>Button(p) || !trial && LiftTerminal(p) || p.Source.Type=="remains:obj:area" ||
                    trial && p.Source.Type=="remains:obj:knop2"))
                {
                    if(liftControls.Contains(placement))
                    {
                        var node=Node("Переключатель подъёмника · "+placement.Id,placement.Position+Vector2.up*Lift,created);
                        var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node);
                        entry.Configure(Local(placement),RoomId(placement),Group(placement)??placement.Source.Id,null,Type(placement),Repair(placement));
                        entry.ConfigureTrial(new TrialSwitch {action="lift",manual=true,size=cell});
                        root.HideObjectArtwork(placement);
                        continue;
                    }
                    if(trial && placement.Source.Type!="remains:obj:area" &&
                        TrialSwitchLayout.Read(root,placement,known,out var linked) is { } control)
                    {
                        var node=Node("Кнопка испытания · "+placement.Id,placement.Position+new Vector2(0,Lift),created);
                        var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node);
                        entry.Configure(Local(placement),RoomId(placement),Group(placement)??placement.Source.Id,null,Type(placement),Repair(placement));
                        entry.ConfigureDoors(linked,Vector2.zero);
                        entry.ConfigureTrial(control);
                        if(control.emitter!=null)emitters.Add(Local(placement));
                        root.HideObjectArtwork(placement);
                        continue;
                    }
                    if(!placement.Source.Params.TryGetValue("allact",out string action)) continue;
                    string group=Group(placement);bool isButton=Button(placement) || LiftTerminal(placement);
                    if(group==null) {issues.Add($"{placement.Id}: команда {action} без группы");continue;}
                    if((action=="move3" || action=="move") && isButton)
                    {
                        if(!platforms.TryGetValue((placement.Room,group),out string platform)) {issues.Add($"{placement.Id}: нет платформы группы {group}");continue;}
                        var node=Node("Кнопка платформы · "+placement.Id,placement.Position+new Vector2(0,Lift),created);
                        var panelType=Type(placement);
                        if(LiftTerminal(placement))
                        {
                            panelType=MechanismCatalogAsset.Load().Button(TerminalId);
                            terminals.Add(Local(placement));
                        }
                        GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node).Configure(Local(placement),RoomId(placement),group,platform,panelType,Repair(placement));
                        root.HideObjectArtwork(placement);
                    }
                    else if(action=="swap" && isButton || action=="open")
                    {
                        var doors=doorGroups[(placement.Room,group)].ToArray();
                        if(doors.Length==0) {issues.Add($"{placement.Id}: нет дверей группы {group}");continue;}
                        Vector2 position=placement.Position,area=Vector2.zero;
                        if(!isButton) Area(root,placement,cell,out position,out area);
                        var node=Node((isButton?"Кнопка дверей · ":"Область дверей · ")+placement.Id,position+new Vector2(0,isButton?Lift:0),created);
                        var entry=GeneratedRoomComponent.Add<RoomMechanismButtonPlacement>(node);
                        entry.Configure(Local(placement),RoomId(placement),group,null,isButton?Type(placement):button,isButton?Repair(placement):MechanismRepairStates.Ready);
                        entry.ConfigureDoors(doors,area);
                        if(action=="open" && isButton)
                            entry.ConfigureTrial(new TrialSwitch {action="open",manual=true,size=cell});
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
        {
            delta=default;move=stay=0;
            string text=placement.Source.Extra?.Items?.FirstOrDefault(item=>item.Text?.Contains("<move")==true)?.Text;
            if(text==null)return false;
            var node=System.Xml.Linq.XElement.Parse(text);
            int dx=(int?)node.Attribute("dx")??0,dy=(int?)node.Attribute("dy")??0;
            move=(int?)node.Attribute("tmove")??0;
            stay=(int?)node.Attribute("tstay")??0;
            if(dx==0 && dy==0 || move<=0 || stay<0)return false;
            delta=new Vector2((placement.Room.Cell.Mirror?-dx:dx)*cell,-dy*cell);
            return true;
        }

        private bool Route(FactoryPlacedObject placement,float cell,bool repeating,out Vector2 delta,out MovingPlatformAsset type,out double travel,out double wait)
        {
            delta=default;type=null;travel=wait=0;
            if(!TryMove(placement,cell,out delta,out int move,out int stay))return false;
            double seconds=move/30.0;
            if(repeating)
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
