using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class HornMagicChecks
    {
        private static void CheckBlock(WeaponDefinition definition)
        {
            var actor=new ActorState {id="caster",owner="caster",player=true,connected=true,level="hub"};
            var block=new WallBlockState {id="wall",level=actor.level,health=100,maxHealth=100};
            var world=new WorldState {worldId="spell-wall",wallBlocks={block},actors={actor}};
            var room=new RoomLayout {id=actor.level,left=-5,right=5,bottom=-2,top=3,
                platforms=new[]{new RoomSurface {x=2,y=-1,width=1,height=2,sourceWallBlockId=block.id}}};
            for(int i=1;i<=definition.Pellets;i++)
            {
                var shot=new AttackEvent {id="spell-"+i,attacker=actor.id,sourceOwner=actor.owner,sourcePlayer=true,
                    weapon=definition.id,level=actor.level,endX=4};
                ProjectileLaunch.PrepareOwnerLaunch(shot,definition,.5f,.5f);
                var flight=ProjectileLaunch.Create(shot,definition);
                world.projectiles.Add(flight);
                var packet=new WallBlockHitMessage {world=world.worldId,attack=shot.id,block=block.id,
                    generation=flight.generation,segmentStart=1.5f,segmentEnd=2.5f};
                bool Hit(bool paused)=>CoopSession.TryApplyWallBlockHit(world,actor,packet,_=>paused,_=>room);
                if(Hit(true) || !Hit(false) || Hit(false) || block.health!=100-definition.wallBlockDamage*i)
                    throw new InvalidOperationException($"Блок после {definition.id}, снаряд {i}, осталось {block.health}.");
            }
        }

        private static void CheckBlast(WeaponDefinition shot,int grade,bool fire)
        {
            var blast=WeaponCatalog.Get(shot.impactBlast);
            float amount=fire?(grade==0?85:120):(grade==0?150:200);
            if(shot.damage!=0 || !blast.directedBlast || blast.blastKnockback!=25 ||
                blast.damage!=amount || blast.range!=(fire?2:3) || blast.wallBlockDamage!=(fire?120:600) ||
                blast.damageType!=(fire?DamageTypes.Fire:DamageTypes.Plasma) ||
                blast.igniteChance!=(fire?1:0) || blast.blastBurnDamage!=(fire?15:0))
                throw new InvalidOperationException("Параметры взрыва "+shot.id);
            var attack=new AttackEvent {id="impact:"+shot.id,attacker="caster",weapon=blast.id,level="hub",
                sourcePlayer=true,originY=1,endY=1};
            var receiver=new DamageReceiver(new PrototypeDamageRule()) {LevelSeconds=_=>10};
            var world=new WorldState {friendlyFire=true};
            foreach(int side in new[]{-1,1})
                world.actors.Add(new ActorState {id="victim"+side,player=side<0,connected=true,level="hub",x=.5f*side,health=500});
            var explosion=ExplosionRules.Record(world,attack,new[]{"victim1"},true,cover:Array.Empty<GrenadeCoverVolume>());
            var saved=StateJson.Copy(explosion);
            // Справа NPC проверяет чистый урон. У игрока слева удар в 200 исчерпывает любой орган.
            foreach(var victim in world.actors)
            {
                bool fatal=victim.player && amount>=OrganHealth.Full;
                if(!GrenadeRules.Resolve(victim,saved,receiver,attack.End) ||
                    victim.vx*victim.x<=0 || !Mathf.Approximately(victim.health,fatal?0:500-amount) ||
                    fatal && (!victim.down || victim.organs?.Exhausted!=true) ||
                    victim.burnDamage!=(fire?15:0) || victim.burnUntil!=(fire?17:0) ||
                    GrenadeRules.Resolve(StateJson.Copy(victim),saved,receiver,attack.End))
                    throw new InvalidOperationException($"Взрыв {shot.id}, {victim.id}, здоровье {victim.health}, скорость {victim.vx}, горение {victim.burnDamage} до {victim.burnUntil}.");
            }
        }

        private static void CheckOwnerMana(ActorState owner,WeaponDefinition fireball)
        {
            void Require(bool ok,string reason)
            {
                if(!ok)throw new InvalidOperationException("Синхронизация маны перед выстрелом. "+reason);
            }

            var caster=StateJson.Copy(owner);
            var budget=new OwnerCastBudget();
            var sender=new ActorPiecesSender();
            var receiver=new ActorPiecesReceiver();
            caster.mana=49.75f;
            caster.telekineticThrowManaSpent=88;
            budget.Report(caster);
            Require(receiver.TryRead(sender.Next(caster),out var host) &&
                !WeaponAmmunition.CanSpendShot(host,fireball,out _),"Хост должен отказать до восстановления.");
            var recovery=new MagicRecovery();
            Require(recovery.Step(caster,false,2,.5f) && caster.mana==50,"Не достигнут порог ровно 50.");
            caster.revision++;
            Require(WeaponAmmunition.CanSpendShot(caster,fireball,out _) && budget.NeedsReport(caster,fireball),
                "Перед выстрелом не запрошено обновление.");
            var delta=sender.Next(caster);
            budget.Report(caster);
            Require(delta.json==null && receiver.TryRead(delta,out var ready) && ActorVersion.CanPublishOwnerState(ready,host) &&
                WeaponAmmunition.SpendHostShot(ready,fireball,out _) && ready.mana==0 &&
                ready.telekineticThrowManaSpent==138 && !budget.NeedsReport(caster,fireball),
                "Дельта до выстрела или подтверждение расхода.");
            var ray=WeaponCatalog.Get(OriginalWeaponIds.Runtime("mray",0));
            budget.Reserve("orb",caster,fireball,false);
            Require(!budget.CanReserve(caster,ray) && caster.mana==50 && ManaHealth.Current(caster.progression)==400,
                "Смена заклинания потеряла резерв или изменила локальные запасы.");
            budget.Finish("orb");
            Require(budget.CanReserve(caster,ray),"Отказ не освободил резерв.");
            caster.telekineticThrowManaSpent=138;
            caster.mana=5;
            Require(budget.NeedsReport(caster,ray),"Забыто подтверждённое списание.");
            budget.Report(caster);
            budget.Reserve("ray1",caster,ray,false);
            Require(budget.CanReserve(caster,ray) && !budget.NeedsReport(caster,ray),"Необязательная отправка между тактами луча.");
            budget.Reserve("ray2",caster,ray,false);
            Require(!budget.CanReserve(caster,ray),"Третий выстрел на две порции маны.");
            caster.mana=7.5f;
            Require(budget.CanReserve(caster,ray) && budget.NeedsReport(caster,ray),"Потеряно восстановление при задержке.");
            budget.Clear();
            caster.mana=100;
            caster.progression.manaHealthFraction=.1;
            budget.Reserve("orb",caster,fireball,false);
            Require(!budget.CanReserve(caster,ray),"Повторное использование магической силы.");
            budget.Finish("orb");
            budget.Reserve("training",caster,fireball,true);
            Require(budget.CanReserve(caster,fireball),"В тире зарезервирована магическая сила.");
            budget.Report(caster);
            caster.lifecycleSequence++;
            Require(budget.NeedsReport(caster,ray),"Использован запас из прошлой жизни.");
            Debug.Log("OwnerCastBudget PASS, обновление перед залпом, резервы, отказ, тир и смена жизни.");
        }

        internal static void Run()
        {
            ShotArtwork.Prepare();
            int count=0;
            void Check(string model,int grade,float price,float strength,int level)
            {
                string id=OriginalWeaponIds.Runtime(model,grade);
                var definition=WeaponCatalog.Get(id);
                void Require(bool ok,string condition)
                {
                    if(!ok) throw new InvalidOperationException($"Проверка магии {id}: {condition}.");
                }
                Require(definition.CastFromHorn && !definition.UsesMagazine && definition.manaCost==price &&
                    definition.manaHealthCost==strength && definition.projectileSpeed>0,"данные двух запасов");
                Require(WeaponRigs.Get(id).rootEmitter && ShotArtwork.TryGet(id,out var artwork) &&
                    artwork.beam==(model=="mray"),"привязка эффекта");
                float structural=model switch {"eclipse" or "fireball"=>0,"lightning"=>50,"skybolt"=>30,_=>10};
                Require(definition.wallBlockDamage==structural,"урон разрушаемым блокам");
                if(structural>0)CheckBlock(definition);
                if(model=="mray")
                    Require(definition.continuousPreparation && Mathf.Approximately(definition.preparationSeconds,.6f) &&
                        Mathf.Approximately(definition.cooldown,1f/30),"одна подготовка на непрерывный луч");
                var caster=new ActorState {id="caster",owner="caster",player=true,connected=true,level="hub",
                    mana=100,weaponInventoryVersion=1,generation=1,progression=new CharacterProgression()};
                var item=DebugItems.Create(id,1);
                caster.inventory.Add(item);
                var rules=ProgressionCatalog.Original;
                if(model is "fireball" or "eclipse")CheckBlast(definition,grade,model=="fireball");
                if(model=="blades")
                {
                    Require(definition.pellets==5 && definition.damageType==DamageTypes.Blade &&
                        definition.damage==(grade==0?14:22) && definition.shotSpreadHalfAngleDegrees==3 &&
                        rules.WeaponImpact(caster.progression,id) is {knockback:5,stunSeconds:0} &&
                        ProjectileLaunch.SelectSpeed(definition,0)==42 && ProjectileLaunch.SelectSpeed(definition,1)==42,
                        "веер пяти лезвий с одной скоростью");
                }
                if(model is "telebul" or "udar")
                {
                    bool single=model=="telebul";
                    var source=ExportedContentCatalog.Load();
                    Require(source.CreateFormalItem("weapon:"+model,0,1).definition==id,"предмет без отдельного изображения грейда");
                    bool rejected=false;
                    try {source.CreateFormalItem("weapon:"+model,1,1);}
                    catch(InvalidOperationException) {rejected=true;}
                    Require(rejected,"несуществующий грейд");
                    var progress=new CharacterProgression();
                    var impact=rules.WeaponImpact(progress,id);
                    Require(impact.HasValue && impact.Value.knockback==(single?25f:15f) && impact.Value.stunSeconds==0 &&
                        definition.pellets==(single?1:5) && definition.damage==(single?15:28) &&
                        definition.damageType==DamageTypes.Physical,"удар без перков");
                    var receiver=new DamageReceiver(new PrototypeDamageRule());
                    var victim=new ActorState {id="target",actorType="pony",player=true,connected=true,level="hub",health=300};
                    var hit=new AttackEvent {id="impulse",attacker=caster.id,weapon=id,level="hub",weaponImpact=impact,endX=1};
                    Require(receiver.Apply(victim,hit,true) && victim.vx>0 && victim.stunRemaining==0,"направление удара");
                    var restored=StateJson.Copy(victim);
                    Require(!receiver.Apply(restored,hit,true) && restored.vx==victim.vx,"повтор импульса");
                    progress.skills["magic"]=1;
                    Require(Mathf.Approximately(rules.WeaponSkillDamageMultiplier(progress,id),1f),"чужая школа");
                    progress.skills["tele"]=1;
                    Require(Mathf.Approximately(rules.WeaponSkillDamageMultiplier(progress,id),1.05f),"навык телекинеза");
                    progress.perks["trauma_mana"]=4;
                    Require(rules.WeaponRequirement(progress,id)==WeaponRequirementFailure.MagicUnavailable,"травма рога");
                }
                if(level>1)
                {
                    Require(rules.WeaponRequirement(caster.progression,id)==WeaponRequirementFailure.Level,"ограничение уровня");
                    caster.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(level-1);
                }
                Require(WeaponInventory.Select(caster,item.id,out string reason),"выбор "+reason);
                Require(WeaponInventory.Selected(caster)?.weaponState!=null,"экземпляр для подтверждения хостом");
                foreach(var pose in new[]{"idle","run","crouch","climb"})
                foreach(int facing in new[]{1,-1})
                {
                    caster.facing=facing;caster.pose=pose;caster.poseTime=.14f;
                    caster.crouched=pose=="crouch";caster.climbing=pose=="climb";
                    var target=caster.BodyPosition+new Vector2(8*facing,3);
                    WeaponPose.Aim(caster,target);
                    var sample=WeaponPose.SampleRanged(caster);
                    Require(Vector2.Distance(sample.Muzzle,HornPose.Position(caster))<.0001f &&
                        Vector2.Dot(sample.Direction,(target-sample.Muzzle).normalized)>.9999f,"центр рога и направление "+pose);
                    var shot=new AttackEvent {id="cast",attacker=caster.id,sourceOwner=caster.owner,weapon=id,level=caster.level,
                        originX=sample.Muzzle.x,originY=sample.Muzzle.y,endX=target.x,endY=target.y,rangedPose=sample.Capture(caster,"world")};
                    RangedShotPreparation.ValidateOwner(shot,caster,"world",definition,new SmoothWeaponRecoilRule());
                    RangedShotPreparation.ValidateReceived(StateJson.Copy(shot),"world");
                }
                if(model=="fireball" && grade==0)CheckOwnerMana(caster,definition);
                var moving=StateJson.Copy(caster);
                ManaHealth.OwnerSpend(moving,3);
                Require(WeaponAmmunition.SpendHostShot(caster,definition,out reason) &&
                    caster.mana==100-price && caster.telekineticThrowManaSpent==price &&
                    ManaHealth.Current(caster.progression)==400-strength,"расход "+reason);
                Require(ManaHealth.AcceptLateDebit(moving,caster) && !ManaHealth.AcceptLateDebit(moving,caster) &&
                    moving.mana==100-price && moving.magicExertion==3 && ManaHealth.Current(moving.progression)==397-strength,
                    "позднее подтверждение, движение и повтор");
                var copy=StateJson.Copy(caster);
                Require(ManaHealth.Current(copy.progression)==400-strength,"сохранение запаса");
                copy.mana=100;
                Require(WeaponAmmunition.SpendHostShot(copy,definition,out _,true) &&
                    copy.mana==100-price && ManaHealth.Current(copy.progression)==400-strength,"тир");
                copy.mana=0;
                Require(!WeaponAmmunition.SpendHostShot(copy,definition,out _) &&
                    ManaHealth.Current(copy.progression)==400-strength,"отказ при пустой шкале");
                caster.mana=100;
                ManaHealth.Spend(caster.progression,400-strength*1.5);
                Require(!WeaponAmmunition.SpendHostShot(caster,definition,out _) && caster.mana==100 &&
                    caster.telekineticThrowManaSpent==price,"отказ при нехватке магической силы");
                caster.progression.perks["warlock"]=3;
                Require(WeaponAmmunition.SpendHostShot(caster,definition,out _) &&
                    Mathf.Abs(caster.mana-(100-price/2))<.001f && ManaHealth.Current(caster.progression)<.001f,
                    "скидка и последний заряд");
                count++;
            }
            Check("telebul",0,15,4,0);Check("udar",0,40,40,22);
            Check("mbul",0,5,2,2);Check("mbul",1,5,4,2);
            Check("blades",0,33,20,8);Check("blades",1,33,35,8);
            Check("fireball",0,50,40,12);Check("fireball",1,50,75,12);
            Check("lightning",0,40,30,10);Check("lightning",1,40,60,10);
            Check("mray",0,2.5f,1.5f,14);Check("mray",1,2.5f,2.5f,14);
            Check("eclipse",0,80,120,18);Check("eclipse",1,80,160,18);
            Check("skybolt",0,15,10,24);
            Debug.Log($"Магия с рога: проверено {count} вариантов.");
        }
    }
}
