using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Content
{
    public sealed class FactoryContainerAdapter : MonoBehaviour
    {
        public const string Patch="base:factory-generated:physical-v2-loot-v1";
        // physical-v3: physical types added after the first layout (FactoryPropAdapter.LaterAdditions, radioactive barrels).
        // A level without such objects keeps physical-v2-loot-v1: an update step must add something.
        public const string LaterPatch="base:factory-generated:physical-v3-loot-v1";
        public const string TerminalPatch="base:factory-generated:physical-v4-info";
        public static bool LootRecorded(WorldState world,string level)=>
            world.contentPatches.Contains(level+":"+TerminalPatch) || world.contentPatches.Contains(level+":"+Patch) || world.contentPatches.Contains(level+":"+LaterPatch);
        [SerializeField,InspectorName("Каталог контейнеров и исходного лута")] private FactoryLootCatalog catalog;
        internal double Difficulty(string level,int depth)=>FactoryEnemyScaling.Difficulty(level,depth,catalog.baseDifficulty,catalog.depthDifficulty);
        public int Installed {get;private set;}
        private bool installed;
        public void Configure(FactoryLootCatalog value)=>catalog=value;
        public void Install(FactoryLevelRoot root,WorldState world)
        {
            if(installed||catalog==null||root==null||root.Prepared==null||world==null)throw new InvalidOperationException("Контейнеры завода: нужны исходный каталог, подготовленный корень и мир; повторная установка запрещена.");
            catalog.Prepare();
            var types=catalog.definitions.ToDictionary(value=>"remains:obj:"+value.id,StringComparer.Ordinal);
            var savedById=world.containers.ToDictionary(value=>value.id,StringComparer.Ordinal);
            var limits=new Dictionary<string,int>(world.factoryLootLimits,StringComparer.Ordinal);
            var artwork=new Remains.Presentation.InventoryArtwork();
            var additions=new List<string>();var warnings=new List<string>();
            bool recorded=LootRecorded(world,root.Prepared.Level);
            var nodes=new List<GameObject>();
            var terminals=new List<string>();
            bool infoRecorded=world.contentPatches.Contains(root.Prepared.Level+":"+TerminalPatch);
            foreach(var placement in root.Objects.OrderBy(value=>value.Source.Type=="remains:obj:term3").ThenBy(value=>value.Id,StringComparer.Ordinal))
            {
                if(!types.TryGetValue(placement.Source.Type,out var definition))continue;
                bool info=definition.id=="term3";
                if(info && root.Prepared.Trial?.id=="data" && (placement.Source.Params.ContainsKey("allact") || placement.Source.Items.Count>0))continue;
                savedById.TryGetValue(placement.Id,out var saved);
                bool omitted=(info?infoRecorded:recorded) && saved==null;
                var allowed=new HashSet<string>(new[]{"cont","lock","lockch","lockhp","low","mine","minech","locklevel","locktip","minetip","prize"},StringComparer.Ordinal);
                if(definition.id=="safe" && placement.Source.Params.ContainsKey("hack"))
                {
                    allowed.Add("hack");
                    if(placement.Source.Params["hack"] is not ("1" or "0"))
                        Debug.LogWarning($"Сейф {placement.Id}: неизвестное значение hack={placement.Source.Params["hack"]}.",this);
                }
                if(definition.id=="wallsafe" && placement.Source.Params.TryGetValue("allact",out var action) &&
                    action=="open" && placement.Source.Params.ContainsKey("allid"))
                {
                    allowed.Add("allact");allowed.Add("allid");
                    if(!omitted && !root.GetComponent<FactoryDoorAdapter>().SafeDoors.ContainsKey(placement.Id))
                        Debug.LogWarning($"Сейф {placement.Id}: не найдена плита группы {placement.Source.Params["allid"]}.",this);
                }
                if(definition.physical==null||placement.Source.Links.Count>0||placement.Source.Extra!=null||placement.Source.Params.Keys.Any(key=>!allowed.Contains(key)))
                {warnings.Add($"{placement.Id}: type={definition.id}, неподдержанные параметры/связи или физическое определение");continue;}
                // NarrowView deliberately omits all inventories. A recorded level still owns
                // the container art: the live view is bound after entry, possibly elsewhere.
                // Older saves with no such body must not gain a placeholder or fresh loot.
                if(omitted)
                {
                    root.HideObjectArtwork(placement);
                    continue;
                }
                var before=new Dictionary<string,int>(limits,StringComparer.Ordinal);
                ContainerState state;
                try
                {
                    state=saved!=null?StateJson.Copy(saved):FactoryContainerLoot.Generate(catalog,world,placement,definition,root.Prepared.Grid.Layout.Index,limits,artwork,root.Prepared.Level);
                    state.level=root.Prepared.Level;
                }
                catch(NotSupportedException error)
                {limits=before;warnings.Add($"{placement.Id}: type={definition.id}, {error.Message}");continue;}
                var node=new GameObject("Контейнер: "+placement.Id);nodes.Add(node);
                // Object-cell points are gameplay registration; source room art has a one-pixel Y inset.
                node.transform.SetParent(transform,false);node.transform.localPosition=placement.Position+Vector2.up/(float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
                string localId=$"{placement.Room.Cell.X},{placement.Room.Cell.Y}:{placement.Source.Id}";
                var marker=node.AddComponent<RoomContainerPlacement>();marker.Configure(localId,definition.physical);marker.SetSourceState(state);
                if(info)terminals.Add(localId);
                additions.Add(localId);root.HideObjectArtwork(placement);
            }
            var content=root.GetComponent<RoomPhysicalContent>()??throw new InvalidOperationException("Контейнеры завода: сначала подготовьте физические объекты.");
            var later=GetComponent<FactoryPropAdapter>().LaterAdditions;
            if(terminals.Count>0)
            {
                content.Configure(TerminalPatch);
                var first=new ContentExpansionStep {previousPatch=FactoryPropAdapter.FirstPatch,additions=additions.Concat(later).ToArray()};
                if(later.Count==0)content.ConfigureExpansion(Patch,terminals.ToArray(),new[]{first});
                else content.ConfigureExpansion(LaterPatch,terminals.ToArray(),new[]{
                    new ContentExpansionStep {previousPatch=Patch,additions=terminals.Concat(later).ToArray()},first});
            }
            else if(later.Count==0)
            {
                if(additions.Count>0)
                {
                    content.Configure(Patch);
                    content.ConfigureExpansion(FactoryPropAdapter.FirstPatch,additions.ToArray());
                }
            }
            else
            {
                content.Configure(LaterPatch);
                content.ConfigureExpansion(Patch,later.ToArray(),new[]{new ContentExpansionStep {previousPatch=FactoryPropAdapter.FirstPatch,additions=additions.Concat(later).ToArray()}});
            }
            Installed=additions.Count;installed=true;
            foreach(string issue in warnings)Debug.LogWarning($"Контейнер завода пока не подключён: world={world.worldId}, seed={world.seed}, {issue}.",this);
        }
    }
}
