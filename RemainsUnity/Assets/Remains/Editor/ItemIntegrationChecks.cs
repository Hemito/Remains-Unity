using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ItemIntegrationChecks
    {
        private static void Require(bool ok,string id)
        {
            if(!ok)throw new InvalidOperationException("Проверка предметов не пройдена: "+id);
        }

        public static void Run()
        {
            var actor=new ActorState{id="item-check",player=true,connected=true,level="hub",progression=new CharacterProgression()};
            PlayerStarterInventory.Give(actor);
            var tool=actor.inventory.Single(i=>i.definition=="item:screwdriver");
            Require(LockSkillRules.HasTool(actor,LockSkillRules.Mechanical),"стартовая отвёртка");
            actor.inventoryReservations[tool.id]=1;
            Require(!LockSkillRules.HasTool(actor,LockSkillRules.Mechanical) &&
                LockSkillRules.HasTool(actor,LockSkillRules.Electronic),"резерв инструмента");
            var item=actor.inventory.Single(i=>i.definition=="pistol");
            Require(WeaponInventory.Select(actor,item.id,out _),"выбор экземпляра");
            var definition=WeaponCatalog.Get(item.definition);
            var stack=InventoryStacks.Add(actor,SharedInventory.Create("item:p10_1",5));
            int initial=WeaponAmmunition.Reserve(actor,definition)+item.weaponState.rounds;
            Require(AmmoVariants.Select(actor,stack) && item.weaponState.rounds==0 &&
                !AmmoVariants.Select(actor,stack) && WeaponAmmunition.Reserve(actor,definition)==5,"смена варианта");
            Require(WeaponAmmunition.CompleteReload(actor,definition) && item.weaponState.rounds==5 &&
                WeaponAmmunition.Reserve(actor,definition)==0 && StateJson.Copy(item).weaponState.variant=="item:p10_1","сохранение варианта");
            Require(AmmoVariants.Select(actor,actor.inventory.First(i=>i.definition==definition.ammo)) &&
                WeaponAmmunition.Reserve(actor,definition)==initial && InventoryJournal.Count(actor,"item:p10_1")==5,"возврат остатка");
            Require(!ProgressionCatalog.IsPerkEffectPending("econom") && !ProgressionCatalog.IsPerkEffectPending("empathy"),"граница торговли и спутников");
            Require(AmmoVariants.Find("item:p127_1").retained>0 && AmmoVariants.Find("item:p127_2").retained==0 &&
                AmmoVariants.Find("item:gren40_9").type==DamageTypes.Emp,"особые свойства");
            var variants=DebugItems.Build().Where(i=>AmmoVariants.Find(i.id)!=null).ToArray();
            Require(variants.Length==26 && variants.All(i=>i.category==DebugItems.Ammo && AmmoVariants.Selectable(i.id)),"26 вариантов");
            foreach(string id in new[]{"gasgr","impgr","exc4"})Require(WeaponCatalog.IsGrenade("item:"+id),id);
            foreach(string id in new[]{"impmine","plamine","x37","zebmine"})Require(MineRules.PlacedWeapon("item:"+id)==id,id);
            var mine=new MineState{author="other",level=actor.level,id="test",definition="x37",side=MineRules.PlayerSide};
            Require(!MineRules.RemoteTrigger(mine,actor),"чужая установка");
            mine.author=actor.id;
            Require(MineRules.RemoteTrigger(mine,actor) && !MineRules.RemoteTrigger(mine,actor),"повтор активации");
            string[] ranged={"a_expl","aglau","bel","cflamer","glau","glau1","incin","mlau","gatl","gatp","minigun"};
            string[] melee={"autoaxe","bsaw","ripper","elsword","kosa","lsword","mspear","a_melee"};
            var models=WeaponCatalog.All.Where(d=>d.id.StartsWith("weapon:",StringComparison.Ordinal)).ToArray();
            Require(models.Count(d=>ranged.Contains(OriginalWeaponIds.SourceId(d.id)) && d.projectileSpeed>0)==18,"18 дальних вариантов");
            Require(models.Count(d=>melee.Contains(OriginalWeaponIds.SourceId(d.id)) && d.meleeMotion!=null)==12,"12 ближних вариантов");
            foreach(var model in models.Where(w=>!string.IsNullOrEmpty(w.impactBlast)))
                Require(WeaponCatalog.IsExplosive(model.impactBlast),model.id);
            var arc=WeaponCatalog.Get(OriginalWeaponIds.Runtime("glau",0));
            var path=new LinearProjectilePath(Vector2.zero,Vector2.right,arc.projectileSpeed,arc.range,gravity:arc.flightGravity);
            path.Advance(.1f,(_,_)=>null);
            Require(path.Position.y<0 && path.Position==new LinearProjectilePath(Vector2.zero,Vector2.right,arc.projectileSpeed,arc.range,
                path.Traveled,gravity:arc.flightGravity).Position,"восстановление траектории");
            var hub=RoomLayout.Load("hub");
            var station=hub.stations.First(s=>AutoDoc.Available(s,null));
            var world=new WorldState();world.actors.Add(actor);
            actor.Position=new Vector2(station.x,station.y);actor.health=80;
            InventoryStacks.Add(actor,SharedInventory.Create(AutoDoc.Gel,3));
            Require(!AutoDoc.TryCommit(world,actor,hub.stations.First(HubTrade.Available),hub,"adoc:hp","wrong"),"чужая станция");
            Require(AutoDoc.TryCommit(world,actor,station,hub,"adoc:hp","check") &&
                actor.health==86 && AutoDoc.Stock(actor)==0,"частичное лечение");
            InventoryStacks.Add(actor,SharedInventory.Create(AutoDoc.Gel,3));
            Require(!AutoDoc.TryCommit(world,actor,station,hub,"adoc:hp","check") && AutoDoc.Stock(actor)==3,"повтор лечения");
            Debug.Log("Проверка новых предметов пройдена. Варианты, обмен, траектория, замки и АвтоДок.");
        }
    }
}
