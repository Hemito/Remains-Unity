using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Remains.Content;

namespace Remains.Editor
{
    internal static class ItemLocalizationContext
    {
        // A composed label can depend on two independently translated names.
        internal static SortedDictionary<string,string[]> Export(ISet<string> rows)
        {
            const string original=GameLocalization.OriginalTable+"/",items=GameLocalization.ItemsTable+"/";
            var labels=new SortedDictionary<string,string[]>(StringComparer.Ordinal);
            string Source(string id)=>original+id+"[0]/n[0]";
            void Link(string id,string[] parts)
            {
                string key=items+id+"/name";
                if(!rows.Contains(key))throw new InvalidDataException("Нет подписи предмета "+key);
                labels.Add(key,parts);
            }
            foreach(var entry in ExportedContentCatalog.Load().items)
            {
                // Explosives and equippable spells share names with the weapon groups.
                if(entry.category!="item" || entry.ItemType is "e" or "spell")continue;
                string id=entry.sourceId;
                var parts=OriginalItemTextAuthoring.ItemTitle(id,XElement.Parse(entry.rawXml),rows.Contains(Source(entry.key)));
                for(int i=0;i<parts.Length;i+=2)
                {
                    parts[i]=Source(parts[i]);
                    if(!rows.Contains(parts[i]))throw new InvalidDataException($"Нет части названия {entry.key}, {parts[i]}");
                }
                Link(entry.key,parts);
                // The short IDs are the laser pistol and two separately worded ammunition stacks.
                if(id is not ("energy" or "p10" or "batt"))Link(id,parts);
            }
            const string armor=items+"armor.";
            foreach(string key in rows)
                if(key.StartsWith(armor,StringComparison.Ordinal) && key.EndsWith("/name",StringComparison.Ordinal))
                    Link(key.Substring(items.Length,key.Length-items.Length-5),
                        new[]{Source("armor:"+key.Substring(armor.Length,key.Length-armor.Length-5))});
            return labels;
        }
    }
}
