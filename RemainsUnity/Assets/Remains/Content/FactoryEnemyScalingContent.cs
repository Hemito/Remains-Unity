using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Content
{
    // Prepared separately from append-only RoomContentPublication: legacy wounds and references survive.
    public static class FactoryEnemyScalingContent
    {
        internal static void GrantChampionLoot(ActorState actor)
        {
            // LootGen.lootDrop receives Unit.hero. The roll belongs to the first placement only.
            if(actor.factoryEnemy.rolledChampion<=0)return;
            if(actor.actorType is "zombie7" or "zombie8" or "zombie9")
            {
                double chance=actor.actorType=="zombie7"?.6:actor.actorType=="zombie8"?.8:1;
                if(EquippedArmorProtection.Roll("darkfrag",actor.id,actor.factoryEnemy.seed.ToString(System.Globalization.CultureInfo.InvariantCulture))<chance)
                    actor.inventory.Add(SharedInventory.Create("item:darkfrag",1));
                return;
            }
            if(actor.actorType=="hellhound1")
            {
                actor.inventory.Add(SharedInventory.Create("item:kogt",1));
                return;
            }
            if(ActorTypes.Get(actor.actorType).behavior!=NpcCreatureBehaviours.Robobrain)return;
            // AllData routes upgraded units through the same loot category as their base type.
            string part=CreatureCatalog.Load().Require(actor.actorType).sourceId switch
            {
                "robobrain"=>"item:impgen",
                "protect" or "protect1"=>"item:uscan",
                "gutsy" or "gutsy1"=>"item:tlaser",
                "eqd"=>"item:pcrystal",
                _=>null
            };
            if(part!=null)InventoryStacks.Add(actor,SharedInventory.Create(part,1));
        }
        private static bool Npcs(NpcLayout layout)=>FactoryCreatureAdapter.Generated(layout);
        // A factory without random traps or mines keeps their v1 layout (FactoryHazardAdapter, FactoryMineAdapter).
        private static bool Hazards(HazardLayout layout)=>layout?.patch==layout?.level+":"+FactoryHazardAdapter.PatchDoorRacks || layout?.patch==layout?.level+":"+FactoryHazardAdapter.PatchLinked || layout?.patch==layout?.level+":"+FactoryHazardAdapter.PatchChimes || layout?.patch==layout?.level+":"+FactoryHazardAdapter.Patch || layout?.patch==layout?.level+":"+FactoryHazardAdapter.PatchV1;
        private static bool Mines(MineLayout layout)=>layout?.patch==layout?.level+":"+FactoryMineAdapter.TypedPatch || layout?.patch==layout?.level+":"+FactoryMineAdapter.Patch || layout?.patch==layout?.level+":"+FactoryMineAdapter.PatchV1;
        // Difficulty rules changed after the first placements. Never reroll an admitted variant.
        private static bool SamePlacementVariant(string id,string saved,string generated)
        {
            // Before v49 the authoring catalog lacked these pairs. Keep the actual saved combatant and inventory.
            if((id,saved,generated) is
                (CampaignCaptives.Overseer,"slaver2-smg10","slaver5-smg10") or
                ("raiders:1,1:rwt25aRw4DjQvJRM","slaver5-anti","slaver2-anti") or
                ("raiders:5,0:LkcfBq604FI5FrtY","raider7-hunt","raider4-hunt"))return true;
            if((id,generated) is ("raiders:1,1:UX5SYt9HGI3DHl41","slaver5-hmg") or
                ("raiders:9,1:Zk1250CZ3YUmuwP3","slaver5-minigun"))
                return saved is "slaver5-anti" or "slaver5-brushgun" or "slaver5-sniper" or "slaver5-plar" or
                    "slaver5-lasr" or "slaver5-winchester";
            if(saved=="roller" && generated=="roller2")return true;
            var catalog=CreatureCatalog.Load();
            foreach(var key in new[]{"bloat","ant","scorp"})
                if(catalog.TryObject(key,out var rule) && rule.actorTypes.Contains(saved) && rule.actorTypes.Contains(generated))
                    return true;
            return false;
        }
        public static bool NeedsApply(WorldState world,RoomContentBatch batch)
        {
            if(world==null || batch==null) return false;
            // Even an unchanged version must validate its stored provenance before being skipped.
            return new Plan(world,batch).HasChanges;
        }
        public sealed class Plan
        {
            private readonly string worldId;
            private readonly int seed;
            private readonly List<ActorChange> actors=new();
            private readonly List<HazardChange> hazards=new();
            private readonly List<MineChange> mines=new();
            internal bool HasChanges=>actors.Count+hazards.Count+mines.Count>0;
            private sealed class ActorChange {public string id,type,level;public float before,after;public FactoryEnemyScaleState scale,previousScale;public NpcOrders oldOrders,orders;public ActorState unarmed;public InitialKit initial;}
            private sealed class HazardChange {public string id,type,level;public float before,after;public FactoryEnemyScaleState scale;}
            private sealed class MineChange {public string id,type,level;public FactoryEnemyScaleState scale;}
            // Сравниваем с начальной выдачей после того же объединения стопок, что при установке NPC.
            private sealed class InitialKit
            {
                readonly List<ItemStack> items;
                readonly Dictionary<string,string> aliases=new();
                public InitialKit(ContainerLootTable table,string world,string id)
                {
                    items=table.Generate(world,id);
                    InventoryStacks.Consolidate(items,aliases);
                }
                public bool Unchanged(ActorState actor)=>
                    actor.inventory.Count==items.Count && actor.inventoryAliases.Count==aliases.Count &&
                    aliases.All(pair=>actor.inventoryAliases.TryGetValue(pair.Key,out var id) && id==pair.Value) &&
                    // Сравниваем и дополнительные поля модов. Только при однократной миграции этой расстановки.
                    StateJson.ToJson(actor.inventory)==StateJson.ToJson(items);
            }

            private static void Disarm(ActorState actor,ActorChange change)
            {
                if(!actor.down && change.initial?.Unchanged(actor)==true)
                {
                    actor.inventory.Clear();
                    actor.inventoryAliases.Clear();
                }
                if(change.unarmed!=null){actor.actorType=change.unarmed.actorType;actor.anatomy=change.unarmed.anatomy;}
                actor.equippedWeaponItem=null;actor.weapon=null;actor.weaponSelectionRevision++;
            }

            internal Plan(WorldState world,RoomContentBatch batch)
            {
                worldId=world.worldId;seed=world.seed;
                var actorIndex=world.actors.ToDictionary(a=>a.id,StringComparer.Ordinal);
                var hazardIndex=world.hazards.ToDictionary(a=>a.id,StringComparer.Ordinal);
                var mineIndex=world.mines.ToDictionary(a=>a.id,StringComparer.Ordinal);
                var parent=WorldFactories.ParentLevel(batch.npcs?.level??batch.hazards?.level??batch.mines?.level);
                int? piDifficulty=parent is "pi" or "pi_atk"
                    ? WorldFactories.Find(world,parent)?.PiDifficulty()??throw new InvalidOperationException("Нет расстановки "+parent)
                    : (int?)null;
                Dictionary<string,NpcLootBinding> previousLoot=null;
                if(Npcs(batch.npcs)) foreach(var source in batch.npcs.actors)
                {
                    if(!actorIndex.TryGetValue(source.id,out var actor)) continue; // Removed NPCs stay removed.
                    // The original campaign preview saved these two named actors with an ordinary
                    // sprite and an explicit boss HP multiplier. Keep wounds, gear and looted bodies.
                    bool legacyChief=(source.id,source.actorType,actor.actorType) is
                        (CampaignSearch.Butch,ChiefCombat.Carbine,"slaver3-carbine") or
                        (CampaignKeys.Chief,ChiefCombat.Flamer,"raider8-flamer");
                    // В старых комнатах явное weap="" вызывало случайный выбор в пределах того же tr.
                    bool disarm=actor.actorType!=source.actorType && (source.level,source.actorType) is
                        ("mbase" or "bunker","zebra1-unarmed" or "zebra4-unarmed") or ("minst","zebra3-unarmed") &&
                        CreatureCatalog.Load().Require(actor.actorType).sourceId==CreatureCatalog.Load().Require(source.actorType).sourceId;
                    if(actor.player || actor.level!=source.level || actor.actorType!=source.actorType && !legacyChief && !disarm && !SamePlacementVariant(source.id,actor.actorType,source.actorType))
                        throw new InvalidOperationException($"Масштабирование: конфликт сохранённого NPC {source.id}, сохранён {actor.actorType}/{actor.level}, ожидается {source.actorType}/{source.level}");
                    if(ActorTypes.Get(actor.actorType).behavior==NpcCreatureBehaviours.Structure)continue;
                    float baseHealth=legacyChief || disarm || actor.actorType==source.actorType?source.health:CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth;
                    var initial=disarm?new InitialKit(CreatureCatalog.Load().Require(actor.actorType).spawn.ReadInventory(),worldId,actor.id):null;
                    var orders=EnclavePostState.Orders(world.campaign,source);
                    bool restoreBody=NpcPost.PreplacedBody(source) && (!actor.down || actor.health!=0);
                    // Старые версии создавали живого бойца вместе с оружием и деталями брони.
                    if(restoreBody && !actor.down && actor.inventory.Count>0)
                    {
                        previousLoot??=batch.npcs.loot.ToDictionary(b=>b.actor,StringComparer.Ordinal);
                        if(previousLoot.TryGetValue(actor.id,out var binding))
                            initial=new InitialKit(binding.table,worldId,actor.id);
                    }
                    bool turret=NpcCreatureBehaviours.Fixed(ActorTypes.Get(actor.actorType).behavior);
                    int floor=FactoryEnemyScaling.PlacementFloor(source.id,source.level);
                    int? rank=batch.opponentRanks!=null && batch.opponentRanks.TryGetValue(source.id,out int assigned)
                        ?assigned:batch.fixedRoster?0:(int?)null;
                    // In AllData these two marked types lack param.hero. They keep the room marker,
                    // but Unit.setHero exits before applying any combat or XP modifiers.
                    bool supportsRank=source.actorType is not ("necros" or "ebloat");
                    bool repair=!turret && FactoryEnemyScaling.MisclassifiedUnit(actor.factoryEnemy,seed,source.id,floor,baseHealth);
                    if(actor.factoryEnemy!=null)
                    {
                        if(actor.factoryEnemy.version>=4 && rank.HasValue &&
                            (actor.factoryEnemy.rolledChampion!=rank || actor.factoryEnemy.trialHero!=(supportsRank && rank>0)))
                            throw new InvalidOperationException($"Ранг противника {source.id} расходится с комнатой. Сохранён {actor.factoryEnemy.rolledChampion}, ожидался {rank}.");
                        if(!repair) FactoryEnemyScaling.ValidatePlacement(actor.factoryEnemy,seed,source.id,floor,turret?FactoryEnemyScaling.Turret:FactoryEnemyScaling.Unit,baseHealth,piDifficulty);
                        if(!repair && (!turret || actor.factoryEnemy.version!=1))
                        {
                            if(actor.orders!=orders || disarm || restoreBody)
                            {
                                var updated=actor.factoryEnemy;
                                float health=actor.health;
                                // Раньше hpmult пропускался у снайперов и пленных. Сохраняем раны и бросок уровня.
                                bool sniper=source.level=="pis" && NpcPost.Guard(source) && NpcPost.Sniper(source) && !NpcPost.Guard(actor);
                                if(sniper && Mathf.Approximately(updated.baseHealth*20,baseHealth) ||
                                    disarm && NpcPost.Guard(source) && Mathf.Approximately(updated.baseHealth*.1f,baseHealth))
                                {
                                    updated=FactoryEnemyScaling.Capture(updated);
                                    updated.maxHealth*=baseHealth/updated.baseHealth;
                                    updated.baseHealth=baseHealth;
                                    health=FactoryEnemyScaling.PreserveHealth(actor.health,actor.factoryEnemy.maxHealth,updated.maxHealth);
                                }
                                actors.Add(new ActorChange {id=source.id,type=actor.actorType,level=source.level,before=actor.health,
                                    after=health,scale=updated,previousScale=FactoryEnemyScaling.Capture(actor.factoryEnemy),
                                    oldOrders=actor.orders,orders=orders,unarmed=disarm?source:null,initial=initial});
                            }
                            continue;
                        }
                    }
                    var scale=repair?FactoryEnemyScaling.RepairMisclassifiedUnit(actor.factoryEnemy):actor.factoryEnemy!=null?FactoryEnemyScaling.UpgradeTurret(actor.factoryEnemy):
                        FactoryEnemyScaling.Roll(seed,source.id,floor,turret?FactoryEnemyScaling.Turret:FactoryEnemyScaling.Unit,baseHealth,
                            rank,piDifficulty,supportsRank);
                    float previousMax=actor.factoryEnemy?.maxHealth??(disarm?CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth:baseHealth);
                    if(repair && disarm && NpcPost.Guard(source) && Mathf.Approximately(scale.baseHealth*.1f,baseHealth))
                    {scale.maxHealth*=baseHealth/scale.baseHealth;scale.baseHealth=baseHealth;}
                    actors.Add(new ActorChange {id=source.id,type=actor.actorType,level=source.level,before=actor.health,
                        after=FactoryEnemyScaling.PreserveHealth(actor.health,previousMax,scale.maxHealth),scale=scale,
                        oldOrders=actor.orders,orders=orders,unarmed=disarm?source:null,initial=initial,previousScale=FactoryEnemyScaling.Capture(actor.factoryEnemy)});
                }
                if(Hazards(batch.hazards)) foreach(var source in batch.hazards.hazards)
                {
                    if(!hazardIndex.TryGetValue(source.id,out var hazard)) continue;
                    if(hazard.definition!=source.definition || hazard.level!=source.level)
                        throw new InvalidOperationException("Масштабирование: конфликт сохранённой ловушки "+source.id);
                    var definition=HazardRules.Profile(source);
                    var kind=definition.kind is HazardRules.Charge or HazardRules.Rack or HazardRules.Gun?FactoryEnemyScaling.Charge:FactoryEnemyScaling.Trap;
                    if(hazard.factoryEnemy!=null)
                    {FactoryEnemyScaling.ValidatePlacement(hazard.factoryEnemy,seed,source.id,FactoryEnemyScaling.PlacementFloor(source.id,source.level),kind,definition.health,piDifficulty);continue;}
                    var scale=FactoryEnemyScaling.Roll(seed,source.id,FactoryEnemyScaling.PlacementFloor(source.id,source.level),kind,definition.health,piDifficulty:piDifficulty);
                    hazards.Add(new HazardChange {id=source.id,type=source.definition,level=source.level,before=hazard.health,
                        after=FactoryEnemyScaling.PreserveHealth(hazard.health,definition.health,scale.maxHealth),scale=scale});
                }
                if(Mines(batch.mines)) foreach(var source in batch.mines.mines)
                {
                    if(!mineIndex.TryGetValue(source.id,out var mine)) continue;
                    if(mine.definition!=source.definition || mine.level!=source.level)
                        throw new InvalidOperationException("Масштабирование: конфликт сохранённой мины "+source.id);
                    if(mine.factoryEnemy!=null)
                    {FactoryEnemyScaling.ValidatePlacement(mine.factoryEnemy,seed,source.id,FactoryEnemyScaling.PlacementFloor(source.id,source.level),FactoryEnemyScaling.Mine,0,piDifficulty);continue;}
                    var scale=FactoryEnemyScaling.Roll(seed,source.id,FactoryEnemyScaling.PlacementFloor(source.id,source.level),FactoryEnemyScaling.Mine,0,piDifficulty:piDifficulty);
                    mines.Add(new MineChange {id=source.id,type=source.definition,level=source.level,scale=scale});
                }
            }
            public bool Apply(WorldState world)
            {
                if(world.worldId!=worldId || world.seed!=seed) throw new InvalidOperationException("Изменился мир масштабирования противников.");
                if(actors.Count+hazards.Count+mines.Count==0) return false;
                var actorIndex=world.actors.ToDictionary(a=>a.id,StringComparer.Ordinal);
                var hazardIndex=world.hazards.ToDictionary(a=>a.id,StringComparer.Ordinal);
                var mineIndex=world.mines.ToDictionary(a=>a.id,StringComparer.Ordinal);
                foreach(var change in actors)
                    if(!actorIndex.TryGetValue(change.id,out var actor) || actor.actorType!=change.type || actor.level!=change.level || !FactoryEnemyScaling.Same(actor.factoryEnemy,change.previousScale) || actor.orders!=change.oldOrders || actor.health!=change.before || actor.revision==long.MaxValue)
                        throw new InvalidOperationException("Изменился NPC до публикации масштабирования: "+change.id);
                foreach(var change in hazards)
                    if(!hazardIndex.TryGetValue(change.id,out var hazard) || hazard.definition!=change.type || hazard.level!=change.level || hazard.factoryEnemy!=null || hazard.health!=change.before)
                        throw new InvalidOperationException("Изменилась ловушка до публикации масштабирования: "+change.id);
                foreach(var change in mines)
                    if(!mineIndex.TryGetValue(change.id,out var mine) || mine.definition!=change.type || mine.level!=change.level || mine.factoryEnemy!=null)
                        throw new InvalidOperationException("Изменилась мина до публикации масштабирования: "+change.id);
                if(world.revision==long.MaxValue) throw new InvalidOperationException("Исчерпана ревизия мира при масштабировании противников.");
                foreach(var change in actors)
                {
                    var actor=actorIndex[change.id];
                    bool changedSide=((actor.orders ^ change.orders) & NpcOrders.PlayerFaction)!=0;
                    actor.factoryEnemy=change.scale;actor.orders=change.orders;actor.health=change.after;
                    bool body=NpcPost.PreplacedBody(actor);
                    if(change.unarmed!=null || body)Disarm(actor,change);
                    if(body){actor.down=true;actor.health=0;actor.weaponInventoryVersion=1;}
                    bool resetCombat=changedSide || change.unarmed!=null || body;
                    if(resetCombat)
                    {
                        actor.target=null;
                        actor.perception=new NpcPerceptionMemory();
                    }
                    if(resetCombat && actor.attackBusy)NpcAttackRules.Cancel(actor);
                    else actor.revision++;
                    WorldChanges.Mark(world,actor);
                    if(change.previousScale==null && !body)GrantChampionLoot(actor);
                    if(change.previousScale?.version==2 && change.previousScale.kind==FactoryEnemyScaling.Turret && change.scale.kind==FactoryEnemyScaling.Unit)
                        Debug.LogWarning($"Исправлена ошибочная классификация существа как турели: world={worldId}, id={actor.id}, type={actor.actorType}, version=2→3; причина=пустые сериализованные настройки turret не определяют семейство; уровень, baseline и доля HP сохранены.");
                }
                foreach(var change in hazards)
                {var hazard=hazardIndex[change.id];hazard.factoryEnemy=change.scale;hazard.health=change.after;WorldChanges.Mark(world,hazard);}
                foreach(var change in mines)
                {var mine=mineIndex[change.id];mine.factoryEnemy=change.scale;WorldChanges.Mark(world,mine);}
                world.revision++;
                var rolled=actors.Select(c=>c.scale).Concat(hazards.Select(c=>c.scale)).Concat(mines.Select(c=>c.scale)).Where(s=>s.rolledChampion>0).ToArray();
                if(rolled.Length>0)
                    Debug.LogWarning($"Масштабирование завода: world={worldId}, seed={seed}, version={FactoryEnemyScaling.Version}; ранги комнаты учтены, окраска и полные свойства случайных чемпионов пока не представлены (TD-28); объектов={rolled.Length}; "+
                        string.Join("; ",rolled.Take(5).Select(s=>$"id={s.placement}, floor={s.floor}, level={s.enemyLevel}, hero={s.rolledChampion}")));
                Debug.LogWarning($"Масштабирование завода: world={worldId}, seed={seed}, version={FactoryEnemyScaling.Version}, NPC={actors.Count}, hazards={hazards.Count}, mines={mines.Count}; критический шанс, радиация, запас брони, наблюдательность, навык оружия и урон стенам не представлены, рост этих систем отложен (TD-28). Глобальная сложность=2; подробности docs/design/npc.md.");
                return true;
            }
        }
        public static Plan Prepare(WorldState world,RoomContentBatch batch)=>new(world,batch);
    }
}
