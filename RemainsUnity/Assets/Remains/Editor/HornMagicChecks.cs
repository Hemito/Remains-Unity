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
                if(model=="mray")
                    Require(definition.continuousPreparation && Mathf.Approximately(definition.preparationSeconds,.6f) &&
                        Mathf.Approximately(definition.cooldown,1f/30),"одна подготовка на непрерывный луч");
                var caster=new ActorState {id="caster",owner="caster",player=true,connected=true,level="hub",
                    mana=100,weaponInventoryVersion=1,generation=1,progression=new CharacterProgression()};
                var item=DebugItems.Create(id,1);
                caster.inventory.Add(item);
                var rules=ProgressionCatalog.Original;
                Require(rules.WeaponRequirement(caster.progression,id)==WeaponRequirementFailure.Level,"ограничение уровня");
                caster.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(level-1);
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
            Check("mbul",0,5,2,2);Check("mbul",1,5,4,2);
            Check("lightning",0,40,30,10);Check("lightning",1,40,60,10);
            Check("mray",0,2.5f,1.5f,14);Check("mray",1,2.5f,2.5f,14);
            Check("eclipse",0,80,120,18);Check("eclipse",1,80,160,18);
            Check("skybolt",0,15,10,24);
            Debug.Log($"Магия с рога: проверено {count} вариантов.");
        }
    }
}
