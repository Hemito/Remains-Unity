using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public sealed partial class FactorySecurity
    {
        private readonly HashSet<string> codedButtons=new(StringComparer.Ordinal);
        private readonly Dictionary<string,string> terrainButtons=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(string[] doors,(string key,int count)[] items)> dataTerminals=new();

        internal static bool OpensFields(FactoryPlacedObject placement,out string group)
        {
            group=null;
            return placement.Source.Type=="remains:obj:term2" &&
                placement.Source.Params.TryGetValue("allact",out string action) && action=="open" &&
                placement.Source.Params.TryGetValue("allid",out group) && !string.IsNullOrWhiteSpace(group);
        }

        // Unlike grouped locks the lower Stable terminal names one field in its own room.
        internal static bool DirectFieldTerminal(FactoryPlacedObject placement)=>
            placement.Source.Type=="remains:obj:term2" && placement.Room.Template.Template=="remains:prob:exit_stable1";

        internal static FactoryPlacedObject DirectField(FactoryLevelRoot root,FactoryPlacedObject terminal)
        {
            var links=terminal.Source.Links;
            if(links.Count!=1 || !links[0].TryGetValue("act",out var action) || action!="open" ||
                !links[0].TryGetValue("targ",out var target))
                throw new FormatException("Не задана команда открытия поля у терминала "+terminal.Id);
            var field=root.Objects.SingleOrDefault(p=>p.Room==terminal.Room && p.Source.Id==target &&
                p.Source.Type=="remains:obj:door4");
            return field??throw new FormatException($"У терминала {terminal.Id} нет поля {target} в своей комнате.");
        }

        private string hydroponics;
        internal static bool IsHydroponicsTerminal(FactoryLevelRoot root,FactoryPlacedObject placement)=>
            root.Prepared.Trial?.id=="sttech" && placement.Source.Id=="sttechF1" && placement.Source.Type=="remains:obj:term3";

        private void IndexDataTerminal(FactoryLevelRoot root,FactoryPlacedObject placement,float cell)
        {
            var obj=placement.Source;
            if(IsHydroponicsTerminal(root,placement))hydroponics=placement.Id;
            string[] doors=Array.Empty<string>();
            if(DirectFieldTerminal(placement))doors=new[]{DirectField(root,placement).Id};
            else if(obj.Params.TryGetValue("allact",out string action))
            {
                if(action!="open" || !obj.Params.TryGetValue("allid",out string group))
                    throw new FormatException("Неизвестная команда терминала "+placement.Id);
                doors=root.Objects.Where(other=>other.Room==placement.Room && other.Source.Type=="remains:obj:door4" &&
                    other.Source.Params.TryGetValue("allid",out var link) && link==group).Select(other=>other.Id).ToArray();
                if(doors.Length==0)throw new FormatException("Пустая группа терминала "+placement.Id);
            }
            var items=obj.Items.Select(row=>
            {
                string key="item:"+row["id"];
                ExportedContentCatalog.Load().Require(key);
                int count=row.TryGetValue("kol",out var n)?int.Parse(n,CultureInfo.InvariantCulture):1;
                if(count<=0)throw new FormatException("Количество предметов терминала "+placement.Id);
                return (key,count);
            }).ToArray();
            IndexTerminalPanel(placement,cell,PanelKind.Data);
            dataTerminals.Add(placement.Id,(doors,items));
        }

        private void IndexTerminalPanel(FactoryPlacedObject placement,float cell,PanelKind kind)
        {
            var parameters=placement.Source.Params;
            int? Number(string key)
            {
                if(!parameters.TryGetValue(key,out var text)) return null;
                if(int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out int value)) return value;
                throw new FormatException($"Терминал {placement.Id}: неверный параметр {key}={text}.");
            }
            int? difficulty=Number("lock");
            if(kind==PanelKind.Data && !difficulty.HasValue && !OpensFields(placement,out _))
                throw new FormatException($"Терминал данных {placement.Id}: отсутствует lock.");
            var bounds=new Rect(placement.Position.x-cell*.5f,placement.Position.y,cell,cell);
            int alarm=difficulty==0?0:Number("mine")??0;
            if(alarm>0 && Number("minetip")!=6)
                throw new FormatException($"Терминал {placement.Id}: неизвестный тип защиты, ожидается minetip=6.");
            bool key=kind==PanelKind.Locks && placement.Id==CampaignKeys.EnclaveTerminal &&
                parameters.TryGetValue("key",out var keyId) && keyId=="key_encl";
            var panel=new FactoryPanel(placement.Id,level,bounds,kind,difficulty,Number("locklevel")??0,Number("lockatt"),
                alarmLevel:alarm,enclaveKey:key);
            panels.Add(panel.id,panel);
            if(panel.Alarm!=null) panels.Add(panel.Alarm.id,panel.Alarm);
        }

        // Called for the first successful host operation only. The resolved panel is the shared receipt.
        public void ReadData(WorldState world,ActorState actor,string id)
        {
            if(codedButtons.Contains(id))return; // Unlock only. Interact.actOsn requires a separate press when once=0.
            if(terrainButtons.TryGetValue(id,out string sourceId))
            {
                terrain.Press(world,sourceId);
                return;
            }
            var data=dataTerminals[id];
            if(id==hydroponics)Hydroponics.Read(world.campaign,level);
            FactoryPanel.OpenFields(world,FactoryPanel.ResolveFields(world,level,data.doors));
            foreach(var item in data.items)
            {
                InventoryStacks.Add(actor,SharedInventory.Create(item.key,item.count));
                CampaignOrders.ObserveData(world.campaign,item.key);
            }
            if(data.items.Length>0)
            {
                actor.revision++;
                WorldChanges.Mark(world,actor);
            }
            TrialProgress.Record(world,level,id,"box");
        }
    }
}
