using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Remains.Content
{
    // Only reviewed ordinary physical types, with no extra source behavior or inventory.
    public sealed class FactoryPropAdapter : MonoBehaviour
    {
        public const string FirstPatch="base:factory-generated:physical-v1";
        [SerializeField,InspectorName("Поддержанные физические объекты")] private PropAsset[] definitions=Array.Empty<PropAsset>();
        // Types added after the first generated layout: a world saved before receives only their objects (additive update,
        // finished by FactoryContainerAdapter, which writes the level's physical version).
        [SerializeField,InspectorName("Добавлены после первой версии (physical-v3)")] private PropAsset[] laterDefinitions=Array.Empty<PropAsset>();
        private bool installed;
        public int Installed {get;private set;}
        public IReadOnlyList<string> LaterAdditions {get;private set;}=Array.Empty<string>();
        internal IReadOnlyList<string> CampaignAdditions {get;private set;}=Array.Empty<string>();
        internal IReadOnlyList<string> HeavyCrates {get;private set;}=Array.Empty<string>();
        public void Configure(PropAsset[] assets,PropAsset[] later)
        {definitions=(PropAsset[])assets.Clone();laterDefinitions=(PropAsset[])later.Clone();}
        public void Install(FactoryLevelRoot root)
        {
            if(installed || root==null || root.Prepared==null || root.transform!=transform || root.Rooms.childCount!=root.Prepared.Grid.Rooms.Count)
                throw new InvalidOperationException("Адаптер физических объектов: нужен подготовленный корень; повторная установка запрещена.");
            var types=new Dictionary<string,PropAsset>(StringComparer.Ordinal);
            foreach(var asset in definitions.Concat(laterDefinitions))
            {
                if(asset==null || asset.Prefab==null) throw new InvalidOperationException("Адаптер физических объектов: нет определения или его префаба.");
                var data=asset.CreateDefinition();PropCatalog.Validate(data);
                if(!types.TryAdd("remains:obj:"+data.id,asset)) throw new InvalidOperationException("Повтор определения физического объекта: "+data.id);
            }
            if(types.Count==0 || GetComponent<RoomPhysicalContent>()!=null)
                throw new InvalidOperationException("Адаптер физических объектов: пустой каталог или повтор расстановки.");
            var accepted=new List<(FactoryPlacedObject source,PropAsset asset,bool support)>();
            var skipped=new List<string>();
            foreach(var placement in root.Objects)
            {
                if(!types.TryGetValue(placement.Source.Type,out var asset))continue;
                var obj=placement.Source;
                bool cover=root.Prepared.Trial!=null && obj.Type=="remains:obj:box" && obj.Params.Count==2 &&
                    obj.Params.TryGetValue("pokr",out var front) && front=="1" && obj.Params.TryGetValue("inter",out var action) && action=="0";
                bool support=obj.Params.Count==1 && CampaignFurniture.TransmitterSupport(root.Prepared.Level,placement);
                if(obj.Params.Count!=0 && !cover && !support || obj.Items.Count!=0 || obj.Links.Count!=0 || obj.Extra!=null)
                {skipped.Add($"{placement.Id} ({obj.Type}, {placement.Room.Template.Template}, code={obj.Code})");continue;}
                accepted.Add((placement,asset,support));
            }
            var created=new List<GameObject>();var laterIds=new List<string>();var supports=new List<string>();var heavy=new List<string>();
            try
            {
                foreach(var entry in accepted)
                {
                    var node=new GameObject("Физический объект: "+entry.source.Id);created.Add(node);
                    node.transform.SetParent(transform,false);node.transform.localPosition=entry.source.Position;
                    string localId=$"{entry.source.Room.Cell.X},{entry.source.Room.Cell.Y}:{entry.source.Source.Id}";
                    var marker=node.AddComponent<RoomPropPlacement>();
                    marker.Configure(localId,entry.asset);
                    entry.source.Physical=marker;
                    if(entry.source.Source.Type=="remains:obj:mcrate5")heavy.Add(localId);
                    else if(entry.support)supports.Add(localId);
                    else if(Array.IndexOf(laterDefinitions,entry.asset)>=0)laterIds.Add(localId);
                }
                GeneratedRoomComponent.Add<RoomPhysicalContent>(gameObject).Configure(FirstPatch);
                Installed=accepted.Count;LaterAdditions=laterIds.ToArray();CampaignAdditions=supports.ToArray();HeavyCrates=heavy.ToArray();installed=true;
            }
            catch
            {
                foreach(var node in created) {if(Application.isPlaying) Destroy(node);else DestroyImmediate(node);}
                throw;
            }
            foreach(var entry in accepted) root.HideObjectArtwork(entry.source);
            if(skipped.Count>0) Debug.LogWarning($"Завод {root.Prepared.Level}: параметры, содержимое или связи физических объектов ещё не поддержаны; пропущено {skipped.Count}. ID: {string.Join("; ",skipped)}",this);
        }
    }
}
