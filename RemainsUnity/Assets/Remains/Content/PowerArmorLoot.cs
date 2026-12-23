using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Content
{
    // LootGen.lootDrop. Append to the placement once, alongside the equipped weapon and any explicit quest items.
    internal static class PowerArmorLoot
    {
        public const string Part="item:power_comp";
        public static void Configure(FactoryLevelRoot root,RoomActorPlacement marker,CreatureEntry creature,string localId,int floor)
        {
            marker.placedItems=Items(root,creature,localId,floor,marker.placedItems);
        }

        public static ContainerLootEntry[] Items(FactoryLevelRoot root,CreatureEntry creature,string localId,int floor,
            ContainerLootEntry[] existing=null)
        {
            string source=creature.sourceId;
            if(source is not ("ranger1" or "ranger2" or "ranger3" or "encl2" or "encl3" or "encl4"))return existing;
            if(root==null)throw new InvalidOperationException("Для добычи силовой брони нужна комната "+localId);
            var loot=root.GetComponent<FactoryContainerAdapter>().Catalog;
            string level=root.Prepared.Level;
            var items=new List<ContainerLootEntry>(existing??Array.Empty<ContainerLootEntry>());
            void Add(string id,string definition,int min,int max,float chance,string after=null)
            {
                items.Add(new ContainerLootEntry {id="armor-"+id,definition=definition,minimum=min,maximum=max,probability=chance,afterFailure=after});
            }
            void Ammo(string id,float chance,string after=null)
            {
                var xml=loot.ItemXml(id);
                int count=(int?)xml.Attribute("kol")??1;
                Add(id,FactoryContainerLoot.RuntimeAmmo(xml,id)??"item:"+id,count,count,chance,after);
            }
            if(source.StartsWith("ranger",StringComparison.Ordinal))
            {
                Add("frag","item:frag",1,3,1);
                Add("scrap","item:scrap",1,3,.5f);
                var random=FactoryRandomEncounters.VariantRandom(root,localId+":ranger-ammo");
                int stage=FactoryContainerLoot.Stage(loot,level);
                double difficulty=FactoryEnemyScaling.Difficulty(level,floor);
                var id=loot.Select("a",Math.Max(1,difficulty/2+random()*2-1),-100,random,stage)
                    ??throw new InvalidOperationException($"Нет боеприпасов рейнджера {level}:{localId}, этап {stage}.");
                Ammo(id,.25f);
            }
            else
            {
                Add("frag","item:frag",1,3,.5f);
                Ammo("batt",.3f);
                Ammo("crystal",.5f,"armor-batt");
            }
            Add("part",Part,1,1,.7f);
            return items.ToArray();
        }
    }
}
