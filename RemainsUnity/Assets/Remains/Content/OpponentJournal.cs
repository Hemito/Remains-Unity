using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Domain;

namespace Remains.Content
{
    // One source variant can have several loadouts. Never store translated names in the world.
    internal sealed class OpponentJournal
    {
        private readonly Dictionary<string,string> sources=new(StringComparer.Ordinal);
        private readonly HashSet<string> counted=new(StringComparer.Ordinal);
        private static OpponentJournal original;
        internal static OpponentJournal Original=>original??=new OpponentJournal();

        private OpponentJournal()
        {
            foreach(var entry in CreatureCatalog.Load().Creatures)
                sources.Add(entry.actorType,entry.sourceId);
            foreach(var entry in ExportedContentCatalog.Load().items)
                if(entry.category=="unit" && (string)XElement.Parse(entry.rawXml).Attribute("cat")=="3")
                    counted.Add(entry.sourceId);
        }

        // UnitBloat uses the king's label for its offspring, but skips incStat on those lives.
        // UnitDron(100) clears its name. The ship has a map label, not a unit entry.
        internal string TitleKey(string type)
        {
            if(type==null || !sources.TryGetValue(type,out string id))return null;
            return id switch
            {
                "bloat7" or "bloat8" or "bloat9"=>"unit:bloat10[0]/n[0]",
                "dront"=>null,
                "thunderhead"=>"map:thunder[0]/n[0]",
                _=>$"unit:{id}[0]/n[0]"
            };
        }

        // Called only at the host's accepted alive-to-defeated transition, alongside loot and XP.
        internal void Record(WorldState world,ActorState target)
        {
            if(!TrialProgress.IsDefeatedEnemy(target) || target.actorType==null ||
                !sources.TryGetValue(target.actorType,out string id) || !counted.Contains(id))return;
            // Publish a new collection on defeat so an open journal can reuse the previous rendering.
            var defeats=world.opponentDefeats==null?new Dictionary<string,int>(StringComparer.Ordinal):
                new Dictionary<string,int>(world.opponentDefeats,StringComparer.Ordinal);
            defeats.TryGetValue(id,out int previous);
            defeats[id]=checked(previous+1);
            world.opponentDefeats=defeats;
        }

        internal bool HasEntry(string id)=>counted.Contains(id);
        internal static string DescriptionKey(string id)=>id is "moon" or "turret5"?null:$"unit:{id}[0]/info[0]";
    }
}
