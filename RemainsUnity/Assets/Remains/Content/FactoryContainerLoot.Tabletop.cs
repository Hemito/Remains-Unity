using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;

namespace Remains.Content
{
    public static partial class FactoryContainerLoot
    {
        const string SurfacePatch=":base:tabletops-v1";

        static bool Table(PropState prop)=>prop.definition is "table2" or "table4" or "longtable";

        // Location.createSur, random locations only. A side room inherits its land's biome.
        static string Appliance(string level)=>WorldFactories.Land(level) switch
        {
            "plant"=>"item:fan", "stable"=>"item:lamp", "mane"=>"item:kofe", _=>null
        };

        internal static bool NeedsTabletops(WorldState world,PhysicalLayout layout)=>
            layout!=null && WorldFactories.IsMainLevel(WorldFactories.ParentLevel(layout.level)) &&
            !world.contentPatches.Contains(layout.level+SurfacePatch) &&
            (layout.props.Any(Table) || Appliance(layout.level)!=null && layout.containers.Any(c=>c.definition=="table"));

        // Called on the detached room copy after the regular layout. Old saves may lack
        // physical tables. Never refill a drawer, restore a removed container or move a saved body.
        internal static void InstallTabletops(WorldState world,PhysicalLayout layout)
        {
            if(!NeedsTabletops(world,layout))return;
            string level=layout.level;
            string appliance=Appliance(level);
            var bodies=world.props.Where(p=>p.level==level && Table(p))
                .Concat(world.containers.Where(c=>c.level==level && c.definition=="table"))
                .ToDictionary(p=>p.id,StringComparer.Ordinal);
            var additions=new PhysicalLayout {level=level,patch=level+SurfacePatch,
                props=layout.props.Where(p=>Table(p) && !bodies.ContainsKey(p.id)).ToArray()};
            foreach(var table in additions.props)bodies.Add(table.id,table);
            if(appliance!=null)
            {
                var drops=new List<ContainerState>();
                foreach(var source in layout.props.Where(Table).Concat(layout.containers.Where(c=>c.definition=="table")))
                {
                    if(!bodies.TryGetValue(source.id,out var table) || table.held ||
                        table.x!=source.x || table.y-table.anchorHeight!=source.y)continue;
                    string key=world.worldId+"|"+world.seed+"|"+table.id+SurfacePatch;
                    if(new Stream(key).Next()>.25)continue;
                    var size=DroppedItemTransfer.Size(appliance);
                    var item=new ItemStack {id="loot:"+Hash(key),definition=appliance,count=1};
                    drops.Add(new ContainerState {id="surface:"+table.id,level=level,definition="loose-item",
                        x=table.x,y=source.y+table.height+.06f,width=size.x,height=size.y,
                        mass=.1f,generation=1,presentationItem=appliance,items=new List<ItemStack> {item}});
                }
                additions.containers=drops.ToArray();
            }
            PhysicalContentInstaller.Apply(world,additions);
        }
    }
}
