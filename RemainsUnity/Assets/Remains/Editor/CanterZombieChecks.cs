using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CanterZombieChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Гули Кантерлота. "+detail);
        }

        public static void Run(WorldState world)
        {
            int Pick(int biome,int danger,double roll)=>RandomEncounterRules.ZombieVariant(danger,()=>roll,biome);
            Check(Pick(5,19,0)==5 && Pick(5,20,.09999)==9 && Pick(5,20,.1)==5 && Pick(5,19,.999)==8 &&
                Pick(4,8,.999)==6 && Pick(4,7,.999)==4 && Pick(0,20,.999)==4,"Границы выбора разновидности");
            var region=WorldFactories.Find(world,"minst");
            Check(region.zombieBiome==5 && StateJson.Copy(region).zombieBiome==5 && new WorldFactory().zombieBiome==0,
                "Биом Министерства и старое сохранение");
            var root=FactoryContentSources.Require(world,"minst").GetComponent<FactoryLevelRoot>();
            var placed=root.Objects.Where(o=>o.Source.Type=="remains:obj:zombie").ToArray();
            Check(placed.Length>0,"Нет мест появления");
            var types=placed.Select(o=>world.Find(o.Id)?.actorType).ToArray();
            Check(types.All(id=>id is "zombie5" or "zombie6" or "zombie7" or "zombie8" or "zombie9"),
                "Посторонняя разновидность "+string.Join(",",types));
            var catalog=CreatureCatalog.Load();
            ZombieSpitChecks.Run();
            ZombieFlareChecks.Run(catalog);
            ZombieLeapChecks.Run(catalog);
            ZombiePullChecks.Run(catalog);
            ZombieActionChecks.Run(catalog);
            foreach(string id in new[]{"zombie7","zombie8","zombie9"})
            {
                var type=ActorTypes.Get(id);
                Check(type.raider.resurrects,"Исходный res "+id);
                Check(type.DamageMultiplier(DamageTypes.Bullet)==.5f && type.DamageMultiplier(DamageTypes.Pink)==0 &&
                    type.DamageMultiplier(DamageTypes.Acid)==.25f && type.DamageMultiplier(DamageTypes.Bleed)==.5f &&
                    type.DamageMultiplier(DamageTypes.Poison)==0 && type.DamageMultiplier(DamageTypes.Venom)==0,"Защита "+id);
                var spawn=catalog.Require(id).spawn;
                var entry=spawn.ReadInventory().entries.Single(r=>r.definition==(id=="zombie9"?"item:whorn":"item:pinkslime"));
                Check(Math.Abs(entry.probability-(id=="zombie7"?.2f:1f))<.001f,"Предмет "+id);
                var actor=new ActorState{id="champion-"+id,actorType=id,factoryEnemy=new FactoryEnemyScaleState{seed=104}};
                FactoryEnemyScalingContent.GrantChampionLoot(actor);
                Check(actor.inventory.Count==0,"Обычный противник "+id);
                actor.factoryEnemy.rolledChampion=1;
                FactoryEnemyScalingContent.GrantChampionLoot(actor);
                if(id=="zombie9")Check(actor.inventory.Single().definition=="item:darkfrag","Осколок");
            }
            // The seeded level need not contain the rarest variant. Exercise its native spawn as well.
            foreach(string id in new[]{"zombie7","zombie8","zombie9"})
            {
                var placedEnemy=placed.Select(p=>world.Find(p.Id)).FirstOrDefault(actor=>actor.actorType==id);
                ZombieRevivalChecks.Run(placedEnemy??catalog.Require(id).spawn.Create(
                    new TrainingPlacement {id="rise-check",type=id,facing=1,x=5,y=5},"minst"));
            }
            Debug.Log("CanterZombieChecks PASS "+string.Join(", ",types.GroupBy(t=>t).Select(g=>g.Key+" × "+g.Count())));
        }
    }
}
