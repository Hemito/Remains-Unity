using System;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class OrganHealthChecks
    {
        public static void RunBatch()
        {
            StimulantChecks.RunBatch();
            ActorTypes.Load();
            var actor=new ActorState {id="patient",player=true,connected=true,progression=new CharacterProgression()};
            var healer=new ActorState {id="helper",player=true,connected=true};
            OrganHealth.Damage(actor,"a",DamageTypes.Physical,"head",26);
            Check(actor.organs.head==148 && actor.progression.perks["trauma_head"]==1,"голова");
            var previous=StateJson.Copy(actor);
            actor.organs.head=actor.organs.legs=actor.organs.torso=1;
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            var pilot=new ActorState {id="pilot",player=true,connected=true,level="pis",health=500,
                progression=new CharacterProgression(),organs=new OrganHealth()};
            Check(receiver.ApplyContact(pilot,"shell",DamageTypes.Physical,240) &&
                !pilot.down && pilot.health>0 && pilot.health<500 && !pilot.organs.Injured,"Удар по броне аликорна");
            pilot.level="thunder";
            Check(receiver.ApplyContact(pilot,"bleed",DamageTypes.Bleed,10) &&
                !pilot.organs.Injured,"Защита крови в небе");
            pilot.level=CampaignFinal.Reactor;
            Check(!OrganHealth.Damage(pilot,"head",DamageTypes.Physical,"head",500) &&
                !pilot.organs.Injured,"Защита в реакторном отсеке");
            pilot.level="grave";
            OrganHealth.Damage(pilot,"after",DamageTypes.Physical,"head",26);
            Check(pilot.organs.head==148,"После снятия брони");
            Check(receiver.ApplyContact(actor,"b",DamageTypes.Physical,10) && actor.health==0 && actor.down &&
                actor.organs.Exhausted && OrganHealth.AcceptOwnerDamage(previous,actor),"нокдаун");
            InventoryStacks.Add(healer,SharedInventory.Create("heal",1));
            Check(HealingRules.Apply(healer,actor,false) && !actor.down && !actor.organs.Exhausted &&
                Math.Min(actor.organs.head,Math.Min(actor.organs.torso,actor.organs.legs))==15,"поднятие");
            actor.organs=new OrganHealth {head=110,legs=20,torso=80,blood=70};
            var world=new WorldState();
            world.actors.Add(actor);
            var random=new System.Random(5);
            var item=InventoryStacks.Add(actor,SharedInventory.Create("item:firstaid",1));
            bool Use()=>ProgressionItemUse.TryCommit(world,actor,item,"use:"+item.id,random);
            Check(!Use() && item.count==1,"требование медицины");
            actor.progression.skills["medic"]=20;
            Check(Use() && !Use() && actor.organs.legs==170 && actor.organs.head==110 && actor.organs.blood==70,"один орган");
            item=InventoryStacks.Add(actor,SharedInventory.Create("item:bloodpak",1));
            Check(Use() && actor.organs.blood==200,"кровь");
            item=InventoryStacks.Add(actor,SharedInventory.Create("item:potion_dskel",1));
            Check(Use() && ProgressionCatalog.Original.OrganDamageScale(actor.progression)==.95f,"алмазный скелет");
            var stale=StateJson.Copy(actor);
            stale.organs.head=200;
            stale.damageSequence++;
            Check(!OrganHealth.AcceptOwnerDamage(actor,stale),"самовольное лечение");
            actor.health=10;
            actor.organs.head=5;
            item=InventoryStacks.Add(actor,SharedInventory.Create("item:hydra",1));
            Check(Use() && actor.organs.head==25 && actor.health==30,"Гидра при применении");
            var state=actor.progression.stimulants;
            state.Advance(0,actor);
            Check(actor.hydraPulses==1,"пауза");
            state.Advance(2.5,actor);
            Check(actor.hydraPulses==3 && actor.organs.head==65,"пропуск кадров");
            state.Advance(12.5,actor);
            Check(actor.hydraPulses==15 && actor.organs.head==200 && state.effects[0].id=="post_hydra","окончание Гидры");
            Debug.Log("OrganHealth PASS");
        }

        private static void Check(bool success,string context)
        {
            if(!success) throw new InvalidOperationException("Проверка органов: "+context);
        }
    }
}
