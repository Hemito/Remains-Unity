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
        public const string DepotPatch="base:factory-generated:physical-v5-enclave";
        internal const string RaidersPatch="base:factory-generated:physical-v6-raiders";
        public const string HeavyPatch="base:factory-generated:physical-v8-heavy";
        public static bool LootRecorded(WorldState world,string level)=>
            world.contentPatches.Contains(level+":"+HeavyPatch) ||
            world.contentPatches.Contains(level+":"+CampaignFurniture.Patch) ||
            world.contentPatches.Contains(level+":"+RaidersPatch) || world.contentPatches.Contains(level+":"+DepotPatch) || world.contentPatches.Contains(level+":"+TerminalPatch) || world.contentPatches.Contains(level+":"+Patch) || world.contentPatches.Contains(level+":"+LaterPatch);
        [SerializeField,InspectorName("Каталог контейнеров и исходного лута")] private FactoryLootCatalog catalog;
        internal FactoryLootCatalog Catalog=>catalog;
        internal double Difficulty(PreparedFactory location,int depth)=>location.Difficulty(depth,catalog.baseDifficulty,catalog.depthDifficulty);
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
            bool heavyRecorded=world.contentPatches.Contains(root.Prepared.Level+":"+HeavyPatch);
            bool depotRecorded=heavyRecorded || world.contentPatches.Contains(root.Prepared.Level+":"+DepotPatch);
            var depot=new List<string>();
            bool raiders=root.Prepared.Level==CampaignCaptives.Level;
            bool caseRecorded=raiders && (heavyRecorded || world.contentPatches.Contains(root.Prepared.Level+":"+RaidersPatch));
            string caseId=null;
            bool furnitureRecorded=heavyRecorded || world.contentPatches.Contains(root.Prepared.Level+":"+CampaignFurniture.Patch);
            bool infoRecorded=furnitureRecorded || world.contentPatches.Contains(root.Prepared.Level+":"+TerminalPatch);
            var props=GetComponent<FactoryPropAdapter>();
            var furniture=new List<string>(props.CampaignAdditions);
            foreach(var placement in root.Objects.OrderBy(value=>value.Source.Type=="remains:obj:term3").ThenBy(value=>value.Id,StringComparer.Ordinal))
            {
                if(!types.TryGetValue(placement.Source.Type,out var definition))continue;
                bool info=definition.id=="term3";
                if(info && FactorySecurity.IsHydroponicsTerminal(root,placement))continue;
                if(info && root.Prepared.Trial?.id=="data" && (placement.Source.Params.ContainsKey("allact") || placement.Source.Items.Count>0))continue;
                savedById.TryGetValue(placement.Id,out var saved);
                bool keyed=root.Prepared.Level=="comm" && Array.IndexOf(CampaignKeys.EnclaveBoxes,placement.Id)>=0;
                bool weaponCase=raiders && placement.Id==CampaignKeys.RaidersCase;
                bool support=CampaignFurniture.TransmitterSupport(root.Prepared.Level,placement);
                bool dictionary=CampaignFurniture.DictionaryChest(root.Prepared.Level,placement);
                bool alreadyPlaced=support || dictionary?furnitureRecorded:
                    weaponCase?caseRecorded:keyed?depotRecorded:info?infoRecorded:recorded;
                bool omitted=alreadyPlaced && saved==null;
                var allowed=new HashSet<string>(new[]{"cont","lock","lockch","lockhp","low","mine","minech","locklevel","locktip","minetip","prize"},StringComparer.Ordinal);
                if(support)allowed.Add("transm");
                if(dictionary){allowed.Add("nobase");allowed.Add("sign");}
                // In randomized trial rooms the ambient surface roll supersedes the fixed-room sur attribute.
                if(root.Prepared.Trial!=null && definition.id=="table" &&
                    placement.Source.Params.TryGetValue("sur",out var surface) && surface=="lamp")allowed.Add("sur");
                if(placement.Source.Params.TryGetValue("key",out var safeKey) && CampaignKeys.Safe(placement.Id,safeKey))allowed.Add("key");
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
                // Box.light is a visibility marker, independent of the container's contents.
                if(placement.Source.Params.TryGetValue("light",out var light) && light=="1")allowed.Add("light");
                if(root.Prepared.Trial!=null)
                {
                    if(placement.Source.Params.TryGetValue("noruna",out var blocked) && blocked=="1")allowed.Add("noruna");
                }
                bool tutorial=root.Prepared.Level=="begin";
                bool hints=tutorial && placement.Source.Links.Count>0 && placement.Source.Links.All(link=>
                    link.TryGetValue("act",out string action) && action is "off" or "sign" or "mess" &&
                    (link.TryGetValue("targ",out var target) || link.TryGetValue("val",out target)) &&
                    target.StartsWith("tr",StringComparison.Ordinal));
                bool chargeLesson=tutorial && placement.Source.Id=="UnpMLAc2evPnjjaX";
                if(chargeLesson)allowed.Add("sign");
                bool movingSafe=root.Prepared.Trial?.id==AwaySafe.Trial && placement.Source.Id==AwaySafe.Source && definition.id=="wallsafe";
                if(definition.physical==null || placement.Source.Links.Count>0 && !hints ||
                    placement.Source.Extra!=null && !chargeLesson && !movingSafe || placement.Source.Params.Keys.Any(key=>!allowed.Contains(key)))
                {warnings.Add($"{placement.Id}: type={definition.id}, неподдержанные параметры/связи или физическое определение");continue;}
                if(!omitted && (hints || chargeLesson))
                    Debug.LogWarning($"Обучение {placement.Id}: содержимое доступно, подсказки контейнера пока не исполняются.",this);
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
                    state=saved!=null?StateJson.Copy(saved):FactoryContainerLoot.Generate(catalog,world,placement,definition,root.Prepared.Grid.Layout.Index,limits,artwork,root.Prepared.Level,root.Prepared.PiDifficulty);
                    state.level=root.Prepared.Level;
                    if(movingSafe && saved==null)
                    {
                        if(!FactoryMechanismAdapter.TryMove(placement,(float)placement.Room.Template.Cell,out var delta,out int ticks,out _,out bool automatic) ||
                            delta.x!=0 || delta.y>=0 || automatic)
                            throw new InvalidOperationException("Некорректное движение сейфа "+placement.Id);
                        state.retreat=new AwaySafe{drop=-delta.y,ticks=ticks};
                    }
                }
                catch(NotSupportedException error)
                {limits=before;warnings.Add($"{placement.Id}: type={definition.id}, {error.Message}");continue;}
                var node=new GameObject("Контейнер: "+placement.Id);nodes.Add(node);
                // Object-cell points are gameplay registration; source room art has a one-pixel Y inset.
                node.transform.SetParent(transform,false);node.transform.localPosition=placement.Position+Vector2.up/(float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
                string localId=$"{placement.Room.Cell.X},{placement.Room.Cell.Y}:{placement.Source.Id}";
                var marker=node.AddComponent<RoomContainerPlacement>();marker.Configure(localId,definition.physical);marker.SetSourceState(state);
                placement.Physical=marker;
                if(info)terminals.Add(localId);
                if(keyed)depot.Add(localId);
                if(weaponCase)caseId=localId;
                if(support || dictionary)furniture.Add(localId);
                else additions.Add(localId);
                root.HideObjectArtwork(placement);
            }
            var content=root.GetComponent<RoomPhysicalContent>()??throw new InvalidOperationException("Контейнеры завода: сначала подготовьте физические объекты.");
            var later=props.LaterAdditions;
            if(heavyRecorded)content.Configure(HeavyPatch);
            else if(furnitureRecorded || furniture.Count>0)CampaignFurniture.Configure(content,furniture,terminals,later,additions);
            else if(caseRecorded && caseId==null)content.Configure(RaidersPatch);
            else if(caseId!=null)
            {
                // Older saves already own the terminals, barrels and ordinary containers.
                // Preserve the v4 step even when all terminals were removed in that save.
                content.Configure(RaidersPatch);
                var extra=new[]{caseId};
                var previous=new List<ContentExpansionStep>();
                if(later.Count>0)previous.Add(new ContentExpansionStep {previousPatch=LaterPatch,additions=extra.Concat(terminals).ToArray()});
                previous.Add(new ContentExpansionStep {previousPatch=Patch,additions=extra.Concat(terminals).Concat(later).ToArray()});
                previous.Add(new ContentExpansionStep {previousPatch=FactoryPropAdapter.FirstPatch,additions=additions.Concat(later).ToArray()});
                content.ConfigureExpansion(TerminalPatch,extra,previous.ToArray());
            }
            else if(root.Prepared.Level=="comm")
            {
                if(terminals.Count>0 || !depotRecorded && depot.Count!=CampaignKeys.EnclaveBoxes.Length)
                    throw new InvalidOperationException($"Склад Анклава, ожидалось пять контейнеров. Поставлено {depot.Count}, терминалов данных {terminals.Count}. {string.Join(" | ",warnings)}");
                content.Configure(DepotPatch);
                var first=new ContentExpansionStep {previousPatch=FactoryPropAdapter.FirstPatch,additions=additions.Concat(later).ToArray()};
                if(later.Count==0)content.ConfigureExpansion(Patch,depot.ToArray(),new[]{first});
                else content.ConfigureExpansion(LaterPatch,depot.ToArray(),new[]{
                    new ContentExpansionStep {previousPatch=Patch,additions=depot.Concat(later).ToArray()},first});
            }
            // Keep the predecessor even when the last terminal was destroyed.
            else if(infoRecorded && terminals.Count==0)content.Configure(TerminalPatch);
            else if(terminals.Count>0)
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
                else if(recorded)content.Configure(Patch);
            }
            else
            {
                content.Configure(LaterPatch);
                content.ConfigureExpansion(Patch,later.ToArray(),new[]{new ContentExpansionStep {previousPatch=FactoryPropAdapter.FirstPatch,additions=additions.Concat(later).ToArray()}});
            }
            if(!heavyRecorded && props.HeavyCrates.Count>0)
                content.AppendExpansion(HeavyPatch,props.HeavyCrates.ToArray());
            Installed=nodes.Count;installed=true;
            foreach(string issue in warnings)Debug.LogWarning($"Контейнер завода пока не подключён: world={world.worldId}, seed={world.seed}, {issue}.",this);
        }
    }
}
