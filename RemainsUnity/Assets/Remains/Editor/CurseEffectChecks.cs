using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CurseEffectChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Проклятие Мчави. "+detail);
        }

        static void Purify(ActorState actor)
        {
            var random=new System.Random(27);
            PsychicEffects.Apply(actor,"horror",3);
            PsychicEffects.Apply(actor,"disorient");
            PsychicEffects.Apply(actor,"vote");
            CurseEffects.Apply(actor,"curse");
            var saved=StateJson.Copy(actor.progression);
            saved.stimulants.Validate();
            saved.stimulants.Advance(3600);
            Check(saved.stimulants.effects.Single().id=="curse" && ProgressionCatalog.Original.SelfHealingMultiplier(saved)==0 &&
                !Stimulants.Use(saved,"item:detoxin",random),"Бессрочное проклятие после загрузки");
            var progress=actor.progression;
            Check(Stimulants.Use(progress,"potion_infra",random) &&
                ProgressionCatalog.Original.TryDrinkProgressionPotion(progress,"item:potion_purif",random) &&
                Stimulants.Add(progress,"infravis")==1 && progress.stimulants.effects.Count==1 &&
                ProgressionCatalog.Original.SelfHealingMultiplier(progress)>0,"Очищение и инфразрение");
            progress.stimulants.Validate();
            Check(CraftingCatalog.Load().Find("item:s_potion_purif")?.output=="item:potion_purif" &&
                DroppedItemShapeCatalog.Require("item:potion_purif")!=null,"Рецепт и форма зелья");
        }

        public static void Run()
        {
            var actor=new ActorState {id="visitor",player=true,connected=true};
            var catalog=ProgressionCatalog.Original;
            foreach(string id in new[]{"weak","antil","stupor","fetter","pinkcloud","sacrifice","relat"})
                CurseEffects.Apply(actor,id);
            var effects=actor.progression.stimulants;
            effects.Validate();
            Purify(StateJson.Copy(actor));
            Check(effects.effects.Count==7 && effects.effects.All(e=>!StimulantCatalog.Original.Get(e.id).Detoxable),"виды");
            Check(TravelRules.Rejection(actor,actor.level,"hub",0,0)==TravelNotice.Unavailable &&
                new TravelPoint{level=actor.level}.Rejection(actor)==TravelNotice.Unavailable,"выход в оковах");
            Check(actor.stamina==0 && catalog.StaminaMultipliers(actor.progression).recovery==0 &&
                catalog.RunSpeedMultiplier(actor.progression)==.5f && catalog.SelfHealingMultiplier(actor.progression)==0 &&
                Stimulants.Scale(actor.progression,"spellDamageScale")==.7f && Stimulants.Scale(actor.progression,"meleeDamageScale")==.7f,"силы");
            actor.x=3;
            Check(CurseEffects.Pull(actor,.03f).x<0,"оковы");
            actor.x=10;
            Check(CurseEffects.Pull(actor,.03f)==Vector2.zero && effects.effects.Single(e=>e.id=="fetter").tether.x==10,"перенос");
            var earlier=new ActorState {id="target",health=100,actorType="zombie7",anatomy="zombie7"};
            var later=StateJson.Copy(earlier);
            var receiver=new DamageReceiver(new PrototypeDamageRule()) {ReflectsDamage=id=>id==actor.id};
            var attack=new AttackEvent {id="shot",level=actor.level,attacker=actor.id,weapon="pistol",
                sourcePlayer=true,originX=-2,originY=.6f,endX=1,endY=.6f,radius=.05f};
            Check(receiver.Apply(later,attack,true) && later.health<earlier.health && later.curseHit!=null &&
                !receiver.Apply(later,attack,true),"попадание и дубль");
            var shot=CurseEffects.TakeHit(later);
            Check(shot!=null && CurseEffects.TakeHit(later)==null,"Повторное принятие отражённого удара");
            Check(CurseEffects.Reflect(actor,later,shot,earlier) && !CurseEffects.Reflect(actor,later,shot,later) &&
                actor.curseDamage.Count==2 && Mathf.Abs(actor.curseDamage[1].amount-(earlier.health-later.health)*.2f)<.001f,"возврат и повторная доставка");
            var owner=StateJson.Copy(actor);
            int hits=0;
            Check(CurseEffects.Receive(owner,(a,id,type,amount)=>{a.resolvedAttacks.Add(id);hits++;return true;}) && hits==2,"контакты");
            CurseEffects.Acknowledge(actor,owner);
            Check(owner.curseDamage==null,"подтверждение");
            owner.progression.stimulants.Advance(9.8,owner);
            actor=StateJson.Copy(owner);
            effects=actor.progression.stimulants;
            effects.Validate();
            Check(actor.curseDamage.Count==9 && !CurseEffects.Fettered(actor),"9 секунд");
            effects.Advance(.05,actor);
            Check(actor.curseDamage.Count==10 && actor.curseDamage[9].type==DamageTypes.Internal &&
                actor.curseDamage[9].amount==PlayerRadiation.FullHealth(actor)/2,"жертва за 5 кадров");
            effects.Advance(12,actor);
            Check(actor.curseDamage.Count==15 && actor.curseDamage.Count(d=>d.type==DamageTypes.Pink && d.amount==20)==14 &&
                effects.effects.Count==0 && catalog.SelfHealingMultiplier(actor.progression)>0,"остаток после загрузки");
            Debug.Log("CurseEffects PASS: 7 видов, 15 импульсов, оковы, жертва, возврат, загрузка.");
        }
    }
}
