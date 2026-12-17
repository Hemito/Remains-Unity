using System;
using System.Collections.Generic;

namespace Remains.Domain
{
    // Keep references only. The current pose, dimensions and held flag are read just before movement.
    public sealed class BodyTopSources
    {
        private readonly Dictionary<string,List<PropState>> levels=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(string level,int slot)> slots=new(StringComparer.Ordinal);
        private string worldId,branchId;
        private int props=-1,containers=-1;

        public void Reconcile(WorldState world,WorldChangeKind kind,IReadOnlyCollection<string> parts)
        {
            if(world==null || worldId!=world.worldId || branchId!=world.branchId ||
                props!=world.props.Count || containers!=world.containers.Count || kind.Any(WorldChangeKind.Identity))
            {Rebuild(world);return;}
            if(!kind.Any(WorldChangeKind.Props|WorldChangeKind.Containers))return;
            if(parts==null){Rebuild(world);return;}
            foreach(string part in parts)
            {
                int n=part.StartsWith("props:",StringComparison.Ordinal)?6:part.StartsWith("containers:",StringComparison.Ordinal)?11:0;
                if(n==0)continue;
                string id=part.Substring(n);
                var body=WorldProps.Find(world,id);
                bool present=slots.TryGetValue(id,out var location);
                if(body==null || present!=body.hasPhysicalBody || present && body.level!=location.level)
                {Rebuild(world);return;}
                if(present)levels[location.level][location.slot]=body;
            }
        }

        private void Rebuild(WorldState world)
        {
            levels.Clear();slots.Clear();
            worldId=world?.worldId;branchId=world?.branchId;
            props=world?.props.Count??-1;containers=world?.containers.Count??-1;
            if(world==null)return;
            foreach(var body in WorldProps.All(world))
            {
                if(!body.hasPhysicalBody)continue;
                if(!levels.TryGetValue(body.level,out var list))levels.Add(body.level,list=new());
                slots.Add(body.id,(body.level,list.Count));
                list.Add(body);
            }
        }

        public void Update(RoomLayout room,string level)
        {
            levels.TryGetValue(level,out var sources);
            BodyTopSurfaces.UpdateLevel(room,sources,level);
        }
    }
}
