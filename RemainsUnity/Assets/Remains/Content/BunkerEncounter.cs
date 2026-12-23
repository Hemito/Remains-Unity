using System;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal static class BunkerEncounter
    {
        const string Entry="remains:mbase:vkhod1",Vault="remains:mbase:konets1";
        public const string Notice="termTextBunker";
        public static bool Guard(FactoryPlacedObject p)=>p.Room.Template.Template==Vault && p.Source.Type=="remains:obj:sentinel";
        public static bool Field(FactoryPlacedObject p)=>p.Source.Type=="remains:obj:enclpole" &&
            p.Source.Params.TryGetValue("allid",out string group) && (p.Room.Template.Template,group) is (Entry,"air1") or (Vault,"1");

        public static bool Closes(FactoryPlacedObject p)=>p.Room.Template.Template==Entry && p.Source.Type=="remains:obj:area"
            && p.Source.Params.TryGetValue("allid",out string group) && group=="air1";
        static string[] Targets(FactoryLevelRoot root,FactoryPlacedObject sender,string group,int count)
        {
            var fields=root.Objects.Where(p=>p.Room==sender.Room && Field(p) && p.Source.Params["allid"]==group).ToArray();
            if(fields.Length!=count || fields.Any(p=>p.Source.Params["inter"]!="0"))
                throw new FormatException($"Устройство {sender.Id}, группа {group}. Найдено полей {fields.Length}, ожидалось {count}.");
            return fields.Select(p=>p.Id).ToArray();
        }

        public static FactoryPanel Terminal(FactoryLevelRoot root,FactoryPlacedObject p,float cell)
        {
            if(p.Room.Template.Template!=Entry)return null;
            var area=new Rect(p.Position.x-cell*.5f,p.Position.y,cell,cell);
            var data=p.Source.Params;
            if(data.TryGetValue("cons",out string item) && "item:"+item==HubTrade.PulseBomb &&
                data["allact"]=="open" && data["allid"]=="air1" && root.Objects.Any(o=>o.Room==p.Room && Closes(o) && o.Source.Params["allact"]=="close"))
                return FactoryPanel.ForPulse(p.Id,root.Prepared.Level,area,CampaignInteraction.Duration(p),Targets(root,p,data["allid"],3));
            if(p.Source.Links.SingleOrDefault() is {} link && link["act"]=="dialog" && link["val"]==Notice)
                return FactoryPanel.ForConversation(p.Id,root.Prepared.Level,area,Notice);
            throw new FormatException("Неизвестный терминал на входе в бункер "+p.Id);
        }

        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            var guard=root.Objects.Single(Guard);
            var link=guard.Source.Links.Single();
            if(link["act"]!="allact" || link["val"]!="open" || link["n"]!="1" || guard.Source.Params["hero"]!="1")
                throw new FormatException("Повреждена команда стража бункера "+guard.Id);
            if(world.Find(guard.Id) is {} actor)controls.BindDefeatOpen(actor,Targets(root,guard,link["n"],1));
        }
    }
}
