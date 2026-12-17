using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    public sealed class OrganTreatment
    {
        private static readonly Dictionary<string,OrganTreatment> doses=new();
        private readonly int minimum,single,all,blood;

        private OrganTreatment(string item)
        {
            var xml=XElement.Parse(ExportedContentCatalog.Load().Require(item).rawXml);
            minimum=(int?)xml.Attribute("minmed")??0;
            single=(int?)xml.Attribute("horgan")??0;
            all=(int?)xml.Attribute("horgans")??0;
            blood=(int?)xml.Attribute("hblood")??0;
            if(minimum<0 || single<0 || all<0 || blood<0 || single+all+blood==0)
                throw new InvalidOperationException($"Некорректное лечение органов для {item}.");
        }

        public static bool Supports(string item)=>item is "item:firstaid" or "item:doctor" or "item:surgeon" or "item:bloodpak";
        public static OrganTreatment Get(string item)
        {
            if(item=="heal") item="item:pot1";
            if(!doses.TryGetValue(item,out var dose)) doses.Add(item,dose=new OrganTreatment(item));
            return dose;
        }

        public bool Apply(OrganHealth body,CharacterProgression healer)
            =>(minimum==0 || ProgressionCatalog.Original.SkillRank(healer,"medic")>=minimum) && body.Heal(single,all,blood);
    }
}
