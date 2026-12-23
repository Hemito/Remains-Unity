using System.Collections.Generic;
using System.Linq;
using Remains.Domain;

namespace Remains.Content
{
    // Location creates the box before rolling for a transmitter on its surface.
    // The marker never replaces the supporting object or its normal loot.
    internal static class CampaignFurniture
    {
        internal const string Patch="base:factory-generated:physical-v7-campaign";

        internal static bool TransmitterSupport(string level,FactoryPlacedObject placement)=>
            WorldFactories.BaseRegion(WorldFactories.ParentLevel(level))=="canter" &&
            placement.Source.Params.TryGetValue("transm",out var value) && value=="1";

        internal static bool DictionaryChest(string level,FactoryPlacedObject placement)
        {
            var obj=placement.Source;
            var options=obj.Params;
            return WorldFactories.ParentLevel(level)=="pi" && obj.Type=="remains:obj:chest" &&
                options.TryGetValue("cont",out var loot) && loot=="speclp" &&
                options.TryGetValue("nobase",out var home) && home=="1" &&
                options.TryGetValue("sign",out var sign) && sign=="1";
        }

        // v4 is the last common step. v5 and v6 only occur at the Enclave depot
        // and in Falls Springs. Every earlier step includes all later additions.
        internal static void Configure(RoomPhysicalContent content,List<string> extra,List<string> terminals,
            IReadOnlyList<string> later,List<string> containers)
        {
            content.Configure(Patch);
            if(extra.Count==0)return;
            var fromLater=extra.Concat(terminals).ToArray();
            content.ConfigureExpansion(FactoryContainerAdapter.TerminalPatch,extra.ToArray(),new[]{
                new ContentExpansionStep {previousPatch=FactoryContainerAdapter.LaterPatch,additions=fromLater},
                new ContentExpansionStep {previousPatch=FactoryContainerAdapter.Patch,additions=fromLater.Concat(later).ToArray()},
                new ContentExpansionStep {previousPatch=FactoryPropAdapter.FirstPatch,additions=extra.Concat(containers).Concat(later).ToArray()}
            });
        }
    }
}
