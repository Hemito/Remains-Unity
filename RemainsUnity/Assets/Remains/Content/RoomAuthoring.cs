using System;
using System.Linq;
using Remains.Domain;
using Remains.Serialization;
using Remains.Diagnostics;
using UnityEngine;

namespace Remains.Content
{
    public sealed class RoomAuthoring : MonoBehaviour
    {
        [SerializeField,InspectorName("Границы, оформление и настройки комнаты")] private RoomLayout settings;
        [SerializeField,HideInInspector] private bool authoredArtwork;
        [SerializeField,HideInInspector] private RoomWallBlock[] partitionProbeBlocks=Array.Empty<RoomWallBlock>();
        [NonSerialized] private RoomLayout preparedLayout;
        [NonSerialized] private bool preparedBedsInstalled;
        [NonSerialized] private TravelPoint[] travelPoints;
        [NonSerialized] private string travelLevel;

        // A newly prepared factory owns a new source, even if its level ID was used in another world.
        [NonSerialized] private TravelPoint[] campaignHub;
        public TravelPoint[] TravelPoints(string level,WorldState world=null)
        {
            if(travelPoints==null || travelLevel!=level)
            {
                travelPoints=RoomTravelPointAuthoring.ReadAll(this,level);
                travelLevel=level;
            }
            if(level=="hub" && world?.campaign!=null && TryGetComponent<HubTemplateLevel>(out var hub))
                return campaignHub??=travelPoints.Concat(CampPassages.Hub(hub)).ToArray();
            return travelPoints;
        }

        // Only explicit diagnostics use the partition. Never mutate the shared prefab or its settings.
        public static bool PartitionProbeEnabled {get;set;}
        private RoomLayout AuthoredLayout()
        {
            if(settings==null)throw new InvalidOperationException($"Комната {name}: отсутствуют настройки.");
            if(!PartitionProbeEnabled || partitionProbeBlocks.Length==0)return settings;
            var diagnostic=StateJson.Copy(settings);
            diagnostic.wallBlocks=diagnostic.wallBlocks.Concat(partitionProbeBlocks).ToArray();
            return diagnostic;
        }
        public bool HasAuthoredArtwork=>authoredArtwork;
        public RoomWallBlock[] ReadWallBlocks(out int contentVersion)
        {
            var layout = preparedLayout ?? AuthoredLayout();
            RoomWallBlock.ValidateLayout(layout);
            contentVersion = layout.wallBlockContentVersion;
            return layout.wallBlocks;
        }
        public void ConfigurePrepared(RoomLayout source)
        {
            if(source?.platforms==null || source.ladders==null || source.platforms.Length==0 || source.left>=source.right)
                throw new ArgumentException("Подготовленная геометрия уровня отсутствует или неверна.");
            RoomWallBlock.ValidateLayout(source);
            travelPoints=null;
            preparedLayout=source.ForContentInstallation();
            preparedBedsInstalled=false;
        }
        // A generated level: geometry its content adapters place after the prepared layout (FactorySpikeAdapter).
        public void ConfigurePreparedSpikes(RoomSpike[] spikes)
        {
            if(preparedLayout==null) throw new InvalidOperationException($"Комната {name}: шипы добавляются только к подготовленной геометрии.");
            preparedLayout.spikes=spikes??throw new ArgumentNullException(nameof(spikes));
        }
        // Its beds, as the spikes (FactoryRestAdapter).
        public void ConfigurePreparedBeds(RoomRest[] beds)
        {
            if(preparedLayout==null) throw new InvalidOperationException($"Комната {name}: кровати добавляются только к подготовленной геометрии.");
            if(preparedBedsInstalled) throw new InvalidOperationException($"Комната {name}: повторная установка кроватей запрещена.");
            preparedLayout.beds=beds??throw new ArgumentNullException(nameof(beds));
            preparedBedsInstalled=true;
        }
        public void UseAuthoredArtwork() {authoredArtwork=true;settings.artwork=null;}
        public void Configure(RoomLayout source)
        {
            travelPoints=null;
            preparedLayout=null;
            settings=StateJson.FromJson<RoomLayout>(StateJson.ToJson(source));
            settings.platforms=null;settings.ladders=null;
            if(authoredArtwork) settings.artwork=null;
        }
        public RoomLayout CreateLayout(bool includeArtwork=true,bool campaign=false)
        {
            if(preparedLayout!=null)
            {
                var layout=StateJson.Copy(preparedLayout);
                if(TryGetComponent<FactoryMechanismAdapter>(out var mechanisms))
                {
                    layout.lifts=mechanisms.CreateLifts();
                    layout.portals=mechanisms.CreatePortals();
                    mechanisms.AddFixedPlatforms(layout);
                }
                if(TryGetComponent<FactoryLevelRoot>(out var factory))
                {
                    layout.terrain=factory.Prepared.Physics.terrain;
                    layout.water=factory.Prepared.Physics.water;
                    layout.wakeAfterDefeat=factory.Prepared.Physics.wakeAfterDefeat;
                    layout.alicornArena=factory.Prepared.Physics.alicornArena;
                    layout.ultraArenas=factory.Prepared.Physics.ultraArenas;
                    layout.stationaryWhenCalm=factory.Prepared.Physics.stationaryWhenCalm;
                    layout.observationOffsets=factory.Prepared.Physics.observationOffsets;
                    layout.ignoresBroadcast=factory.Prepared.Physics.ignoresBroadcast;
                    layout.wallPatrol=factory.Prepared.Physics.wallPatrol;
                    layout.concealedSight=factory.Prepared.Physics.concealedSight;
                    layout.radiationAt=factory.Prepared.Physics.radiationAt;
                    layout.waterDamageAt=factory.Prepared.Physics.waterDamageAt;
                    layout.sightAt=factory.Prepared.Physics.sightAt;
                    layout.pinkClouds=factory.Prepared.Physics.pinkClouds;
                    layout.templateOptionAt=factory.Prepared.Physics.templateOptionAt;
                    layout.templateBounds=factory.Prepared.Physics.templateBounds;
                    string Vendor(FactoryPlacedObject o)=>CampaignCast.VendorAt(o,factory.Prepared.Level);
                    layout.stations=factory.Objects.Where(o=>CraftingStation.Supports(o.Source.Type) || Vendor(o)!=null).Select(o=>
                    {
                        float cell=(float)factory.Prepared.Grid.Level.Cell;
                        if(Vendor(o) is {} vendor)return new CraftingStation{id=o.Id,level=factory.Prepared.Level,kind=vendor,
                            x=o.Position.x,y=o.Position.y,width=2*cell,height=2*cell};
                        var shape=factory.Catalog.Definitions.Require(o.Source.Type,o.Id);
                        return new CraftingStation {id=o.Id,level=factory.Prepared.Level,kind=o.Source.Type.Substring(12),
                            x=o.Position.x,y=o.Position.y,width=shape.ObjectSize*cell,height=shape.ObjectWidth*cell};
                    }).ToArray();
                }
                return layout;
            }
            string context=TransitionTiming.Enabled?name:null;
            using var timing=TransitionTiming.Measure("room.layout",context);
            if(settings==null) throw new InvalidOperationException($"Комната {name}: отсутствуют настройки.");
            RoomLayout result;
            using(TransitionTiming.Measure("room.layout-settings",context))
                result=StateJson.Copy(AuthoredLayout());
            // Rendering properties (including GPU-dependent material values) do not define simulation compatibility.
            if(!includeArtwork) result.artwork=null;
            else if(authoredArtwork)
                using(TransitionTiming.Measure("room.layout-artwork",context))
                    result.artwork=GetComponentsInChildren<RoomArtworkAuthoring>(true).Where(item=>Included(item)).Select(item=>item.Read(this)).ToArray();
            using(TransitionTiming.Measure("room.layout-surfaces",context))
                result.platforms=GetComponentsInChildren<RoomSurfaceAuthoring>(true).Where(item=>Included(item)).Select(item=>item.Read(this)).ToArray();
            using(TransitionTiming.Measure("room.layout-ladders",context))
                result.ladders=GetComponentsInChildren<RoomLadderAuthoring>(true).Where(item=>Included(item)).Select(item=>item.Read(this)).ToArray();
            using(TransitionTiming.Measure("room.layout-spikes",context))
                result.spikes=GetComponentsInChildren<RoomSpikeAuthoring>(true).Where(item=>Included(item)).Select(item=>item.Read(this)).ToArray();
            result.beds=GetComponentsInChildren<RoomRestAuthoring>(true).Where(item=>Included(item)).Select(item=>item.Read(this)).ToArray();
            if(result.platforms.Length==0 || result.left>=result.right) throw new InvalidOperationException($"Комната {name}: некорректные границы или нет поверхностей.");
            if(TryGetComponent<HubTemplateLevel>(out var hub)) result.stations=hub.ReadStations("hub",campaign);
            RoomWallBlock.ValidateLayout(result);
            return result;
        }
        public bool Included(Behaviour component)
        {
            if(!component.enabled) return false;
            for(var parent=component.transform;parent!=transform;parent=parent.parent)
                if(!parent.gameObject.activeSelf) return false;
            return true;
        }
        public static RoomAuthoring Load(string level)
        {
            return Load(level,null);
        }
        public static RoomAuthoring Load(string level,WorldState world)
        {
            if(FactoryContentSources.IsGenerated(world,level)) return FactoryContentSources.Require(world,level);
            RoomCatalogAsset catalog;
            using(TransitionTiming.Measure("room.resolve-catalog",level)) catalog=RoomCatalogAsset.Load();
            using(TransitionTiming.Measure("room.resolve-entry",level)) return catalog.Resolve(WorldRooms.Definition(world,level));
        }
        public static Rect ReadRect(Transform part,Transform root)
        {
            var matrix=root.worldToLocalMatrix*part.localToWorldMatrix;
            var origin=matrix.MultiplyPoint3x4(Vector3.zero);var x=matrix.MultiplyVector(Vector3.right);var y=matrix.MultiplyVector(Vector3.up);
            if(!float.IsFinite(origin.x) || !float.IsFinite(origin.y) || !float.IsFinite(x.x) || !float.IsFinite(y.y) ||
                x.x<=0 || y.y<=0 || Mathf.Abs(x.y)+Mathf.Abs(x.z)+Mathf.Abs(y.x)+Mathf.Abs(y.z)+Mathf.Abs(origin.z)>.00001f)
                throw new InvalidOperationException($"Геометрия {part.name}: нужны положительный масштаб, Z=0 и оси без поворота.");
            return new Rect(origin.x,origin.y,x.x,y.y);
        }
    }
}
