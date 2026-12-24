using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PrisonerChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Безоружные зебры. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            Check(CreatureCatalog.Load().TryObject("zebra",out var rule),"нет таблицы вооружения");
            foreach(int cid in new[]{1,3,4})
                foreach(double chance in new[]{0d,.99999d})
                {
                    var choice=CreatureCatalog.SelectVariant(rule,cid,30,()=>chance,out var reason,null);
                    Check(choice!=null && !choice.EndsWith("-unarmed"),"случайная встреча tr="+cid+" "+reason);
                }
            foreach(string level in new[]{"mbase","bunker","minst"})Room(level);
            RepeatedBunker();
            Debug.Log("PrisonerChecks PASS, база, бункер и Министерство, старые и новые комнаты, повторная загрузка.");
        }

        static void RepeatedBunker()
        {
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            FactoryPreparation.CreateRegion(world,"bunker");
            var catalog=FactoryCatalogAsset.ForLand(WorldFactories.Land("bunker"));
            // Some visits have no cell block. Use the first repeat that actually contains prisoners.
            for(int stage=1;stage<=10;stage++)
            {
                string level=WorldFactories.StageLevel("bunker",stage);
                FactoryPreparation.CreateRegion(world,level);
                var layout=WorldFactories.Require(world,level,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
                int count=layout.Cells.Sum(c=>catalog.Templates[c.Template].Objects.Count(p=>
                    p.Type=="remains:obj:zebra" && p.Params.TryGetValue("weap",out var gun) && gun==""));
                if(count==0)continue;
                LevelTimeMigration.Prepare(world,new[]{level});
                FactoryContentSources.Prepare(world,level);
                try
                {
                    var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,level),level);
                    RoomContentInstaller.Apply(world,batch);
                    Verify(world,level,count);
                    var saved=StateJson.Copy(world);
                    RoomContentInstaller.Apply(saved,batch);
                    Verify(saved,level,count);
                    Debug.Log($"BunkerPrisoners PASS {level} prisoners={count}");
                    return;
                }
                finally {FactoryContentSources.Discard(world,level);}
            }
            throw new InvalidOperationException("В десяти повторных походах отсутствуют камеры с пленниками.");
        }

        static void Room(string level)
        {
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            // With this world ID the old Ministry kit rolls two grenades and one medkit.
            if(level=="minst")world.worldId="00000000000000000000000000000004";
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            FactoryPreparation.CreateRegion(world,level);
            LevelTimeMigration.Prepare(world,new[]{level});
            FactoryContentSources.Prepare(world,level);
            try
            {
                var room=FactoryContentSources.Require(world,level);
                var batch=RoomContentBatch.Read(room,level);
                RoomContentInstaller.Apply(world,batch);
                var actors=Verify(world,level);
                foreach(var actor in actors)
                {
                    var old=actor.actorType switch {"zebra1-unarmed"=>"zebra1-p127mm","zebra3-unarmed"=>"zebra3-lassn",
                        "zebra4-unarmed"=>"zebra4-pshot",_=>throw new InvalidOperationException(actor.id)};
                    actor.actorType=actor.anatomy=old;
                    actor.orders&=~NpcOrders.PlayerFaction;
                    if(level!="minst"){actor.factoryEnemy.baseHealth*=10;actor.factoryEnemy.maxHealth*=10;}
                    actor.down=old=="zebra4-pshot";
                    actor.health=actor.down?0:actor.factoryEnemy.maxHealth*.35f;
                    if(actor.down)continue; // уже обыскан
                    actor.target=actor.attackTarget="guest";actor.attackBusy=true;
                    actor.inventory.AddRange(CreatureCatalog.Load().Require(old).spawn.ReadInventory().Generate(world.worldId,actor.id));
                    // Match NpcContentInstaller before comparing the saved inventory with its original kit.
                    int merged=InventoryStacks.Consolidate(actor.inventory,actor.inventoryAliases);
                    if(level=="minst")
                        Check(merged==1 && actor.inventoryAliases.Count==1 && actor.inventory.Count==4 &&
                            actor.inventory.Single(i=>i.definition=="grenade").count==2,$"две гранаты старого комплекта {actor.id}, объединено {merged}, предметов {actor.inventory.Count}");
                    actor.weaponInventoryVersion=1;
                    Check(WeaponInventory.Select(actor,actor.inventory.Single(i=>i.weaponState!=null).id,out string reason),reason);
                }
                var modified=StateJson.Copy(world);
                var withLoot=modified.Find(actors.First(x=>!x.down).id);
                var extra=SharedInventory.Create("heal",1);
                withLoot.inventory.Add(extra);
                RoomContentInstaller.Apply(modified,batch);
                Check(modified.Find(withLoot.id).inventory.Any(i=>i.id==extra.id),"потеря чужого предмета");
                var saved=StateJson.Copy(world);
                RoomContentInstaller.Apply(saved,batch);
                foreach(var actor in Verify(saved,level))
                    Check(actor.down==(actor.actorType=="zebra4-unarmed") && !actor.attackBusy && actor.attackTarget==null && actor.target==null &&
                        Mathf.Approximately(actor.health,actor.down?0:actor.factoryEnemy.maxHealth*.35f),"состояние "+actor.id);
                var copy=StateJson.Copy(saved);
                RoomContentInstaller.Apply(copy,batch);
                Verify(copy,level);
                Check(!FactoryEnemyScalingContent.NeedsApply(copy,batch),"повторное изменение "+level);
            }
            finally {FactoryContentSources.Discard(world,level);}
        }

        internal static ActorState[] Verify(WorldState world,string level,int? expectedCount=null)
        {
            var markers=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>().Objects
                .Where(p=>p.Source.Type=="remains:obj:zebra" && p.Source.Params.TryGetValue("weap",out var weapon) && weapon=="").ToArray();
            bool prisoner=level!="minst";
            Check(markers.Length==(expectedCount??(prisoner?2:1)),level+" число зебр "+markers.Length);
            return markers.Select(marker=>
            {
                var actor=world.Find(marker.Id);
                string expected="zebra"+marker.Source.Params["tr"]+"-unarmed";
                Check(actor!=null && actor.actorType==expected && actor.anatomy==expected && NpcPost.Guard(actor)==prisoner &&
                    actor.inventory.Count==0 && actor.inventoryAliases.Count==0 && string.IsNullOrEmpty(actor.weapon) && string.IsNullOrEmpty(actor.equippedWeaponItem) &&
                    Mathf.Approximately(actor.factoryEnemy.baseHealth,CreatureCatalog.Load().Require(expected).spawn.InitialHealth*(prisoner?.1f:1f)),
                    $"расстановка {marker.Id} тип {actor?.actorType}, HP {actor?.factoryEnemy?.baseHealth}, сумка {actor?.inventory.Count}, ссылок {actor?.inventoryAliases.Count}");
                return actor;
            }).ToArray();
        }
    }
}
