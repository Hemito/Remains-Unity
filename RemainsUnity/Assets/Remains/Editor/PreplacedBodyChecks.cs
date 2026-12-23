using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PreplacedBodyChecks
    {
        const string Level="pis";
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Погибшие у Стойла Пи. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            FactoryPreparation.CreateRegion(world,Level);
            LevelTimeMigration.Prepare(world,new[]{Level});
            FactoryContentSources.Prepare(world,Level);
            try
            {
                var room=FactoryContentSources.Require(world,Level);
                var batch=RoomContentBatch.Read(room,Level);
                var player=new ActorState {id="visitor",player=true,connected=true,level=Level,health=100,
                    progression=new CharacterProgression {experience=117}};
                world.actors.Add(player);
                var old=StateJson.Copy(world);
                RoomContentInstaller.Apply(world,batch);
                var bodies=Verify(world);
                var target=bodies[0].Copy();
                var healer=target.Copy();
                healer.id="healer";healer.orders=NpcOrders.None;healer.down=false;healer.health=100;
                healer.inventory.Add(SharedInventory.Create("heal",1));
                Check(!HealingRules.Apply(healer,target,false) && target.down && healer.inventory.Count==1,"поднятие тела");
                target.orders=NpcOrders.None;
                Check(HealingRules.CanApply(healer,target,false),"контрольное поднятие обычного бойца недоступно");

                // В предыдущей версии те же объекты получали оружие, патроны и детали брони.
                var legacy=RoomContentBatch.Read(room,Level);
                foreach(var actor in legacy.npcs.actors)actor.orders&=~NpcOrders.PreplacedBody;
                // Две одинаковые стопки гарантируют объединение и появление алиаса даже при неудачном броске брони.
                foreach(var layout in new[]{legacy.npcs,batch.npcs})
                {
                    var table=layout.loot.Single(x=>x.actor==bodies[0].id).table;
                    table.entries=table.entries.Concat(new[]{"a","b"}.Select(id=>new ContainerLootEntry
                        {id="test-"+id,definition="heal",minimum=1,maximum=1})).ToArray();
                }
                RoomContentInstaller.Apply(old,legacy);
                var live=bodies.Select(b=>old.Find(b.id)).ToArray();
                Check(live.All(x=>!x.down && x.health>0 && x.inventory.Count>0),"модель старой комнаты");
                Check(live[0].inventoryAliases.Count>0,"не произошло объединение стопок");
                var edited=StateJson.Copy(old);
                var stash=edited.Find(live[1].id);
                stash.down=true;stash.health=0;stash.inventory.Clear();stash.inventoryAliases.Clear();
                var extra=SharedInventory.Create("heal",1);
                stash.inventory.Add(extra);
                var modified=edited.Find(live[0].id);
                modified.inventory[0].extensions=new System.Collections.Generic.Dictionary<string,Newtonsoft.Json.Linq.JToken>
                    {{"testUpgrade",true}};
                RoomContentInstaller.Apply(edited,batch);
                Check(edited.Find(modified.id).inventory[0].extensions.ContainsKey("testUpgrade"),"потеря поля мода");
                Check(edited.Find(stash.id).inventory.Single().id==extra.id,"потеря предмета в теле");
                live[0].target=live[0].attackTarget=player.id;live[0].attackBusy=true;
                live[1].health=0;live[1].down=true;live[1].inventory.Clear();live[1].inventoryAliases.Clear();
                old.actors.Remove(live[3]);
                var saved=StateJson.Copy(old);
                RoomContentInstaller.Apply(saved,batch);
                var again=StateJson.Copy(saved);
                RoomContentInstaller.Apply(again,batch);
                Check(again.Find(live[3].id)==null && !FactoryEnemyScalingContent.NeedsApply(again,batch),"возврат удалённого NPC");
                foreach(var entry in live.Take(3))Body(again.Find(entry.id));
                Check(again.Find(player.id).progression.experience==117 && player.progression.experience==117,"опыт за установку");
                Debug.Log("PreplacedBodyChecks PASS, четыре тела, без опыта и добычи, аптечка, старая комната и повторная загрузка.");
            }
            finally {FactoryContentSources.Discard(world,Level);}
        }

        static void Body(ActorState actor)
        {
            Check(actor!=null && NpcPost.PreplacedBody(actor) && actor.down && actor.health==0 &&
                actor.target==null && actor.attackTarget==null && !actor.attackBusy && !ActorPresence.Hidden(actor) &&
                actor.inventory.Count==0 && actor.inventoryAliases.Count==0 && actor.weaponInventoryVersion==1 && string.IsNullOrEmpty(actor.weapon) && string.IsNullOrEmpty(actor.equippedWeaponItem),
                $"состояние {actor?.id} HP={actor?.health}, вещей {actor?.inventory.Count}, ссылок {actor?.inventoryAliases.Count}");
        }

        internal static ActorState[] Verify(WorldState world)
        {
            var markers=FactoryContentSources.Require(world,Level).GetComponent<FactoryLevelRoot>().Objects
                .Where(m=>m.Source.Type=="remains:obj:encl" && m.Source.Params.TryGetValue("die",out var value) && value=="1").ToArray();
            Check(markers.Length==4 && world.actors.Count(a=>a.level==Level && NpcPost.PreplacedBody(a))==4,"число тел");
            return markers.Select(marker=>
            {
                var actor=world.Find(marker.Id);
                Body(actor);
                Check(actor.Position==marker.Position && actor.id.StartsWith("pis:6,0:",StringComparison.Ordinal),"место "+actor.id);
                return actor;
            }).ToArray();
        }
    }
}
