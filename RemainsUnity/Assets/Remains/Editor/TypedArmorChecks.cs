using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class TypedArmorChecks
    {
        public static void RunDurabilityBatch()
        {
            WeaponCatalog.Load();
            ActorTypes.Load();
            CosmeticCatalog.Load();
            CheckDurabilityIntegration();
            Debug.Log("ArmorDurabilityIntegration PASS");
        }

        private static void CheckDurabilityIntegration()
        {
            var actor=Actor();
            Equip(actor);
            var piece=actor.inventory[0];
            var receiver=new DamageReceiver(new FixedDamage());
            var preHit=actor.Copy();
            Require(receiver.ApplyContact(actor,"armor-acid",DamageTypes.Acid,25) && piece.armorDurability==4950,
                "Попадание должно списать прочность с надетой брони");
            Require(!receiver.ApplyContact(actor,"armor-acid",DamageTypes.Acid,25) && piece.armorDurability==4950,
                "Повтор контакта снова списал прочность");
            Require(InventoryJournal.Merge(preHit,actor,out var merged,out _) && merged[0].armorDurability==4950,
                "Хост потерял прочность в обновлении от владельца");
            Require(InventoryJournal.Merge(actor,preHit,out merged,out _) && merged[0].armorDurability==4950,
                "Старый снимок владельца восстановил прочность");
            piece.count=2;
            Require(piece.ReservedCopy(1).armorDurability==null && piece.ReservedCopy(2).armorDurability==4950 &&
                StateJson.Copy(actor).inventory[0].armorDurability==4950,"Передача или сохранение изменили прочность комплекта");
            piece.armorDurability=50;
            Require(receiver.ApplyContact(actor,"armor-exact-zero",DamageTypes.Acid,25) &&
                piece.armorDurability==0 && CosmeticEquipment.IsEquipped(actor,piece.id),
                "При точном нуле броня должна остаться надетой");
            Require(receiver.ApplyContact(actor,"armor-break",DamageTypes.Acid,25) &&
                piece.armorDurability==-1 && !CosmeticEquipment.IsEquipped(actor,piece.id),
                "Поломка не сняла броню");
        }

        private sealed class FixedDamage:IDamageRule,INaturalAttackDamageRule
        {public float Calculate(string weapon,float speed)=>100;public float Calculate(string type)=>100;}
        public static void Run()
        {
            ArmorProtectionCatalogChecks.Run();
            CheckProgressionPiercing();
            CheckProgressionCriticalHit();
            CheckDisintegration();
            CheckProjectileAccuracy();
            CheckWeaponImpact();
            var armor=new ArmorProtectionProfile("check",10,25,1,new Dictionary<string,float>
                {{DamageTypes.Bullet,.2f},{DamageTypes.Laser,.5f},{DamageTypes.Acid,-.25f},{DamageTypes.Necrotic,.4f}});
            Equal(EquippedArmorProtection.Resolve(armor,DamageTypes.Bullet,100,10,"hit","target"),60,"Сопротивление должно применяться до физического поглощения");
            Equal(EquippedArmorProtection.Resolve(armor,DamageTypes.Laser,100,10,"hit","target"),15,"Лазер должен использовать энергетическую защиту");
            Equal(EquippedArmorProtection.Resolve(armor,DamageTypes.Acid,100,10,"hit","target"),105,"Кислота и отрицательное сопротивление");
            Equal(EquippedArmorProtection.Resolve(armor,DamageTypes.Necrotic,100,10,"hit","target"),60,"Особый тип обходит flat-защиту, но сохраняет сопротивление");
            Equal(EquippedArmorProtection.Resolve(armor,DamageTypes.Bullet,1,10,"hit","target"),0,"Нет обязательного минимального урона или лечения");
            int covered=0;for(int i=0;i<10000;i++) if(EquippedArmorProtection.Covered(.6f,"hit:"+i,"victim")) covered++;
            Require(covered>5800 && covered<6200,"Качество должно быть вероятностью, а не множителем поглощения: "+covered);
            Require(!EquippedArmorProtection.Covered(0,"hit","victim") && EquippedArmorProtection.Covered(1,"hit","victim"),"Крайние вероятности покрытия");
            foreach(var weapon in WeaponCatalog.All) DamageTypes.Validate(weapon.damageType);
            CheckEquipmentAndDamage();CheckNatural();CheckPhysical();CheckExplosion();
            ElectricDamageChecks.Run();
            Require(Remains.Presentation.ArmorProtectionDescription.For("armor.metal").Contains("уязвимость 30%"),"UI потерял отрицательное сопротивление");
            Require(WeaponCatalog.ManifestCopy().gameplayAssets.Any(input=>input.id==ArmorProtectionCatalog.Resource),"Защита не входит в манифест");
            Debug.Log($"TypedArmorChecks PASS: порядок сопротивления/поглощения, физический/энергетический/особый канал, покрытие {covered}/10000; оружие/укус/ящик/взрыв, надевание/снятие/последняя вещь/сохранение/handoff/дедупликация и UI.");
        }
        public static void CheckWeaponImpact()
        {
            WeaponCatalog.Load();ActorTypes.Load();
            var catalog=ProgressionCatalog.Original;
            var progress=new CharacterProgression {perks={["stunning"]=1,["shot"]=1}};
            var impact=catalog.WeaponImpact(progress,"bat").Value;
            Require(impact.knockback>0f && impact.stunSeconds==3f &&
                catalog.WeaponImpact(progress,"shotgun") is {knockback:>0f,stunSeconds:0f} &&
                catalog.WeaponImpact(progress,"p10mm")==null,"Эффекты должны зависеть от метки оружия.");
            var actor=new ActorState {id="impact-target",level="hub",actorType="pony",player=true,connected=true,health=101f};
            var hit=Hit("impact-once");hit.endX=1f;hit.weaponImpact=impact;
            var receiver=new DamageReceiver(new FixedDamage(),protection:new UnprotectedImpact());
            Require(receiver.Apply(actor,hit,true) && actor.vx>0f && actor.stunRemaining==3f,
                "Подтверждённое попадание не передало импульс и оглушение.");
            var restored=actor.Copy();
            Require(!receiver.Apply(restored,hit,true) && restored.vx==actor.vx && restored.stunRemaining==3f,
                "Сохранённое попадание не должно повторно применять эффекты.");
            Debug.Log("Проверка импульса и оглушения пройдена: метки, попадание, сохранение и повтор.");
        }

        private sealed class UnprotectedImpact:IHitProtectionRule
        {public float Resolve(ActorState target,AttackEvent attack,float incomingDamage)=>incomingDamage;}

        public static void CheckProjectileAccuracy()
        {
            var catalog=ProgressionCatalog.Original;
            var shooter=new ActorState {player=true,progression=new CharacterProgression()};
            float stationary=catalog.ShotPrecision(shooter,"p10mm",true,false).precision;
            Equal(stationary,416f,"Устойчивый 10-мм пистолет: 8 × 40 × 1,3");
            shooter.vx=7f;
            float moving=catalog.ShotPrecision(shooter,"p10mm",false,false).precision;
            shooter.progression.perks["rungun"]=1;
            shooter.progression.perks["pistol"]=1;
            float trained=catalog.ShotPrecision(shooter,"p10mm",false,false).precision;
            Equal(moving,112f,"Перемножение штрафов скорости и воздуха");
            Equal(trained,255f,"Перки движения и оружия используют импортированные множители");
            shooter.progression.perks["trauma_head"]=3;
            Equal(catalog.ShotPrecision(shooter,"p10mm",false,false).precision,178.5f,"Травма изменяет точность");
            Equal(catalog.HeadTraumaAimError(shooter.progression),15f,"Травма добавляет угловую ошибку");
            var target=new CharacterProgression {perks={["dexter"]=3}};
            for(int rank=1;rank<=5;rank++)
                Require(catalog.TryDrinkProgressionPotion(target,"item:potion_dexter"),"Зелье ловкости должно повышать ранг до пяти.");
            Require(!catalog.TryDrinkProgressionPotion(target,"item:potion_dexter") &&
                catalog.VisiblePerkIds(target).Contains("potion_dexter"),"Максимальный эффект должен быть видим и защищён от повторного повышения.");
            Require(catalog.TryDrinkProgressionPotion(shooter.progression,"item:potion_prec") &&
                catalog.VisiblePerkIds(shooter.progression).Contains("potion_prec"),"Зелье точности должно появляться в списке эффектов.");
            Equal(catalog.ShotPrecision(shooter,"p10mm",false,false).precision,178.5f*1.05f,"Выпитое зелье меняет точность");
            Equal(catalog.PlayerDexterity(target),1.7f,"Ловкость перка и зелья суммируется");
            Equal(ProjectileAccuracy.HitChance(320f,100f,1f,1.7f),.625f/1.75f,"Ближняя точность");
            Equal(ProjectileAccuracy.HitChance(320f,100f,10f,1.7f),.64f/1.75f,"Дальняя точность");
            var saved=new ProjectileState {launch=new AttackEvent
                {projectileAccuracy=new ProjectileAccuracyProfile {precision=trained,nearRange=100f,originX=7f}}}.Copy();
            Require(saved.launch.projectileAccuracy?.precision==trained && saved.launch.projectileAccuracy?.originX==7f,
                "Сохраняемый снаряд должен переносить точность и начало полёта.");
            CheckAccuracyContactOrder();
            Debug.Log("Проверка точности пройдена: стойка, движение, перки, травма, дистанция и снимок снаряда.");
        }

        private static void CheckAccuracyContactOrder()
        {
            WeaponCatalog.Load();ActorTypes.Load();Anatomy.Load();
            var first=new ActorState {id="first-dodge",level="hub",player=true,connected=true,x=2};
            var second=new ActorState {id="second-hit",level="hub",player=true,connected=true,x=4};
            var shot=Hit("accuracy-order");shot.originY=shot.endY=.5f;shot.endX=6;
            shot.projectileAccuracy=new ProjectileAccuracyProfile {precision=40,originY=.5f};
            var targets=new[]{first,second};
            Require(AttackContacts.Capture(targets,shot,true,true).Single().id==first.id,
                "Тестовый полёт должен сначала коснуться передней цели.");
            for(int sequence=0;sequence<128;sequence++)
            {
                shot.id="accuracy-order-"+sequence;
                var accepted=AttackContacts.Capture(targets,shot,true,true,1,
                    (target,fraction)=>ProjectileAccuracy.AllowsContact(shot,target,fraction));
                if(accepted.Count==1 && accepted[0].id==second.id) return;
            }
            throw new InvalidOperationException("Не найден полёт, который миновал переднюю цель и попал в заднюю.");
        }

        public static void CheckDisintegration()
        {
            WeaponCatalog.Load();
            ActorTypes.Load();
            CosmeticCatalog.Load();
            ArmorProtectionCatalog.Load();
            var progress = new CharacterProgression {perks={["desintegr"]=1}};
            var catalog = ProgressionCatalog.Original;
            Require(catalog.DisintegrationChance(null)==null,"Без перка шанс должен отсутствовать.");
            var target = Actor();
            string laser = WeaponCatalog.All.First(weapon=>weapon.projectileSpeed>0 && weapon.damageType==DamageTypes.Laser).id;
            var hit = Hit("disintegration-check",laser);
            hit.disintegrationChance = catalog.DisintegrationChance(progress);
            var restored = new ProjectileState {launch=hit}.Copy().launch;
            Require(restored.disintegrationChance==.05f,"Полёт должен сохранить исходные пять процентов.");
            restored.disintegrationChance=1f;
            var protection = new TypeHitProtectionRule();
            float normalDamage = protection.Resolve(target,restored,100);
            var receiver = new DamageReceiver(new FixedDamage(),protection:protection);
            var aboveThreshold = Actor();
            aboveThreshold.health = normalDamage*10+1;
            Require(receiver.Apply(aboveThreshold,restored,true),"Контакт выше порога не применился.");
            Equal(aboveThreshold.health,normalDamage*9+1,"Выше порога должен применяться обычный урон.");
            target.health = normalDamage*10;
            Require(receiver.Apply(target,restored,true) && target.health==0,"При равенстве порогу должен сработать множитель.");
            Require(!receiver.Apply(target,restored,true),"Повтор контакта не должен наносить урон.");
            Debug.Log("Проверка дезинтеграции пройдена: сохранение шанса, порог здоровья и урон.");
        }

        public static void CheckProgressionPiercing()
        {
            var catalog=ProgressionCatalog.Original;
            var progress=new CharacterProgression {perks={["acute"]=1,["shot"]=1,["perf"]=1}};
            Require(catalog.WeaponArmorPiercingBonus(progress,"knife")==25 &&
                catalog.WeaponArmorPiercingBonus(progress,"shotgun")==15 &&
                catalog.WeaponArmorPiercingBonus(progress,"autor")==20 &&
                catalog.WeaponArmorPiercingBonus(progress,"p10mm")==null,"Пробитие должно зависеть от исходной метки оружия.");
            var flight=new ProjectileState {launch=new AttackEvent
                {progressionArmorPiercing=catalog.WeaponArmorPiercingBonus(progress,"shotgun")}};
            var saved=flight.Copy();
            Require(saved.launch.progressionArmorPiercing==15,"Пробитие должно сохраняться со снарядом.");
            var armor=new ArmorProtectionProfile("piercing-check",10,0,1,new Dictionary<string,float>{{DamageTypes.Bullet,.2f}});
            Equal(EquippedArmorProtection.Resolve(armor,DamageTypes.Bullet,100,10,"hit","target",
                saved.launch.progressionArmorPiercing.Value),75,"Пробитие уменьшает суммарную плоскую защиту.");
            Equal(EquippedArmorProtection.Resolve(armor,DamageTypes.Bullet,100,10,"hit","target",25),
                80,"Избыточное пробитие не добавляет урон и не меняет сопротивление.");
            Debug.Log("Проверка бронепробития перков пройдена: исходные метки, сохранение снаряда и порядок защиты.");
        }
        public static void CheckProgressionCriticalHit()
        {
            var catalog=ProgressionCatalog.Original;
            var progress=new CharacterProgression {perks={["critch"]=2,["critdam"]=1,["rifle"]=1}};
            var rifle=catalog.WeaponCriticalHit(progress,"oldr").Value;
            var pistol=catalog.WeaponCriticalHit(progress,"p10mm").Value;
            Equal(catalog.WeaponCriticalHit(null,"oldr").Value.chance,.15f,"Базовый шанс старого ружья из char.crit");
            Equal(catalog.WeaponCriticalHit(null,"sniper").Value.multiplier,2.5f,"Базовый критический урон винтовки из char.critdam");
            Equal(rifle.chance,(catalog.WeaponCriticalHit(null,"oldr")?.chance??0)+.30f,"Шанс крита винтовки");
            Equal(pistol.chance,(catalog.WeaponCriticalHit(null,"p10mm")?.chance??0)+.10f,"Пистолет не получает бонус винтовки");
            var withoutDamagePerk=new CharacterProgression {perks={["critch"]=2,["rifle"]=1}};
            Equal(rifle.multiplier,catalog.WeaponCriticalHit(withoutDamagePerk,"oldr").Value.multiplier+.4f,
                "Бонус критического урона");
            WeaponCatalog.Load();
            ActorTypes.Load();
            CosmeticCatalog.Load();
            ArmorProtectionCatalog.Load();
            var actor=Actor();Equip(actor);
            var attack=Hit("certain-critical");
            attack.criticalHit=new CriticalHitProfile {chance=1f,multiplier=rifle.multiplier};
            var saved=new ProjectileState {launch=attack}.Copy().launch;
            var receiver=new DamageReceiver(new FixedDamage());
            float expected=actor.health-Expected(actor,DamageTypes.Bullet,attack.id)*rifle.multiplier;
            Require(receiver.Apply(actor,saved,true),"Гарантированный крит должен пройти после восстановления снаряда.");
            Equal(actor.health,expected,"Крит применяется после защиты");
            Require(!receiver.Apply(actor,saved,true),"Повтор контакта не должен наносить новый урон.");
            Debug.Log("Проверка критического попадания пройдена: метки, перки, сохранение снаряда, броня и повтор контакта.");
        }
        public static void CheckMagicProgression()
        {
            var catalog=ProgressionCatalog.Original;
            var progress=new CharacterProgression();
            for(int rank=1;rank<=5;rank++)
                Require(catalog.TryDrinkProgressionPotion(progress,"item:potion_elements"),"Зелье не добавило ранг.");
            Require(!catalog.TryDrinkProgressionPotion(progress,"item:potion_elements"),"Зелье обошло предел ранга.");
            Equal(catalog.WeaponAttackMultiplier(progress,"mbul"),1.25f,"Магический урон после пяти зелий");
            Equal(catalog.WeaponAttackMultiplier(progress,"p10mm"),1f,"Баллистическое оружие не получает магический бонус");
            progress.perks["trauma_mana"]=3;
            Equal(catalog.WeaponAttackMultiplier(progress,"mbul"),.75f,"Третий ранг магической травмы");
            var actor=new ActorState {id="magic",player=true,connected=true,progression=progress};
            var prop=new PropState {id="load",level=actor.level,mass=65,movable=true};
            var telekinesis=new MassLimitedTelekinesisRule(new TelekinesisSettings {maximumMass=100,range=10,releaseRange=12});
            Require(telekinesis.Rejection(actor,prop,false)==null,"Груз легче 70 кг должен подниматься.");
            prop.mass=75;
            Require(telekinesis.Rejection(actor,prop,false)!=null,"Третий ранг травмы ограничивает массу 70 кг.");
            progress.perks["trauma_mana"]=4;
            progress.perks["life"]=1;
            progress.perks["sapper"]=1;
            Equal(catalog.LifeHealthBonus(progress),10f,"Зелье жизни даёт 10 HP за ранг");
            Equal(catalog.PlacedMineDamageBonus(progress)??0f,2f,"Сапёр удваивает урон установленной мины");
            Require(telekinesis.Rejection(actor,prop,false)!=null,"Тяжёлая травма ограничивает массу 30 кг.");
            var attack=new AttackEvent {progressionDamageMultiplier=catalog.WeaponAttackMultiplier(progress,"mbul")};
            Require(new ProjectileState {launch=attack}.Copy().launch.progressionDamageMultiplier==0f,
                "Нулевой множитель не должен превращаться в отсутствующий при сохранении полёта.");
            Debug.Log("Проверка магической прогрессии пройдена: зелье, травма, предел массы и нулевой урон.");
        }

        public static void CheckMagicShotCost()
        {
            var actor=new ActorState {id="magic-cost",player=true,mana=9.74f,
                progression=new CharacterProgression {experience=(int)CharacterProgression.ExperienceForNextLevel(1),
                    skills={["magic"]=20},
                    perks={["warlock"]=2,["trauma_head"]=2}}};
            var weapon=new WeaponDefinition {id="mbul",manaCost=10f};
            Require(!WeaponAmmunition.CanSpendShot(actor,weapon,out _) &&
                !WeaponAmmunition.SpendShot(actor,weapon,out _) && actor.mana==9.74f,
                "Выстрел ниже порога не должен тратить ману.");
            actor.mana=10f;
            Require(WeaponAmmunition.CanSpendShot(actor,weapon,out _) &&
                WeaponAmmunition.SpendShot(actor,weapon,out _),"Доступный магический выстрел отклонён.");
            Equal(actor.mana,.25f,"Порог и списание должны учитывать Колдуна и травму головы одинаково");
            weapon.manaCost=110f;
            actor.mana=98.99f;
            Require(!WeaponAmmunition.SpendShot(actor,weapon,out _) && actor.mana==98.99f,
                "Ниже 99% магический выстрел требует полную цену.");
            actor.mana=99f;
            Require(WeaponAmmunition.SpendShot(actor,weapon,out _) && actor.mana==0f,
                "От 99% магический выстрел доступен, остаток маны не уходит ниже нуля.");
            Debug.Log("Проверка расхода маны выстрелом пройдена.");
        }
        public static void CheckEquippedProgressionBonuses()
        {
            WeaponCatalog.Load();
            CosmeticCatalog.Load();
            var actor=Actor();
            actor.inventory[0].definition="armor.intel";
            var catalog=ProgressionCatalog.Original;
            var hostRule=typeof(Remains.Networking.CoopSession).GetMethod("ProgressionCriticalHit",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            var attack=Hit("armor-critical","oldr");
            float CriticalChance()=>(hostRule.Invoke(null,new object[]{actor,attack}) as CriticalHitProfile?)?.chance??0f;
            Equal(catalog.TargetDexterity(actor),1f,"Комплект в сумке не влияет на ловкость");
            Equal(CriticalChance(),.15f,"Комплект в сумке не влияет на шанс крита");
            Equip(actor);
            Equal(catalog.TargetDexterity(actor),1.2f,"Разведывательный комплект добавляет ловкость");
            Equal(CriticalChance(),.20f,"Хост добавляет бонус комплекта к шансу крита");
            Require(CosmeticEquipment.TryEquip(actor,"outfit",true,out _),"Не удалось снять разведывательный комплект.");
            actor.inventory[0].definition="armor.power";
            Equip(actor);
            Equal(catalog.TargetDexterity(actor),.5f,"Силовая броня сохраняет исходный штраф к ловкости");
            Debug.Log("Проверка ловкости и крита от экипировки пройдена.");
        }

        public static void CheckArmorBonusInFlight()
        {
            WeaponCatalog.Load();
            CosmeticCatalog.Load();
            var actor=Actor();
            actor.inventory[0].definition="armor.assault";
            Equip(actor);
            var launch=Hit("equipped-launch","pistol");
            launch.attacker=actor.id;
            var capture=typeof(Remains.Networking.CoopSession).GetMethod("ProgressionAttackMultiplier",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            launch.progressionDamageMultiplier=(float?)capture.Invoke(null,new object[]{actor,launch.weapon});
            Equal(launch.progressionDamageMultiplier??0f,1.2f,"Комплект усиливает выстрел и у старого профиля.");
            var world=new WorldState();
            world.actors.Add(actor);
            world.projectiles.Add(new ProjectileState {launch=launch}.Copy());
            Require(CosmeticEquipment.TryEquip(actor,"outfit",true,out _),"Не удалось сменить броню во время полёта.");
            var hit=Hit(launch.id,launch.weapon);
            hit.attacker=actor.id;hit.progressionDamageMultiplier=9f;

            var root=new GameObject("Проверка бонуса брони в полёте");
            try
            {
                var session=root.AddComponent<Remains.Networking.CoopSession>();
                typeof(Remains.Networking.CoopSession).GetProperty("ServerWorld").SetValue(session,world);
                var apply=typeof(Remains.Networking.CoopSession).GetMethod("ApplyAcceptedHitProgression",
                    System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                apply.Invoke(session,new object[]{hit});
                Equal(hit.progressionDamageMultiplier??0f,1.2f,
                    "Хост должен брать множитель из сохранённого выстрела после смены брони.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
            Debug.Log("Проверка бонуса брони в полёте пройдена.");
        }

        private static ActorState Actor()=>new() {id="armor-victim",character="check",player=true,connected=true,owner="peer",level="hub",health=1000,
            inventory={new ItemStack {id="outfit",definition="armor.metal",count=1}}};
        private static void Equip(ActorState actor)=>Require(CosmeticEquipment.TryEquip(actor,"outfit",false,out var reason),reason);
        private static AttackEvent Hit(string id,string weapon="pistol")=>new() {id=id,attacker="source",weapon=weapon,level="hub"};
        private static float Expected(ActorState actor,string type,string hit,float incoming=100)
        {
            // Independent source formula for the actual metal base grade, with stable coverage admitted separately.
            var profile=ArmorProtectionCatalog.Current.Get("armor.metal");
            float flat=DamageTypes.Channel(type)==DamageArmorChannel.Physical?12:8;
            float resistance=profile.Resistance(type);
            return Math.Max(0,incoming*(1-resistance)-(EquippedArmorProtection.Covered(.6f,hit,actor.id)?flat:0));
        }
        private static void CheckEquipmentAndDamage()
        {
            var actor=Actor();var rule=new TypeHitProtectionRule();var attack=Hit("metal-shot");
            Equal(rule.Resolve(actor,attack,100),100,"Броня в сумке не защищает");
            Equip(actor);string before=StateJson.ToJson(actor);
            float expected=Expected(actor,DamageTypes.Bullet,attack.id);
            Equal(rule.Resolve(actor,attack,100),expected,"Надетая броня не защищает");
            Require(StateJson.ToJson(actor)==before,"Расчёт изменил состояние или расходовал вещь");
            var copy=StateJson.Copy(actor);copy.owner="new-owner";copy.generation++;
            Equal(rule.Resolve(copy,attack,100),expected,"Сохранение/handoff изменили покрытие");
            var receiver=new DamageReceiver(new FixedDamage());
            Require(receiver.Apply(actor,attack,true),"Реальное попадание отклонено");Equal(actor.health,1000-expected,"Применение урона обходит броню");
            Require(!receiver.Apply(actor,attack,true),"Повторный урон прошёл дважды");
            var laser=Hit("metal-laser","energy");Equal(rule.Resolve(actor,laser,100),Expected(actor,DamageTypes.Laser,laser.id),"Энергетическое оружие обходит тип");
            Require(CosmeticEquipment.TryEquip(actor,"outfit",true,out _),"Не удалось снять броню");
            Equal(rule.Resolve(actor,attack,100),100,"Снятая броня продолжает защищать");
            Equip(actor);actor.inventory.Clear();CosmeticEquipment.ReconcileInventory(actor);
            Equal(rule.Resolve(actor,attack,100),100,"Последний переданный предмет продолжает защищать");
        }
        private static void CheckNatural()
        {
            // Read the prepared registered actor set rather than infer damage from an effect or sound.
            string type=ActorTypesForChecks().First(id=>NpcNaturalAttack.Definition(id).damageType==DamageTypes.Fang);
            var actor=Actor();Equip(actor);
            var attack=Hit("fang-check","");attack.naturalAttackType=type;attack.naturalAttackTarget=actor.id;
            var definition=NpcNaturalAttack.Definition(type);attack.radius=definition.radius;attack.endX=definition.reach;
            var receiver=new DamageReceiver(new FixedDamage(),null,null,new FixedDamage());
            Require(receiver.Apply(actor,attack,true),"Укус отклонён");Equal(actor.health,1000-Expected(actor,DamageTypes.Fang,attack.id),"Естественная атака обходит броню");
        }
        private static IEnumerable<string> ActorTypesForChecks()
            =>EntityAssetCatalog.Load().CreateActors().Where(a=>a.naturalAttack!=null).Select(a=>a.id);
        private static void CheckPhysical()
        {
            var actor=Actor();Equip(actor);
            var sample=new PropImpactSample {id="box-sample",world="world",prop="box",owner="peer",level=actor.level,
                generation=1,sequence=1,at=1,width=1,height=1,anchorHeight=.5f,mass=50,vx=6};
            sample.id=PropImpactRules.SampleId(sample.world,sample.prop,sample.generation,sample.sequence);
            var contact=new PropImpactContact {source=sample,id=sample.id+":"+actor.id+":0",target=actor.id,generationBefore=1,generationAfter=2,
                until=2,damage=PropImpactRules.Damage(sample.mass,sample.Velocity)};
            float incoming=contact.damage;
            float expected=Math.Max(0,incoming-(EquippedArmorProtection.Covered(.6f,contact.id,actor.id)?12:0));
            var receiver=new DamageReceiver(new FixedDamage());Require(receiver.ApplyPhysical(actor,contact),"Ящик отклонён");
            Equal(actor.health,1000-expected,"Ящик обходит физическую защиту");Require(!receiver.ApplyPhysical(actor,contact),"Ящик повторил урон");
        }
        private static void CheckExplosion()
        {
            var actor=Actor();Equip(actor);
            var attack=Hit("explosion-check","grenade");attack.originX=actor.x;attack.originY=actor.y;attack.radius=100;
            var explosion=new ExplosionState {attack=attack,players=new List<string>{actor.id}};
            var receiver=new DamageReceiver(new FixedDamage());
            Require(GrenadeRules.Resolve(actor,explosion,receiver,actor.Position),"Взрыв отклонён");
            // The blast's own fall-off and spread come first (ExplosionRules.Damage), then the armour.
            float incoming=ExplosionRules.Damage(100,WeaponCatalog.Get("grenade").range,Anatomy.BlastDistance(actor,actor.Position),attack.id,actor.id);
            Equal(actor.health,1000-Expected(actor,DamageTypes.Explosion,attack.id,incoming),"Взрыв обходит защиту");
        }
        private static void Equal(float a,float b,string message)=>Require(Math.Abs(a-b)<.0002f,message+$": actual={a}, expected={b}");
        private static void Require(bool condition,string message) {if(!condition)throw new InvalidOperationException("Типы урона и броня: "+message);}
    }
}
