using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignPaletteChecks
    {
        static void CheckStages(FactoryLootCatalog loot)
        {
            // GameData 1.04, grouped by the source stage. Include all distinct land aliases.
            string[][] lands={
                new[]{"covert","src","pi","grave"},
                new[]{"begin",CampRooms.Bar,CampRooms.Storeroom},
                new[]{"surf","nio"},
                new[]{"factory:0","factory:57","raiders"},
                new[]{"sewer"},
                new[]{"stable"},
                new[]{"core","garages"},
                new[]{"mane"},
                new[]{"mtn","way"},
                new[]{"canter","minst"},
                new[]{"mbase","bunker","workshop","hql"},
                new[]{"post","encl","comm"},
                new[]{"art","pi_atk","pis","thunder"}
            };
            for(int stage=0;stage<lands.Length;stage++)
            foreach(string land in lands[stage])
            {
                void Verify(string level)
                {
                    int actual=FactoryContainerLoot.Stage(loot,level);
                    if(actual!=stage)throw new InvalidOperationException($"Этап добычи {level}, получен {actual}, ожидался {stage}.");
                }
                Verify(land);
                Verify(land+":back:1");
                if(!WorldFactories.HasStages(land) && land!="bunker")continue;
                string next=WorldFactories.StageLevel(land,2);
                Verify(next);
                Verify(next+":trial:0,1");
                Verify(next+":exit:0,1");
            }
        }

        // Real containers and serialized stacks. Opening locks and walking between them are outside this check.
        internal static Dictionary<string,ItemStack> Collect(out ActorState collector)
        {
            var loot=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
            CheckStages(loot);
            var catalog=CampaignCatalog.Load();
            var needed=new[]{"collectPaintsA","collectPaintsB","collectPaintsC"}
                .SelectMany(id=>catalog.quests[id].steps).Where(s=>s.collect!=null)
                .Select(CampaignOrders.Definition).ToHashSet(StringComparer.Ordinal);
            if(needed.Count!=19)throw new InvalidOperationException("Ожидалось 19 заказанных красок.");
            var paints=new Dictionary<string,ItemStack>(StringComparer.Ordinal);
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            world.worldId="30900000000000000000000000000104";
            PropImpactCatalog.Load();
            TabletopChecks.VerifyArt();
            var player=collector=new ActorState{id="mechanic",owner="mechanic",player=true,connected=true,health=100,
                weaponInventoryVersion=1,progression=new CharacterProgression()};
            void CollectLevel(string level,int stage)
            {
                if(WorldFactories.IsRegion(level))FactoryPreparation.CreateRegion(world,level);
                try
                {
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    var layout=RoomPhysicalContent.Read(room,level);
                    TabletopChecks.Collect(world,layout,player,stage switch {3=>"item:fan",5=>"item:lamp",7=>"item:kofe",
                        _=>throw new InvalidOperationException("Неожиданный этап "+stage)});
                    var boxes=layout.containers;
                    int count=0;
                    foreach(var box in boxes)
                    {
                        if(box.lootCategory is not ("instr" or "instr2"))continue;
                        foreach(var item in box.items)
                        {
                            if(!needed.Contains(item.definition) || item.requiredLootPerk!=null)continue;
                            int min=(int)loot.ItemXml(item.definition.Substring("item:".Length)).Attribute("stage");
                            if(min>stage || item.count!=1)
                                throw new InvalidOperationException($"Краска {item.definition} в {box.id}, этап {stage}, нужно {min}, количество {item.count}.");
                            count++;
                            paints.TryAdd(item.definition,StateJson.Copy(item));
                        }
                    }
                    Debug.Log($"CampaignPalette {level} этап {stage}, банок {count}, получено цветов {paints.Count}/19.");
                }
                finally{FactoryContentSources.Discard(world,level);}
            }
            CollectLevel("factory:0",3);
            CollectLevel("stable",5);
            CollectLevel("stable:stage:1",5);
            for(int index=2;index<16 && InventoryJournal.Count(player,"item:lamp")<10;index++)
                CollectLevel(WorldFactories.StageLevel("stable",index),5);
            for(int index=0;index<16 && (paints.Count<needed.Count || InventoryJournal.Count(player,"item:kofe")<10);index++)
                CollectLevel(WorldFactories.StageLevel("mane",index),7);
            if(paints.Count!=needed.Count)
                throw new InvalidOperationException("В контейнерах не найдены краски "+string.Join(", ",needed.Except(paints.Keys)));
            Debug.Log($"CampaignPalette PASS seed={world.seed} world={world.worldId}, регионов {world.factories.Count}, красок {paints.Count}.");
            return paints;
        }
    }
}
