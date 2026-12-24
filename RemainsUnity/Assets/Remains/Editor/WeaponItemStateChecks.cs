using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using Newtonsoft.Json.Linq;
namespace Remains.Editor
{
    public static class WeaponItemStateChecks
    {
        public static void RunBatch()
        {
            Run();
            UnityEngine.Debug.Log("WeaponItemStateChecks PASS");
        }

        private static ItemStack Pistol(int rounds)=>new() {id=Guid.NewGuid().ToString("N"),definition="pistol",count=1,
            weaponState=new WeaponItemState {rounds=rounds,revision=1,extensions=new Dictionary<string,JToken> {{"test:mark","kept"}}}};
        static void CheckPendingShots()
        {
            var actor=new ActorState {id="guest",weaponInventoryVersion=1};
            var gun=Pistol(5);
            actor.inventory.Add(gun);
            actor.equippedWeaponItem=gun.id;
            var weapon=new WeaponDefinition {id=gun.definition,ammo="test",ammoPerShot=2};
            var pending=new Dictionary<string,string> {{"first",gun.id},{"other",Pistol(5).id}};
            bool Ready()=>WeaponAmmunition.HasUnreservedShot(actor,weapon,pending);
            Require(Ready(),"При двух доступных залпах первый запрос не должен задерживать второй.");
            pending.Add("second",gun.id);
            Require(!Ready() && gun.weaponState.rounds==5 && gun.weaponState.revision==1,
                "Неподтверждённые залпы должны занимать патроны без локального списания.");
            pending.Remove("second"); // Rejected or recycled.
            Require(Ready(),"Отказ не освободил резерв.");
            gun.weaponState.rounds=1;
            weapon.ammoPerShot=1;
            Require(!Ready(),"Повтор последнего выстрела до ответа хоста.");
            pending.Remove("first");
            Require(Ready(),"Запрос другого экземпляра заблокировал выстрел.");
            pending.Add("third",gun.id);
            weapon.ammo=null;
            Require(Ready(),"Резерв мешает оружию без магазина.");
        }

        public static void CheckLateReload()
        {
            WeaponCatalog.Load();
            var gun=WeaponCatalog.Get(OriginalWeaponIds.Runtime("autor",0));
            var host=new ActorState {id="shooter",player=true,weaponInventoryVersion=1,health=90};
            var rifle=SharedInventory.Create(gun.id,1);
            rifle.weaponState=new WeaponItemState {rounds=0,revision=12,conditionFraction=.8};
            host.progression=new CharacterProgression();
            host.progression.AwardExperience(checked((int)CharacterProgression.ExperienceForNextLevel(4)));
            for(int i=0;i<20;i++)Require(host.progression.IncreaseSkill("smallguns",false,true),"Навык стрелка");
            rifle=InventoryStacks.Add(host,rifle);
            InventoryStacks.Add(host,SharedInventory.Create(gun.ammo,gun.magazineSize+5));
            Require(WeaponInventory.Select(host,rifle.id,out _),"Выбор винтовки");
            var owner=host.Copy();
            Require(WeaponAmmunition.CompleteReload(owner,gun),"Перезарядка владельца");
            host.revision+=2;
            owner.health=100;
            var malformed=owner.Copy();
            malformed.inventoryUses[0].debits[0].count--;
            var respawned=owner.Copy();
            respawned.lifecycleSequence++;
            var changed=owner.Copy();
            changed.weaponSelectionRevision++;
            Require(!ActorVersion.CanPublishOwnerState(owner,host) &&
                !WeaponAmmunition.AcceptLateReload(host,malformed) && !WeaponAmmunition.AcceptLateReload(host,respawned) &&
                !WeaponAmmunition.AcceptLateReload(host,changed) && WeaponAmmunition.Reserve(host,gun)==gun.magazineSize+5,
                "Списан неподтверждённый магазин");
            Require(WeaponAmmunition.AcceptLateReload(host,owner) && !WeaponAmmunition.AcceptLateReload(host,owner) &&
                host.health==90 && WeaponAmmunition.Reserve(host,gun)==5 && rifle.weaponState.rounds==gun.magazineSize &&
                host.inventoryUses.Count==1 && host.inventoryUses[0].id==owner.inventoryUses[0].id,"Состояние магазина после подтверждения");
            Require(WeaponAmmunition.SpendHostShot(host,gun,out var reason),"Выстрел после перезарядки "+reason);
            Require(!WeaponAmmunition.AcceptLateReload(host,owner) &&
                InventoryJournal.Merge(host,owner,out var items,out _) &&
                items.Find(i=>i.id==rifle.id).weaponState.rounds==gun.magazineSize-1,"Повтор или потеря перезарядки");
            UnityEngine.Debug.Log("Поздняя перезарядка PASS");
        }

        public static void Run()
        {
            CheckLateReload();
            CheckPendingShots();
            CheckWear();
            CheckRepair();
            var caster=new ActorState {id="caster",player=true,mana=30,telekineticThrowManaSpent=4,progression=new CharacterProgression {experience=10000}};
            var previousCaster=caster.Copy();
            var spell=new WeaponDefinition {id="mbul",manaCost=20};
            Require(WeaponAmmunition.SpendHostShot(caster,spell,out _) && caster.mana==10 &&
                caster.telekineticThrowManaSpent==24 &&
                WeaponAmmunition.ManaAfterHostDebits(previousCaster,24)==10 &&
                WeaponAmmunition.ManaAfterHostDebits(caster,24)==10 &&
                !WeaponAmmunition.SpendHostShot(caster,spell,out _) && caster.telekineticThrowManaSpent==24,
                "Подтверждённый расход маны восстановился, задвоился или списался при отказе.");
            var guest=new ActorState {id="training-wear",level="hub",x=46,y=.8f};
            Require(HubTrainingContent.IsAtRange(guest,null),"Точка у мишеней не попала в границы стрельбища.");
            guest.x=17;
            Require(!HubTrainingContent.IsAtRange(guest,null),"Обычная комната хаба ошибочно считается стрельбищем.");
            var world=new WorldState();
            var donor=new ActorState {id="weapon-donor",player=true,connected=true};
            var recipient=new ActorState {id="weapon-recipient",player=true,connected=true};
            world.actors.Add(donor);world.actors.Add(recipient);
            var container=new ContainerState();world.containers.Add(container);
            var first=Pistol(7);var second=Pistol(2);donor.inventory.Add(first);donor.inventory.Add(second);
            first.extensions=new Dictionary<string,JToken> {["sourceConditionFraction"]=.15};
            var legacyCopy=second.Copy();
            first.weaponState.InitializeCondition(first);
            second.weaponState.InitializeCondition(second);
            legacyCopy.weaponState.InitializeCondition(legacyCopy);
            Require(first.weaponState.conditionFraction==.15 &&
                second.weaponState.conditionFraction is >=.60 and <.85 &&
                legacyCopy.weaponState.conditionFraction==second.weaponState.conditionFraction,
                "Исходная или восстановленная прочность не совпала");
            var owner=donor.Copy();owner.inventory[0].weaponState.rounds=6;owner.inventory[0].weaponState.revision++;
            Require(InventoryJournal.Merge(donor,owner,out var merged,out _),"Не принят расход магазина владельцем");
            Require(merged[0].weaponState.rounds==6 && merged[1].weaponState.rounds==2 && first.weaponState.rounds==7,
                "Изменён другой экземпляр либо исходное состояние");
            donor.inventory=merged;
            Require(InventoryJournal.Merge(donor,owner,out merged,out _) && merged[0].weaponState.rounds==6,"Повтор изменил заряд");
            var conflict=owner.Copy();conflict.inventory[0].weaponState.rounds=5;
            Require(!InventoryJournal.Merge(donor,conflict,out _,out _),"Один номер состояния разрешил разные заряды");
            conflict=owner.Copy();conflict.inventory[0].weaponState.conditionFraction=1;
            conflict.inventory[0].weaponState.revision++;
            Require(InventoryJournal.Merge(donor,conflict,out var untrusted,out _) &&
                untrusted[0].weaponState.conditionFraction==.15,"Владелец заменил прочность в снимке");
            var confirmed=donor.Copy();
            confirmed.inventory[0].weaponState.conditionFraction=.14;
            confirmed.inventory[0].weaponState.jammed=true;
            WeaponItemReplication.AcceptHostCondition(donor.inventory,confirmed.inventory);
            Require(donor.inventory[0].weaponState.conditionFraction==.14 &&
                donor.inventory[0].weaponState.jammed,"Локальная ревизия актёра скрыла состояние оружия хоста");
            WeaponItemReplication.AcceptHostCondition(donor.inventory,owner.inventory);
            var stale=donor.Copy();stale.inventory[0].weaponState.revision=1;stale.inventory[0].weaponState.rounds=7;
            Require(InventoryJournal.Merge(donor,stale,out merged,out _) && merged[0].weaponState.rounds==6,"Старый снимок вернул патрон");
            var deposits=new SharedDeposits(world);
            Require(deposits.Prepare("weapon-deposit",donor,container.id,first.id,1,out _),"Не зарезервировано оружие");
            Require(!deposits.Prepare("weapon-deposit",donor,container.id,first.id,1,out _),"Повтор создал резерв");
            Require(InventoryJournal.Merge(donor,owner,out merged,out _) && merged.Count==1 && merged[0].id==second.id,
                "Старый владелец восстановил переданное оружие");
            world=StateJson.Copy(world);donor=world.Find(donor.id);recipient=world.Find(recipient.id);container=world.containers[0];
            deposits=new SharedDeposits(world);
            Require(deposits.Commit("weapon-deposit") && !deposits.Commit("weapon-deposit"),"Повторное подтверждение передачи");
            var claims=new SharedInventory(world);
            Require(claims.PrepareClaim("weapon-claim",container.id,first.id,recipient),"Не подготовлен подбор оружия");
            var grant=world.pendingGrants[0];claims.CommitGrant(grant);claims.CommitGrant(grant);
            Require(recipient.inventory.Count==1 && recipient.inventory[0].id==first.id && recipient.inventory[0].weaponState.rounds==6 &&
                recipient.inventory[0].weaponState.conditionFraction==.15 &&
                (string)recipient.inventory[0].weaponState.extensions["test:mark"]=="kept","Потерян экземпляр, заряд или данные мода");
            Require(new SharedDeposits(world).Prepare("weapon-cancel",recipient,container.id,first.id,1,out _),"Нет резерва для отмены");
            Require(new SharedDeposits(world).Cancel("weapon-cancel") && recipient.inventory.Count==1 && recipient.inventory[0].weaponState.rounds==6,
                "Отмена не вернула оружие с зарядом");
            var malformed=Pistol(3);malformed.count=2;
            bool rejected=false;try {malformed.ReservedCopy(1);} catch(InvalidOperationException) {rejected=true;}
            Require(rejected,"Оружие разделено как стопка");
        }
        private static void CheckWear()
        {
            var catalog=new OriginalWeaponWearCatalog(ExportedContentCatalog.Load());
            var basePistol=catalog.Find("pistol","p10").Value;
            var upgraded=catalog.Find("weapon:p10mm:grade:1","p10").Value;
            var abrasive=catalog.Find("energy","item:batt_6").Value;
            var normal=catalog.Find("energy","batt").Value;
            Require(Math.Abs(basePistol.AfterShot(1)-299d/300)<1e-9 &&
                Math.Abs(upgraded.AfterShot(1)-399d/400)<1e-9 &&
                Math.Abs(1-abrasive.AfterShot(1)-2*(1-normal.AfterShot(1)))<1e-9,
                "Не прочитаны исходные maxhp или износ боеприпаса det");
            Require(basePistol.Check(.25,false,12,1,.02)==WeaponFireCondition.Jammed &&
                basePistol.Check(.25,false,12,1,.05)==WeaponFireCondition.Misfire &&
                basePistol.Check(.25,false,12,.2,.05)==WeaponFireCondition.Ready &&
                basePistol.Check(.5,false,12,1,0)==WeaponFireCondition.Ready &&
                basePistol.Check(0,false,12,1,.9)==WeaponFireCondition.Broken,
                "Неверные границы заклинивания, осечки или поломки");
            var melee=catalog.Find("spear",null).Value;
            Require(WeaponWear.MeleeDamageScale(.5)==1 && Math.Abs(WeaponWear.MeleeDamageScale(.25)-.7f)<1e-6f &&
                Math.Abs(1-melee.AfterContact(1,3)-3*(1-melee.AfterContact(1,1)))<1e-9 &&
                Math.Abs(1-melee.AfterContact(1,15)-15*(1-melee.AfterContact(1,1)))<1e-9 &&
                melee.AfterContact(.001,3)==0,
                "Неверный штраф урона или расход прочности за контакт ближнего оружия");
        }
        private static void CheckRepair()
        {
            var weapon=Pistol(7);
            weapon.weaponState.conditionFraction=.20;
            var kit=SharedInventory.Create("item:rep",2);
            var actor=new ActorState {id="repair",progression=new CharacterProgression()};
            actor.progression.skills["repair"]=3;
            actor.inventory.Add(weapon);
            actor.inventory.Add(kit);
            var profile=new OriginalWeaponWearCatalog(ExportedContentCatalog.Load()).Find("pistol","p10").Value;
            var apply=typeof(Remains.Networking.CoopSession).GetMethod("ApplyWeaponRepairKit",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            Remains.Networking.WeaponRepairResult Repair(string id)=>(Remains.Networking.WeaponRepairResult)
                apply.Invoke(null,new object[]{actor,kit,weapon,profile,id});
            Require(new StandardItemActions().Action(kit)==StandardItemActions.RepairWeapon &&
                Repair("repair-first")==Remains.Networking.WeaponRepairResult.Repaired &&
                Math.Abs(weapon.weaponState.conditionFraction.Value-.84)<1e-9 &&
                kit.count==1 && weapon.weaponState.rounds==7,"Набор не восстановил прочность выбранного оружия");
            Require(Repair("repair-first")==Remains.Networking.WeaponRepairResult.Unavailable &&
                kit.count==1 && Math.Abs(weapon.weaponState.conditionFraction.Value-.84)<1e-9,
                "Повтор ремонта потратил набор или снова восстановил прочность");
            weapon.weaponState.conditionFraction=1;
            Require(Repair("repair-full")==Remains.Networking.WeaponRepairResult.Full && kit.count==1,
                "Ремонт целого оружия потратил набор");
        }
        private static void Require(bool value,string message)
        {if(!value) throw new InvalidOperationException(message);}
    }
}
