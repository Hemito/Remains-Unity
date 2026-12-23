using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // One deterministic placement pass over installed boxes. Keep the enemy RNG stream unchanged.
    public sealed partial class FactorySecurity
    {
        internal readonly List<(FactoryPlacedObject placement,FactoryPanel panel)> phoenixSites=new();

        internal void PlacePhoenixes(FactoryLevelRoot root)
        {
            bool random=WorldFactories.TryIndex(level,out _) && grid.Layout.Land=="plant" && root.Prepared.Trial==null;
            var types=CampaignCatalog.Load().phoenixPerches;
            var roomsWithBird=new HashSet<FactoryRoomPlacement>();
            string seed=grid.Layout.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach(var point in root.Objects)
            {
                if(!types.Contains(point.Source.Type))continue;
                bool specified=point.Source.Params.TryGetValue("ph",out var ph) && ph=="1";
                if(!specified && (!random || phoenixSites.Count>=3 || roomsWithBird.Contains(point.Room) ||
                    EquippedArmorProtection.Roll("phoenix",seed,point.Id)>=.02))continue;
                if(point.Physical is not {} support)
                {
                    if(specified)Debug.LogWarning($"Жар-феникс {point.Id}: опора {point.Source.Type} не установлена.",root);
                    continue;
                }
                var shape=support.Definition.CreateDefinition();
                if(shape.width<.8f)continue;
                var feet=(Vector2)support.transform.localPosition+Vector2.up*(shape.height+.02f);
                if(!ActorTerrainMotion.IsClear(root.Prepared.Physics,new MovementHull {width=.76f,height=.76f},feet))continue;
                var panel=FactoryPanel.ForPhoenix(level,point.Id,support is RoomContainerPlacement,feet);
                panels.Add(panel.id,panel);
                phoenixSites.Add((point,panel));
                roomsWithBird.Add(point.Room);
            }
        }
    }
}
