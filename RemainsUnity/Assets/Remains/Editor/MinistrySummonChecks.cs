using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class MinistrySummonChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Призыв Мчави. "+detail);
        }

        public static void Run(WorldState source,string level=CampaignProgress.MinistryHall)
        {
            var fight=MinistryFight.At(level);
            var world=StateJson.Copy(source);
            var markers=FactoryContentSources.CreateTrialControls(world).MinistryMarkers[level];
            Check(markers?.Length==3 && markers.Distinct().Count()==3,"Точки в зале");
            var boss=world.Find(fight.Boss);
            var random=new System.Random(104);
            var damage=new DamageReceiver(new PrototypeDamageRule());
            var target=new ActorState{id="visitor",actorType="pony",player=true,connected=true,level=boss.level,
                health=100,Position=boss.Position+Vector2.right*1.6f};
            var mind=(boss.creature??=new NpcCreatureState()).necromancer=new NecromancerCombat();
            bool Step()=>MinistrySummons.Step(world,fight,markers);
            void Force()
            {
                mind.attackDelay=0;
                mind.phase=NecromancerCombat.Phase.Waiting;
                mind.Step(boss,target,1f/30,random,out _,out _);
            }
            void Wave(int n,string type,float hp,int size,int live)
            {
                Force();
                Check(mind.attacks==n && Step() && !Step(),"Публикация волны "+n);
                var state=fight.Summons(world);
                Check(state.children.Count==live && state.processed==n,"Лимит "+n);
                int i=0;
                foreach(string id in state.children.Skip(live-size))
                {
                    var child=world.Find(id);
                    float baseHealth=CreatureCatalog.Load().Require(type).spawn.InitialHealth;
                    Check(child.actorType==type && child.Position==markers[i++] && child.health==child.factoryEnemy.maxHealth &&
                        Mathf.Approximately(child.factoryEnemy.baseHealth,hp*baseHealth) && child.factoryEnemy.rolledChampion==0 &&
                        ProgressionCatalog.Original.DefeatExperience(child)==0 && child.inventory.Count==0,"Помощник "+id);
                    var hit=new AttackEvent{factoryEnemy=FactoryEnemyScaling.Capture(child.factoryEnemy),naturalAttackType=type};
                    Check(FactoryEnemyScaling.AttackFactor(hit)==.5f*FactoryEnemyScaling.NaturalDamageFactor(child.factoryEnemy.enemyLevel),
                        "Атака "+id);
                }
                world=StateJson.Copy(world);
                world.campaign.Validate();
                fight.Summons(world).Validate(fight);
                boss=world.Find(fight.Boss);
                mind=boss.creature.necromancer;
                Check(!Step(),"Повтор после загрузки "+n);
            }
            Force();
            Check(mind.attacks==0 && mind.phase==NecromancerCombat.Phase.Burst && !Step(),"Первая серия");
            Wave(1,"zombie7",.85f,3,3);
            Force();Wave(3,"zombie8",.75f,3,6);
            Force();Wave(5,"necros",.65f,0,6);
            foreach(string id in fight.Summons(world).children.Take(2))
                Check(damage.SelfDestruct(world.Find(id),id+":hit"),"Потеря помощника");
            Force();Wave(7,"zombie7",.85f,2,6);
            Check(damage.SelfDestruct(boss,"phase") && !boss.down && !Step(),"Переход между фазами");
            foreach(string id in fight.Summons(world).children)
                damage.SelfDestruct(world.Find(id),id+":hit");
            Check(mind.AdvanceRevival(3),"Подъём Мчави");
            Force();Wave(9,"zombie7",.85f,3,3);
            Force();Wave(11,"zombie8",.75f,3,6);
            foreach(string id in fight.Summons(world).children)
                damage.SelfDestruct(world.Find(id),id+":hit");
            Force();Wave(13,"necros",.65f,3,3);
            Force();Wave(15,"zombie9",.65f,3,6);
            Check(damage.SelfDestruct(boss,"final") && boss.down && Step() && !Step(),"Исчезновение после смерти Мчави");
            CreatureDeathLootIds.PrepareWorld(world);
            var children=world.actors.Where(a=>fight.Owns(a.id)).ToArray();
            foreach(var child in children)
            {
                child.owner="host";
                Check(child.down && ActorPresence.Hidden(child) && InventorySource.FromBody(child)==null &&
                    CreatureDeathLoot.PrepareSharedHost(world,child,true)==null,"Добыча "+child.id);
            }
            Check(children.Length==20,"Всего помощников "+children.Length);
            Debug.Log($"MinistrySummonChecks PASS {level}, 20 помощников, лимит 6, 8 волн, 2 фазы");
        }
    }
}
