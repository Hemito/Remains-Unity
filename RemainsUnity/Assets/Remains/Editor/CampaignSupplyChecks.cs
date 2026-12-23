using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignSupplyChecks
    {
        const string Fat="item:molefat",Book="item:lbook",Volume="item:book_cm";

        // Both orders have already been accepted. Skip walking and aiming, but use
        // installed enemies, rolled shelf contents and the normal grant journal.
        internal static WorldState Gather(WorldState world,ActorState first,ActorState second)
        {
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            var origin=first.Position;
            var inventory=new SharedInventory(world);
            var bodies=new HashSet<string>();
            var taken=new HashSet<(string id,string key)>();
            var damage=new DamageReceiver(new PrototypeDamageRule());
            int books=0,volumes=0;
            for(int index=0;index<6 && (books<50 || volumes<5);index++)
            {
                string level=WorldFactories.Level(index);
                if(index>0)FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),index,first.progression.Level);
                LevelTimeMigration.Prepare(world,new[]{level});
                try
                {
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    if(index==0)
                    {
                        RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                        foreach(var target in world.actors.Where(a=>a.level==level && a.actorType=="molerat").Take(28).ToArray())
                        {
                            var recipient=bodies.Count<9?first:second;
                            CampaignOrderSources.ClaimBody(world,inventory,damage,recipient,target,Fat);
                            bodies.Add(target.id);
                        }
                    }
                    else PhysicalContentInstaller.Apply(world,RoomPhysicalContent.Read(room,level));
                    var libraries=room.GetComponent<FactoryLevelRoot>().Objects
                        .Where(o=>o.Room.Template.Options.TryGetValue("items",out var kind) && kind=="bibl")
                        .Select(o=>o.Id).ToHashSet(StringComparer.Ordinal);
                    foreach(var box in world.containers.Where(b=>b.level==level && b.lootCategory=="book").ToArray())
                    {
                        if(box.items.Any(i=>i.definition==Volume) && !libraries.Contains(box.id))
                            throw new InvalidOperationException("Том вне библиотеки "+box.id);
                        foreach(var item in box.items.Where(i=>i.requiredLootPerk==null && i.definition is Book or Volume).ToArray())
                        {
                            if(item.definition==Book && books==50 || item.definition==Volume && volumes==5)continue;
                            var recipient=item.definition==Volume && volumes>=2?second:first;
                            if(!taken.Add((box.id,item.definition)))throw new InvalidOperationException("Повторная выдача книги "+box.id);
                            CampaignCacheChecks.Claim(world,recipient,inventory,box,item.definition,taken.Count);
                            if(item.definition==Book)books++;
                            else volumes++;
                        }
                    }
                    Debug.Log($"CampaignSupplies {level}, собрано книг {books}, томов {volumes}, обыскано кротокрысов {bodies.Count}.");
                }
                finally{FactoryContentSources.Discard(world,level);}
            }
            first.level=second.level="hub";
            first.Position=second.Position=origin;
            var saved=StateJson.Copy(world);
            var a=saved.Find(first.id);
            var b=saved.Find(second.id);
            var boxes=saved.containers.ToDictionary(c=>c.id,StringComparer.Ordinal);
            if(bodies.Count!=28 || taken.Count!=55 || saved.pendingGrants.Count!=0 ||
                bodies.Any(id=>saved.Find(id) is not {down:true} target || InventoryJournal.Count(target,Fat)!=0) ||
                taken.Any(pair=>!boxes.TryGetValue(pair.id,out var box) || box.items.Any(i=>i.definition==pair.key)) ||
                InventoryJournal.Count(a,Fat)!=9 || InventoryJournal.Count(b,Fat)!=19 ||
                InventoryJournal.Count(a,Book)!=50 || InventoryJournal.Count(a,Volume)!=2 || InventoryJournal.Count(b,Volume)!=3)
                throw new InvalidOperationException($"Добыча после загрузки, кротокрысов {bodies.Count}, книг {books}, томов {volumes}.");
            return saved;
        }
    }
}
