using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    // Only effects that have a consumer. Installed modules belong to the profile instead.
    internal sealed class CarriedItemCatalog
    {
        internal sealed class Effect
        {
            internal string id;
            internal readonly List<(string key,float value,bool scale)> bonuses=new();
            internal string[][] variables;
            public string Describe(string text)=>DescriptionVariables.Format(variables,1,text);
        }

        private readonly Dictionary<string,Effect> byId=new(StringComparer.Ordinal);
        private static CarriedItemCatalog original;
        internal static CarriedItemCatalog Original=>original??=new CarriedItemCatalog(ExportedContentCatalog.Load());
        internal Effect Find(string id)=>id!=null && byId.TryGetValue(id,out var effect)?effect:null;

        private CarriedItemCatalog(ExportedContentCatalog source)
        {
            foreach(var entry in source.items)
            {
                if(entry.category!="item" || entry.sourceId is not ("amul_al" or "blackbook" or "stat_aj" or
                    "stat_fl" or "stat_pp" or "stat_rd" or "stat_rr" or "stat_tw" or "tal_ether" or "tal_moon" or
                    "tal_star" or "tal_sun" or "titansd" or "stethoscope" or "kogit" or "strickle" or
                    "impl_intel" or "impl_skin" or "impl_regen" or "impl_mrech" or "mod_trans")) continue;
                var node=XElement.Parse(entry.rawXml);
                var effect=new Effect{id=entry.key,variables=DescriptionVariables.Read(node)};
                foreach(var sk in node.Elements("sk"))
                {
                    string key=(string)sk.Attribute("id");
                    if(key is "possLockPick" or "bonusHeal")continue;
                    if((string)sk.Attribute("tip")=="res")key="res:"+DamageTypes.FromOriginal((int)sk.Attribute("id"));
                    if(key=="healMult")key="healBonus";
                    float value=(float)(sk.Attribute("v1")??sk.Attribute("vd")??
                        throw new InvalidOperationException($"Нет величины эффекта {key} у {entry.key}."));
                    effect.bonuses.Add((key,value,(string)sk.Attribute("ref")=="mult" || key=="acuteDam"));
                }
                if(effect.bonuses.Count==0)throw new InvalidOperationException("Нет действующих бонусов у "+entry.key);
                byId.Add(entry.key,effect);
                byId.Add(entry.sourceId,effect);
            }
        }
    }
}
