using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    // Run in a separate batch editor. No save repository or live session.
    public static class CraftingLootAudit
    {
        public static void Run()
        {
            Anatomy.Load();
            WeaponCatalog.Load();
            ActorTypes.Load();
            var factory=FactoryCatalogAsset.Load();
            var recipes=CraftingCatalog.Load().Recipes.OrderBy(r=>r.scheme,StringComparer.Ordinal)
                .Select(r=>new {r.scheme,r.output,r.amount,r.needs,r.station,r.rank,r.skill}).ToArray();
            var wanted=new HashSet<string>(recipes.SelectMany(r=>r.needs.Keys).Concat(recipes.Select(r=>r.scheme)));
            var samples=new List<object>();
            var source=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
            var comparison=UnityEngine.Object.Instantiate(source);
            comparison.gameStage=8;
            var types=comparison.definitions.ToDictionary(d=>"remains:obj:"+d.id);
            var art=new Remains.Presentation.InventoryArtwork();
            try
            {
                for(int seed=104;seed<116;seed++)
                {
                    var world=new WorldState {seed=seed,worldId="crafting-audit-"+seed,mechanismVersion=1};
                    try
                    {
                        const string level="factory:0";
                        FactoryPreparation.Create(world,factory,0);
                        FactoryContentSources.Prepare(world,level);
                        var room=FactoryContentSources.Require(world,level);
                        var placements=room.GetComponent<FactoryLevelRoot>().Objects.OrderBy(p=>p.Id,StringComparer.Ordinal).ToArray();
                        var batch=RoomContentBatch.Read(room,level);
                        if(!RoomContentInstaller.Apply(world,batch) || world.containers.Count==0 || world.actors.Count==0)
                            throw new InvalidOperationException("РџСѓСЃС‚РѕР№ Р·Р°РІРѕРґ "+seed);
                        var amounts=new SortedDictionary<string,SortedDictionary<string,int>>(StringComparer.Ordinal);
                        void Record(IEnumerable<ItemStack> items,string origin)
                        {
                            foreach(var item in items)
                            {
                                if(!wanted.Contains(item.definition) && !item.definition.EndsWith("_comp",StringComparison.Ordinal)) continue;
                                var gate=item.requiredLootItem??item.requiredLootPerk;
                                string key=origin+(gate==null?"":"@"+gate);
                                if(!amounts.TryGetValue(item.definition,out var sources))
                                    amounts[item.definition]=sources=new SortedDictionary<string,int>(StringComparer.Ordinal);
                                sources.TryGetValue(key,out int previous);
                                sources[key]=checked(previous+item.count);
                            }
                        }

                        void RecordNpcs()
                        {
                            foreach(var actor in world.actors)
                            {
                                var creature=CreatureCatalog.Load().Creatures.FirstOrDefault(c=>c.actorType==actor.actorType);
                                if(creature!=null && NpcCreatureBehaviours.DropsLootOnDeath(creature.family))
                                    Record(creature.deathLoot.Read().Generate(world.worldId,CreatureDeathLoot.Receipt(actor)),"death/"+actor.actorType);
                                else if(InventorySource.FromBody(actor)!=null) Record(actor.inventory,"npc/"+actor.actorType);
                            }
                        }
                        RecordNpcs();
                        // Preserve identical NPC drops. Only reroll successfully installed boxes.

                        var installed=world.containers.ToDictionary(c=>c.id);
                        var limits=new Dictionary<string,int>(StringComparer.Ordinal);
                        var rejected=new List<string>();
                        var skipped=new SortedDictionary<string,int>(StringComparer.Ordinal);
                        int compared=0;
                        var replay=new WorldState {seed=seed,worldId=world.worldId,mechanismVersion=1};
                        foreach(var placement in placements)
                        {
                            if(!types.TryGetValue(placement.Source.Type,out var type)) continue;
                            if(!installed.ContainsKey(placement.Id))
                            {
                                skipped.TryGetValue(type.id,out int n);
                                skipped[type.id]=n+1;
                                continue;
                            }
                            var before=new Dictionary<string,int>(limits,StringComparer.Ordinal);
                            try
                            {
                                var box=FactoryContainerLoot.Generate(comparison,replay,placement,type,0,limits,art);
                                Record(box.items,"box/"+(box.lootCategory??type.id));
                                compared++;
                            }
                            catch(NotSupportedException e)
                            {
                                limits=before;
                                rejected.Add(placement.Id+" "+e.Message);
                            }
                        }
                        var stage8=amounts;
                        amounts=new SortedDictionary<string,SortedDictionary<string,int>>(StringComparer.Ordinal);
                        foreach(var box in world.containers) Record(box.items,"box/"+(box.lootCategory??box.definition));
                        RecordNpcs();
                        samples.Add(new {seed,boxes=world.containers.Count,npcs=world.actors.Count,amounts,stage8,compared,rejected,skipped});
                        Debug.Log($"РђСѓРґРёС‚ РґРѕР±С‹С‡Рё {seed}, РєРѕРЅС‚РµР№РЅРµСЂРѕРІ {world.containers.Count}, NPC {world.actors.Count}");
                    }
                    finally {FactoryContentSources.Clear();}
                }
            }
            finally {UnityEngine.Object.DestroyImmediate(comparison);}
            var directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference"));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,"crafting-samples.json"),JsonConvert.SerializeObject(new {
                stage=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot").gameStage,recipes,samples}));
            Debug.Log("CraftingLootAudit PASS");
        }
    }
}
