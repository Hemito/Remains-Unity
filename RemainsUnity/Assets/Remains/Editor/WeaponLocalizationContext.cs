using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Remains.Content;

namespace Remains.Editor
{
    // Keep distinct models apart even when their Russian display names match.
    internal static class WeaponLocalizationContext
    {
        internal static SortedDictionary<string,object[]> Export(ISet<string> rows)
        {
            const string original=GameLocalization.OriginalTable+"/",items=GameLocalization.ItemsTable+"/";
            var groups=new SortedDictionary<string,object[]>(StringComparer.Ordinal);
            foreach(var entry in ExportedContentCatalog.Load().items.Where(e=>e.category=="weapon"))
            {
                string id=entry.sourceId;
                if(!rows.Contains(items+entry.key+"/name"))continue; // attack without a translated item
                var parameters=XElement.Parse(entry.rawXml);
                string kind=OriginalItemTextAuthoring.WeaponTextKind(parameters);
                string source=original+kind+":"+id;
                var records=new List<object>();
                var copies=new List<object>();
                void Link(string definition,string suffix="")
                {
                    string key=items+definition+"/name";
                    if(!rows.Contains(key))throw new InvalidDataException("Нет названия варианта "+key);
                    copies.Add(new {key,suffix});
                }
                void Record(string path)
                {
                    string key=path+"[0]/n[0]",info=path+"[0]/info[0]";
                    if(!rows.Contains(key))throw new InvalidDataException("Нет исходного названия "+key);
                    records.Add(new {key,info=rows.Contains(info)?info:null,copies=copies.ToArray()});
                }
                Link(entry.key);
                // The short grenade label has its own wording. The actor shout is a third, unrelated entry.
                if(id!="grenade")Link(id);
                if(OriginalWeaponIds.HandMade(id,0) is {} alias && alias!=id)Link(alias);
                if(kind=="item" || ((string)parameters.Attribute("tip")=="4" && rows.Contains(items+"item:"+id+"/name")))Link("item:"+id);
                if(rows.Contains(items+entry.key+":grade:0/name"))Link(entry.key+":grade:0");
                bool upgraded=rows.Contains(items+entry.key+":grade:1/name");
                string variant=source+"%5E1";
                bool named=upgraded && rows.Contains(variant+"[0]/n[0]");
                if(upgraded && !named)Link(entry.key+":grade:1",OriginalItemTextAuthoring.GradeSuffix);
                Record(source);
                if(named)
                {
                    copies=new List<object>();
                    Link(entry.key+":grade:1");
                    Record(variant);
                }
                groups.Add(id,records.ToArray());
            }
            return groups;
        }
    }
}
