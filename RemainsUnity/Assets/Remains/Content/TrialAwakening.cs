using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Remains.Content
{
    internal static class TrialAwakening
    {
        public static IReadOnlyDictionary<string,string> Read(FactoryLevelRoot root)
        {
            var sleepers=root.Objects.Where(o=>o.Source.Type=="remains:obj:zombie" &&
                o.Source.Params.TryGetValue("dig",out var mode) && mode=="3").ToDictionary(o=>o.Source.Id);
            if(sleepers.Count==0)return null;
            var gates=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var source in root.Objects)
            {
                if(source.Source.Extra?.Items==null)continue;
                foreach(var xml in source.Source.Extra.Items)
                {
                    var script=XElement.Parse(xml.Text);
                    if(script.Name!="scr" || (string)script.Attribute("eve")!="die")continue;
                    foreach(var step in script.Elements("s").Where(s=>(string)s.Attribute("act")=="up"))
                    {
                        string id=(string)step.Attribute("targ");
                        if(id==null || !sleepers.TryGetValue(id,out var target) || target==source ||
                            !root.Prepared.Trial.targets.Any(t=>t.kind=="unit" && t.id==source.Source.Id) ||
                            !gates.TryAdd(target.Id,source.Id))
                            throw new FormatException($"Испытание {root.Prepared.Level}: неверное пробуждение {source.Id} → {id}.");
                    }
                }
            }
            foreach(var sleeper in sleepers.Values)
                if(!gates.ContainsKey(sleeper.Id))
                    throw new FormatException($"Испытание {root.Prepared.Level}: нет команды пробуждения для {sleeper.Id}.");
            return gates;
        }
    }
}
