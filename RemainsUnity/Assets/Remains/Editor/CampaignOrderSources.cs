using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignOrderSources
    {
        const string Journal="item:col2",Part="item:motiv";

        // Independent source world. Transfers use the real authored inventories. The
        // test bypasses traversal and supplies lethal bullet contacts before searching.
        public static void Run()
        {
            CosmeticCatalog.Load();Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            ArmorProtectionCatalog.Load();PropImpactCatalog.Load();PropCatalog.Load();
            ContainerLootChecks.Run();
            Collect(true);
            Collect(false);
        }

        internal static ItemStack[] Collect(bool journals)
        {
            string key=journals?Journal:Part;
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            world.worldId="31100000000000000000000000000104";
            MechanismPersistence.Prepare(world,()=>{});
            var actor=new ActorState{id="order-source",owner="order-source",level="hub",connected=true,
                actorType="pony",health=100,player=true,weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(actor);
            var inventory=new SharedInventory(world);
            var levels=journals?new[]{"nio","nio:back:1"}:new[]{"workshop","art"};
            try
            {
                foreach(string level in levels)
                {
                    if(WorldFactories.IsRegion(level))FactoryPreparation.CreateRegion(world,level);
                    LevelTimeMigration.Prepare(world,new[]{level});
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    var batch=RoomContentBatch.Read(room,level);
                    RoomContentInstaller.Apply(world,batch);
                    if(journals)ReadCaches(world,level,actor,inventory);
                    else
                    {
                        CheckEarlierSave(world,batch.npcs);
                        Salvage(world,level,actor,inventory);
                    }
                }
                var loaded=StateJson.Copy(world);
                foreach(string level in levels)
                {
                    var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
                    RoomContentInstaller.Apply(loaded,batch);
                    if(loaded.containers.Any(c=>c.level==level && c.items.Any(i=>i.definition==key)) ||
                        loaded.actors.Any(a=>a.level==level && !a.player && InventoryJournal.Count(a,key)!=0))
                        throw new InvalidOperationException("Возврат сданной добычи "+level+" "+key);
                }
                var stacks=loaded.Find(actor.id).inventory.Where(i=>i.definition==key).ToArray();
                int count=stacks.Sum(i=>i.count);
                if(count!=(journals?12:10))throw new InvalidOperationException($"Заказ {key}, собрано {count}.");
                Debug.Log($"CampaignOrderSources PASS {key} {count}, карты {string.Join(", ",levels)}, повторная загрузка.");
                return stacks;
            }
            finally{foreach(string level in levels)FactoryContentSources.Discard(world,level);}
        }

        // rooms_nio.xml, six original codes on each layer.
        static void ReadCaches(WorldState world,string level,ActorState player,SharedInventory inventory)
        {
            string[] codes=level=="nio"?
                new[]{"JVWzwMLegPpxqJzX","ywskoVBWatn7fV78","ofN1O6wZjP3O1UKm","WzzpGjDsbG1PLef0","k7jeqzuWbtnDg36f","JGIWYaw4FGkxFajJ"}:
                new[]{"CpIh2oiD40moHP7B","CSn0mUVEvSowcgvZ","ilae6llDEiqrGFJS","mCIqzre8IQuH5tKg","RtKDFWMbFquTJ9G6","dbXbrUXUjl9NP55D"};
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            foreach(string code in codes)
            {
                var placement=root.Objects.SingleOrDefault(o=>o.Source.Code==code);
                var box=world.containers.SingleOrDefault(b=>b.level==level && b.id==placement?.Id);
                if(box==null)throw new InvalidOperationException($"Нет тайника {level} {code}.");
                CampaignCacheChecks.Claim(world,player,inventory,box,Journal,InventoryJournal.Count(player,Journal));
            }
        }

        static bool Sentinel(ActorState actor)=>actor.actorType?.StartsWith("sentinel-",StringComparison.Ordinal)==true;

        static void Salvage(WorldState world,string level,ActorState player,SharedInventory inventory)
        {
            var bots=world.actors.Where(a=>a.level==level && Sentinel(a)).ToArray();
            if(bots.Length!=5)throw new InvalidOperationException($"Стражи {level}, найдено {bots.Length}/5.");
            var damage=new DamageReceiver(new PrototypeDamageRule());
            foreach(var bot in bots)ClaimBody(world,inventory,damage,player,bot,Part);
        }

        internal static void ClaimBody(WorldState world,SharedInventory inventory,DamageReceiver damage,
            ActorState player,ActorState target,string definition)
        {
            var part=target.inventory.SingleOrDefault(i=>i.definition==definition);
            if(part==null || part.count!=1 || target.down || target.health<=0)
                throw new InvalidOperationException($"Добыча {target.id}, тип {target.actorType}, {definition} {part?.count}.");
            string body=InventorySource.BodyId(target.id);
            player.level=target.level;player.Position=target.Position;
            if(inventory.PrepareClaim("live:"+target.id,body,part.id,player,out _))
                throw new InvalidOperationException("Обыск живого противника "+target.id);
            if(!damage.ApplyContact(target,"test-shot:"+target.id,DamageTypes.Bullet,target.health*10+1000) ||
                !target.down || target.health!=0 || target.damageSequence==0)
                throw new InvalidOperationException("Смертельное попадание по цели "+target.id);
            if(!inventory.PrepareClaim("salvage:"+target.id,body,part.id,player,out string reason))
                throw new InvalidOperationException("Обыск тела "+target.id+" "+reason);
            inventory.CommitGrant(world.pendingGrants.Single());
            if(inventory.PrepareClaim("duplicate:"+target.id,body,part.id,player,out _))
                throw new InvalidOperationException("Повторная выдача с тела "+target.id);
        }

        static void CheckEarlierSave(WorldState source,NpcLayout layout)
        {
            var old=StateJson.Copy(layout);
            foreach(var binding in old.loot)
                binding.table.entries=binding.table.entries.Where(e=>e.definition!=Part).ToArray();
            var world=new WorldState {worldId=source.worldId,seed=source.seed};
            NpcContentInstaller.Apply(world,old);
            var initial=CreatureLootUpgrade.Prepare(world,old);
            if(initial==null || !initial.Apply(world))throw new InvalidOperationException("Предыдущая версия добычи "+layout.level);
            var bots=world.actors.Where(Sentinel).ToArray();
            if(bots.Length!=5)throw new InvalidOperationException($"Стражи старой карты {layout.level}, найдено {bots.Length}/5.");
            bots[0].down=true;bots[0].health=0;
            bots[1].inventory.Clear();
            world.actors.Remove(bots[2]);
            var before=bots.Select(a=>StateJson.ToJson(a.inventory)).ToArray();
            var plan=CreatureLootUpgrade.Prepare(world,layout);
            if(plan==null || !plan.Apply(world) || plan.Apply(world) || world.Find(bots[2].id)!=null)
                throw new InvalidOperationException("Обновление Стражей "+layout.level);
            for(int index=0;index<bots.Length;index++)
            {
                var bot=bots[index];
                if(InventoryJournal.Count(bot,Part)!=(index>=3?1:0) ||
                    StateJson.ToJson(bot.inventory.Where(i=>i.definition!=Part).ToList())!=before[index])
                    throw new InvalidOperationException("Изменены прежние предметы или потерян мотиватор "+bot.id);
            }
        }
    }
}
