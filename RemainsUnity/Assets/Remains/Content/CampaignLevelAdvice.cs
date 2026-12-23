using System;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // An informational page for the local visitor. It does not change a shared quest or unlock a door.
    internal sealed class CampaignLevelAdvice
    {
        internal readonly string Destination;
        internal readonly Rect Bounds;
        internal readonly FactoryPlacedObject Marker;

        private CampaignLevelAdvice(string destination,FactoryPlacedObject marker)
        {
            Destination=destination;
            Marker=marker;
            Bounds=CampaignAreas.AreaBounds(marker);
        }

        internal static CampaignLevelAdvice Prepare(FactoryLevelRoot root)
        {
            string level=root.Prepared.Level;
            if(!WorldFactories.IsExitRoom(level))return null;
            string expected=WorldFactories.ExitPassage(level);
            if(expected is null or "raiders")return null;
            CampaignLevelAdvice result=null;
            foreach(var point in root.Objects)
            {
                if(point.Source.Type!="remains:obj:area" || point.Source.Extra?.Items is not {} scripts)continue;
                foreach(var script in scripts)
                {
                    var node=XElement.Parse(script.Text);
                    if(node.Name!="scr")continue;
                    var steps=node.Elements("s").ToArray();
                    if(!steps.Any(s=>(string)s.Attribute("act")=="landlevel"))continue;
                    if(result!=null || steps.Length!=3 || (string)steps[0].Attribute("act")!="landlevel" ||
                        (string)steps[0].Attribute("val")!=expected || (string)steps[1].Attribute("act")!="off" ||
                        (string)steps[1].Attribute("targ")!="this" || (string)steps[2].Attribute("act")!="control on")
                        throw new FormatException($"Изменился сценарий рекомендации {level}, зона {point.Id}, цель {expected}, предыдущая зона {result?.Marker.Id}, действия {node}.");
                    result=new CampaignLevelAdvice(expected,point);
                }
            }
            return result??throw new FormatException($"Нет зоны landlevel в {level} перед переходом в {expected}.");
        }
    }
}
