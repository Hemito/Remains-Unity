using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Persistence
{
    [Serializable]
    public sealed class WorldSummary
    {
        public bool campaign;
        public string snapshot;
        public string worldId;
        public string branchId;
        public int historyVersion;
        public long sequence;
        public long revision;
        public List<WorldAncestor> ancestors;
        public static WorldSummary From(RecoverySnapshot copy)
            =>copy.Summary();
        internal static WorldSummary Capture(WorldState world)
            =>Copy(new WorldSummary {worldId=world.worldId,branchId=world.branchId,campaign=world.campaign!=null,
                historyVersion=world.historyVersion,sequence=world.checkpointSequence,revision=world.revision,ancestors=world.ancestors});
        internal static WorldSummary Copy(WorldSummary source,string snapshot=null)
        {
            var result=new WorldSummary {snapshot=snapshot??source.snapshot,worldId=source.worldId,branchId=source.branchId,campaign=source.campaign,
                historyVersion=source.historyVersion,sequence=source.sequence,revision=source.revision};
            result.ancestors=source.ancestors?.ConvertAll(ancestor=>new WorldAncestor {branchId=ancestor.branchId,sequence=ancestor.sequence,
                extensions=ancestor.extensions==null?null:new Dictionary<string,Newtonsoft.Json.Linq.JToken>()});
            if(source.ancestors!=null) for(int i=0;i<source.ancestors.Count;i++)
                if(source.ancestors[i].extensions!=null) foreach(var field in source.ancestors[i].extensions)
                    result.ancestors[i].extensions.Add(field.Key,field.Value?.DeepClone());
            return result;
        }
        public WorldState Lineage() => new WorldState {worldId=worldId,branchId=branchId,
            historyVersion=historyVersion,checkpointSequence=sequence,revision=revision,ancestors=ancestors};
        public WorldRelation CompareTo(WorldSummary other) => WorldHistory.Compare(Lineage(),snapshot,other.Lineage(),other.snapshot);
    }
}
