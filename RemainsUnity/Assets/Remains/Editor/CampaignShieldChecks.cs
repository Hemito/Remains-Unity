using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Remains.Editor
{
    internal static class CampaignShieldChecks
    {
        public static void Run()
        {
            void Check(bool success,string phase)
            {
                if(!success)throw new InvalidOperationException("Щит пилота, "+phase);
            }
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();
            var actor=new ActorState {id="pilot",actorType="pony",player=true,connected=true,level="hub",
                health=500,progression=new CharacterProgression()};
            Check(!CampaignShield.Cast(actor) && KeyboardBindings.Defaults.KeyFor(PlayerBinding.Defend)==Key.C,"управление и лагерь");
            actor.level="thunder";actor.mana=37;
            Check(!CampaignShield.Cast(actor) && ManaHealth.Current(actor.progression)==400,"мало магии");
            actor.mana=100;ManaHealth.Spend(actor.progression,100);
            Check(!CampaignShield.Cast(actor) && actor.mana==100 && actor.magicExertion==0,"мало маны");
            ManaHealth.Restore(actor.progression,400);
            Check(CampaignShield.Cast(actor) && actor.mana==62.5f && ManaHealth.Current(actor.progression)==67 &&
                actor.shieldHealth==1000 && actor.shieldCooldown==60 && !CampaignShield.Cast(actor),
                $"заклинание {actor.mana} / {ManaHealth.Current(actor.progression)}, поле {actor.shieldHealth}, таймер {actor.shieldCooldown}");
            var rule=new TypeHitProtectionRule();
            float preview=rule.ResolveContact(actor,DamageTypes.Physical,90,"preview");
            Check(actor.shieldHealth==1000 && rule.ResolveAcceptedContact(actor,DamageTypes.Physical,90,"hit")==preview &&
                actor.shieldHealth==910,"подтверждение попадания");
            var loaded=Remains.Serialization.StateJson.Copy(actor);
            loaded.shieldHealth=0;
            Check(rule.ResolveContact(loaded,DamageTypes.Physical,90,"preview")>preview,"защита от попадания");
            ActorPose.CopyMotion(actor,loaded);
            CampaignShield.Advance(loaded,30);
            Check(loaded.shieldHealth==910 && loaded.shieldCooldown==30,"состояние владельца");
            rule.ResolveAcceptedContact(loaded,DamageTypes.Physical,800,"hit2");
            CampaignShield.Advance(loaded,10);
            Check(loaded.shieldHealth==50,"затухание");
            CampaignShield.Advance(loaded,20);
            loaded.progression.skills["science"]=ProgressionCatalog.Original.MaxSkillPoints("science");
            loaded.mana=100;ManaHealth.Restore(loaded.progression,400);
            Check(loaded.shieldHealth==0 && CampaignShield.Cast(loaded) && loaded.shieldHealth==2000,"Наука");
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Remains/Prefabs/Actors/pony.prefab");
            var field=prefab.GetComponentInChildren<ActorShield>(true);
            Check(field && field.Clip.Count==20 && new SerializedObject(prefab.GetComponent<PonyVisual>()).FindProperty("shield").objectReferenceValue==field &&
                AudioClipSource.Load("Original/Audio/mshit"),"поле, звук и ссылка");
            CampaignSuit.Transfer(loaded,"hub");
            Check(loaded.shieldHealth==0 && loaded.shieldCooldown==0,"снятие брони");
            Debug.Log("CampaignShield PASS, C, 1000/2000, расход 37.5/333, таймер 60 с, попадание, загрузка, снятие.");
        }
    }
}
