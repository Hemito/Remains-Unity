using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public sealed partial class FactorySecurity
    {
        readonly Dictionary<string,string> collapsePanels=new(StringComparer.Ordinal);
        readonly Dictionary<string,string> collapseEvents=new(StringComparer.Ordinal);

        string tunnelCharge;

        void IndexCollapse(FactoryLevelRoot root,FactoryPlacedObject button,float cell)
        {
            var script=button.Source.Extra?.Items?.Select(x=>XElement.Parse(x.Text))
                .Where(x=>x.Name=="scr").SelectMany(x=>x.Elements("s")).SingleOrDefault();
            if(script==null || (string)script.Attribute("act")!="dam" || terrain==null)
                throw new FormatException("Неизвестный сценарий кнопки "+button.Id);
            var target=root.Objects.Single(p=>p.Room==button.Room && p.Source.Id==(string)script.Attribute("targ"));
            string hazard=null;
            if(target.Source.Type=="remains:obj:area")
            {
                int amount=(int)script.Attribute("val");
                terrain.LinkCells(button.Id,target,cell,amount,level);
            }
            else if(target.Source.Type=="remains:obj:expl1")
            {
                // In sliv the authored breakable strip is immediately above the event object.
                var strip=root.Objects.Single(p=>p.Room==button.Room && p.Source.Type=="remains:obj:area" &&
                    p.Source.Params.ContainsKey("tilehp") && p.Source.Y==target.Source.Y+1 &&
                    FactoryMechanismAdapter.AreaCells(p.Room,p.Source).Contains(new Vector2Int(
                        Mathf.FloorToInt(target.Position.x/cell),p.Source.Y)));
                hazard=target.Id;
                collapseEvents.Add(hazard,button.Id);
                terrain.LinkCells(button.Id,strip,cell,null,level);
            }
            else throw new FormatException($"Кнопка {button.Id}: неизвестная цель {target.Id}.");
            RegisterSwitch(button,cell,hazard);
        }

        void RegisterSwitch(FactoryPlacedObject button,float cell,string hazard)
        {
            collapsePanels.Add(button.Id,hazard);
            var bounds=new Rect(button.Position.x-cell*.5f,button.Position.y,cell,cell);
            panels.Add(button.Id,new FactoryPanel(button.Id,level,bounds,PanelKind.Trigger,requiredHazard:hazard));
        }

        public void ActivateSwitch(WorldState world,string id,Action<HazardState> trigger)
        {
            var target=collapsePanels[id];
            if(target==null)terrain.Press(world,id);
            else trigger(world.hazards.Single(h=>h.id==target && h.level==level));
        }

        public void OnHazardEvent(WorldState world,HazardState hazard)
        {
            // Unit.die запускает scrDie. UnitDamager.activate взрывает исправный
            // заряд и снимает его через disarm, без вызова сценария смерти.
            if(hazard.id==tunnelCharge && hazard.health<=0 && world.campaign!=null)
                world.campaign.tunnelChargeDestroyed=true;
            if(collapseEvents.TryGetValue(hazard.id,out string button))terrain.Press(world,button);
        }
    }
}
