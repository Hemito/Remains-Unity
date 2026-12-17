using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Remains.Domain;

namespace Remains.Content
{
    public static partial class FactoryContainerLoot
    {
        private const string MetalPatch=":base:detector-loot-v1";
        public const string Detector="item:mod_metal";

        public static bool NeedsMetal(WorldState world,PhysicalLayout layout)=>
            layout!=null && WorldFactories.IsMainLevel(WorldFactories.ParentLevel(layout.level)) &&
            !world.contentPatches.Contains(layout.level+MetalPatch) &&
            layout.containers.Any(c=>c.lootGenerationVersion==Version);

        // Roll once per source room, using a separate stream from its regular contents.
        public static bool InstallMetal(WorldState world,PhysicalLayout layout)
        {
            if(!NeedsMetal(world,layout)) return false;
            string level=layout.level;
            WorldFactories.TryIndex(WorldFactories.ParentLevel(level),out int index);
            var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot") ??
                throw new InvalidOperationException("Нет каталога для металлодетектора "+level);
            catalog.Prepare();
            var art=new Remains.Presentation.InventoryArtwork();
            var groups=world.containers.Where(c=>c.level==level && c.lootGenerationVersion==Version)
                .OrderBy(c=>c.id,StringComparer.Ordinal).GroupBy(c=>c.id.Substring(0,c.id.LastIndexOf(':')));
            var additions=new List<(ContainerState box,ItemStack item)>();
            foreach(var group in groups)
            {
                var roll=new Stream(world.worldId+"|"+world.seed+"|"+group.Key+MetalPatch);
                if(roll.Next()>=.5) continue;
                var box=group.ElementAt((int)(roll.Next()*group.Count()));
                if(box.extensions==null || !box.extensions.TryGetValue("sourceLocationDifficulty",out var token))
                {
                    UnityEngine.Debug.LogWarning($"Нет сложности комнаты для металлодетектора, пропуск: {box.id}, мир {world.worldId}.");
                    continue;
                }
                double difficulty=(double)token;
                var staged=new ContainerState {id=box.id,level=level,lootCategory="metal"};
                var emit=CreateEmitter(catalog,world,staged,index,new Dictionary<string,int>(),art,roll.Next,difficulty,new JObject());
                var request=roll.Next()<.5
                    ?new FactoryLootRequest("item","money",(int)(5+roll.Next()*30*(difficulty*.15+1)))
                    :new FactoryLootRequest("a",null,-1);
                if(!emit(request,0,Detector)) continue;
                var item=staged.items.Single();
                item.id="loot:"+Hash(world.worldId+"|"+group.Key+MetalPatch);
                item.requiredLootPerk=null;
                item.requiredLootItem=Detector;
                additions.Add((box,item));
            }
            foreach(var entry in additions)
            {
                entry.box.items.Add(entry.item);
                WorldChanges.Mark(world,entry.box);
            }
            world.contentPatches.Add(level+MetalPatch);
            world.revision++;
            return true;
        }
    }
}
