using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    internal static class CampaignInteraction
    {
        public const string CoreTerminal="47v40ZZD8fsZCtR2";

        // Rooms/Original/prob/camp. Validate both embedded scripts once at layout installation.
        public static string CampScript(FactoryPlacedObject point,bool entrance)
        {
            string dialogue=entrance?CampaignSearch.CampArrival:CampaignSearch.CampInspection;
            var actions=point.Source.Extra?.Items?.Select(x=>XElement.Parse(x.Text))
                .SingleOrDefault(x=>x.Name=="scr")?.Elements("s").ToArray();
            if(actions==null || actions.Length!=(entrance?3:1) ||
                (string)actions[0].Attribute("act")!="dialog" || (string)actions[0].Attribute("val")!=dialogue ||
                entrance && ((string)actions[1].Attribute("act")!="showstage" || (string)actions[1].Attribute("val")!=CampaignSearch.Quest ||
                    (string)actions[1].Attribute("n")!="2" || (string)actions[2].Attribute("act")!="off" || (string)actions[2].Attribute("targ")!="this") ||
                !entrance && (!point.Source.Params.TryGetValue("inter",out string mode) || mode!="12"))
                throw new FormatException($"Изменился сценарий лагеря {point.Id}, ожидался диалог {dialogue}.");
            return dialogue;
        }

        // Resolve cross-room targets once while indexing the installed layout.
        public static FactoryPanel CoreReport(FactoryLevelRoot root,FactoryPlacedObject point,UnityEngine.Rect area)
        {
            var script=point.Source.Extra?.Items?.Select(x=>XElement.Parse(x.Text)).SingleOrDefault(x=>x.Name=="scr");
            var commands=script?.Elements("s").ToArray();
            if(commands==null || commands.Length!=4 || (string)commands[3].Attribute("act")!="dialog" ||
                (string)commands[3].Attribute("val")!=FactoryPanel.CoreReport)
                throw new FormatException("Неверная последовательность команд терминала "+point.Id);
            var targets=commands.Take(3).Select(command=>
            {
                string key=(string)command.Attribute("targ");
                if((string)command.Attribute("act")!="open" || key is not ("coreD1" or "coreD2" or "coreD3"))
                    throw new FormatException($"Неизвестная команда терминала {point.Id} для поля {key}");
                return root.Objects.Single(o=>o.Source.Id==key && o.Source.Type=="remains:obj:door4").Id;
            }).ToArray();
            if(targets.Distinct().Count()!=3)throw new FormatException("Повтор поля у терминала "+point.Id);
            return FactoryPanel.ForCoreReport(point.Id,area,Duration(point),targets);
        }

        // Original Interact.t_action / UnitPlayer.actionObj. No electronic lock on these actions.
        public static double Duration(FactoryPlacedObject marker)
        {
            if(!marker.Source.Params.TryGetValue("time",out var text) ||
                !int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out int ticks) || ticks<=0)
                throw new FormatException("Не задана длительность сюжетного действия "+marker.Id);
            return ticks/30d;
        }
    }
}
