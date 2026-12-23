using System;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // Привязка сценарной зоны к одной станции по имени цели из скрипта.
    internal sealed class CheckpointSignals
    {
        readonly Rect bounds;
        readonly TravelPoint station;

        CheckpointSignals(FactoryPlacedObject zone,TravelPoint destination)
        {
            bounds=CampaignAreas.AreaBounds(zone);
            station=destination;
        }

        public bool Observe(CampaignState state,ActorState actor)
        {
            bool inside=CampaignAreas.InArea(actor,bounds);
            if(station.level=="begin")
            {
                if(CampaignMeeting.Find(state,"begin") is not {tick:>=TutorialStation.Activating} scene)return false;
                inside|=scene.visitor==actor.id;
            }
            return CampaignCheckpoints.Entrance(state,actor,station,inside);
        }

        public static CheckpointSignals Prepare(FactoryLevelRoot root)
        {
            string level=root.Prepared.Level;
            if(level is not ("begin" or "hql" or "post" or "comm" or "art"))return null;
            CheckpointSignals result=null;
            foreach(var point in root.Objects)
            {
                var obj=point.Source;
                if(obj.Type!="remains:obj:area")continue;
                obj.Params.TryGetValue("scr",out string script);
                string target=(level,script) switch
                {
                    ("begin","beginMtn")=>"begCP",
                    ("art","fortRocks1")=>"artF1",
                    ("comm","commStory0")=>"commCheck",
                    ("post" or "hql",null)=>Inline(point),
                    _=>null
                };
                if(target==null)continue;
                var destinations=root.Checkpoints.Where(pair=>pair.Key.Source.Id==target).ToArray();
                if(result!=null || destinations.Length!=1)
                    throw new FormatException($"Уровень {level}, зона {point.Id}, повтор входа или неверная цель {target}, найдено {destinations.Length}.");
                result=new CheckpointSignals(point,destinations[0].Value);
            }
            return result??throw new FormatException($"Нет входной зоны контрольной точки на уровне {level}.");
        }

        static string Inline(FactoryPlacedObject point)
        {
            if(point.Source.Extra?.Items==null)return null;
            string target=null;
            foreach(var item in point.Source.Extra.Items)
            {
                var script=XElement.Parse(item.Text);
                if(script.Name!="scr")continue;
                var steps=script.Elements("s").ToArray();
                if(!steps.Any(s=>(string)s.Attribute("act")=="check"))continue;
                if(target!=null || steps.Length!=2 || (string)steps[0].Attribute("act")!="check" ||
                    string.IsNullOrWhiteSpace((string)steps[0].Attribute("targ")) ||
                    (string)steps[1].Attribute("act")!="off" || (string)steps[1].Attribute("targ")!="this")
                    throw new FormatException("Неизвестный сценарий входной контрольной точки "+point.Id);
                target=(string)steps[0].Attribute("targ");
            }
            return target;
        }
    }
}
