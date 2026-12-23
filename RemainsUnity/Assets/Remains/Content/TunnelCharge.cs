using System;
using System.Linq;
using System.Xml.Linq;

namespace Remains.Content
{
    // Связи из rooms_begin. И кнопка, и заряд адресуют объект своей комнаты.
    internal sealed class TunnelCharge
    {
        internal const string Dialogue="begDialExpl";
        internal readonly FactoryPlacedObject Button,Charge,Warning;

        internal TunnelCharge(FactoryLevelRoot root)
        {
            Button=root.Objects.Single(p=>p.Source.Type=="remains:obj:detonator");
            Charge=Target(root,Button,"dam",null,"remains:obj:expl1");
            Warning=Target(root,Charge,"off","die","remains:obj:area");
            var items=Warning.Source.Extra?.Items;
            var script=items?.Count==1?XElement.Parse(items[0].Text):null;
            var commands=script?.Elements().ToArray();
            if(script?.Name!="scr" || commands.Length!=2 || commands[0].Name!="s" ||
                (string)commands[0].Attribute("act")!="dialog" || (string)commands[0].Attribute("val")!=Dialogue ||
                commands[1].Name!="s" || (string)commands[1].Attribute("act")!="off" ||
                (string)commands[1].Attribute("targ")!="this")
                throw new FormatException("Неизвестный сценарий предупреждения о заряде "+Warning.Id);
        }

        static FactoryPlacedObject Target(FactoryLevelRoot root,FactoryPlacedObject sender,string action,string trigger,string type)
        {
            var obj=sender.Source;
            if(obj.Links.Count!=1 || obj.Params.Count!=0 || obj.Items.Count!=0 || obj.Extra!=null)
                throw new FormatException("Неизвестная схема подключения "+sender.Id);
            var link=obj.Links[0];
            link.TryGetValue("eve",out string evt);
            if(evt!=trigger || !link.TryGetValue("act",out string act) || act!=action ||
                !link.TryGetValue("targ",out string target) || link.Count!=(trigger==null?2:3))
                throw new FormatException($"Для {sender.Id} требуется команда {action}, событие {trigger}.");
            return root.Objects.SingleOrDefault(p=>p.Room==sender.Room && p.Source.Id==target && p.Source.Type==type)
                ??throw new FormatException($"У {sender.Id} нет цели {target} типа {type}.");
        }
    }
}
