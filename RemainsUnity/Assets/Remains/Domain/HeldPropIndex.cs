using System;
using System.Collections.Generic;

namespace Remains.Domain
{
    // Derived references only. The canonical held flag stays on the saved body.
    public sealed class HeldPropIndex
    {
        private readonly Dictionary<string,PropState> held=new(StringComparer.Ordinal);
        private string worldId,branchId;
        private int propCount=-1,containerCount=-1;
        public IReadOnlyCollection<PropState> Bodies=>held.Values;
        public int LastInspected { get; private set; }

        public void Reconcile(WorldState world,WorldChangeKind kind,IReadOnlyCollection<string> parts)
        {
            LastInspected=0;
            if(world==null)
            {
                held.Clear();worldId=branchId=null;propCount=containerCount=-1;
                return;
            }
            bool rebuild=worldId!=world.worldId || branchId!=world.branchId || propCount!=world.props.Count ||
                containerCount!=world.containers.Count || kind.Any(WorldChangeKind.Identity);
            if(!rebuild && !kind.Any(WorldChangeKind.Props|WorldChangeKind.Containers)) return;
            if(rebuild || parts==null)
            {
                held.Clear();
                foreach(var body in WorldProps.All(world))
                {
                    LastInspected++;
                    if(body.held)held.Add(body.id,body);
                }
                worldId=world.worldId;branchId=world.branchId;
                propCount=world.props.Count;containerCount=world.containers.Count;
                return;
            }
            foreach(string part in parts)
            {
                int prefix=part.StartsWith("props:",StringComparison.Ordinal)?6:
                    part.StartsWith("containers:",StringComparison.Ordinal)?11:0;
                if(prefix==0)continue;
                string id=part.Substring(prefix);
                var body=WorldProps.Find(world,id);
                LastInspected++;
                if(body?.held==true)held[id]=body;
                else held.Remove(id);
            }
        }
    }
}
