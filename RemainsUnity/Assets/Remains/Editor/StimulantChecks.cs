using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class StimulantChecks
    {
        public static void RunBatch()
        {
            WeaponCatalog.Load();
            var catalog=ProgressionCatalog.Original;
            var world=new WorldState();
            var actor=new ActorState {id="user",player=true,progression=new CharacterProgression()};
            world.actors.Add(actor);
            var random=new System.Random(10);
            void Use(string id)
            {
                var item=InventoryStacks.Add(actor,SharedInventory.Create("item:"+id,1));
                string transaction="skill-book:"+item.id;
                Check(new StandardItemActions().Action(item)==StandardItemActions.Consume &&
                    ProgressionItemUse.TryCommit(world,actor,item,transaction,random) &&
                    !ProgressionItemUse.TryCommit(world,actor,item,transaction,random) &&
                    InventoryStacks.Find(actor,item.id)==null,id);
            }
            Use("mint");
            Check(LockSkillRules.SuccessChance(LockSkillRules.Mechanical,2,1,actor.progression)==.50,"взлом");
            Use("pmint");
            Check(actor.progression.stimulants.effects.Single().id=="pmint","замена");
            Use("dash");
            Check(Mathf.Approximately(catalog.RunSpeedMultiplier(actor.progression),1.3f),"скорость");
            WorldChanges.Clear(world);
            var revision=actor.revision;
            Check(!SessionLevelTime.AdvanceEffects(world,actor,.25) && WorldChanges.IsMarked(world,actor) &&
                actor.revision==revision && actor.progression.stimulants.effects.Single(e=>e.id=="dash").seconds==179.75,
                "дробная часть времени эффекта должна попасть в снимок без новой ревизии");
            Check(SessionLevelTime.AdvanceEffects(world,actor,178.75),"переход через целую секунду");
            world=StateJson.Copy(world);
            actor=world.actors.Single();
            var entered=PlayerWorldEntry.Reconcile(new WorldState(),new ActorState {id="return",player=true,connected=false,
                character=actor.character,level="factory:0"},actor,out _);
            Check(entered.progression.stimulants.effects.Single(e=>e.id=="dash").seconds==1 &&
                entered.progression.stimulants.dependence["post_mint"]>=28 &&
                !ReferenceEquals(entered.progression.stimulants,actor.progression.stimulants),"переход между мирами");
            var state=actor.progression.stimulants;
            Check(state.effects.All(e=>e.seconds==1) && state.dependence["post_mint"]>=28,"сохранение");
            state.Advance(0);
            state.Advance(1.5);
            Check(state.effects.All(e=>e.seconds==119.5) && catalog.LegTraumaMotion(actor.progression).walk==.9f,"отмена");
            state.Advance(120);
            Check(state.effects.Count==0,"окончание");
            actor.progression.perks["fightstim"]=1;
            actor.progression.perks["longtime"]=1;
            state.dependence["post_dash"]=499;
            Use("ultradash");
            state=actor.progression.stimulants;
            Check(state.effects.Single().seconds==360 && state.dependence["post_dash"] is >=512 and <=525 &&
                catalog.RunSpeedMultiplier(actor.progression)==1.6f,"перки");
            state.Advance(360);
            state.Advance(1000);
            Check(state.effects.Single().persistent && state.effects.Single().rank==3,"зависимость");
            WorldChanges.Clear(world);
            Check(!SessionLevelTime.AdvanceEffects(world,actor,.25) && !WorldChanges.IsMarked(world,actor),
                "бессрочный эффект не меняет снимок");
            Use("rage");Use("medx");Use("stampede");
            Check(!actor.progression.stimulants.effects.Any(e=>e.id is "rage" or "medx") &&
                catalog.DamageProtection(actor.progression).multiplier==.7f,"несовместимость");
            Use("buck");
            Check(PlayerRadiation.FullHealth(actor)==135 && catalog.StaminaMultipliers(actor.progression).cost==.35f,"выносливость");
            Use("detoxin");
            Check(actor.progression.stimulants.effects.All(e=>e.persistent) && actor.progression.stimulants.dependence["post_dash"]<512,
                "детоксикация");
            Check(Stimulants.Stage(99)==0 && Stimulants.Stage(100)==1 && Stimulants.Stage(250)==2 && Stimulants.Stage(500)==3,"пороги");
            var buyer=new CharacterProgression {perkPoints=2,skills={["medic"]=20,["survival"]=20},experience=1000000};
            Check(catalog.BuyPerk(buyer,"longtime") && catalog.BuyPerk(buyer,"fightstim"),"покупка");
            Debug.Log("Stimulants PASS");
        }

        private static void Check(bool success,string context)
        {
            if(!success) throw new InvalidOperationException("Стимуляторы: "+context);
        }
    }
}
