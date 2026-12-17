using System;
using System.Linq;
using Remains.Domain;
using Remains.Content;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class ModuleChecks
    {
        private static void Check(bool success,string context)
        {
            if(!success) throw new InvalidOperationException(context);
        }
        public static void Run()
        {
            WeaponCatalog.Load();
            Anatomy.Load();
            var actor=new ActorState {player=true,connected=true,id="a",level="factory:0",health=0,down=true,
                organs=new OrganHealth {head=0},progression=new CharacterProgression()};
            Check(!Reanimation.TryRecover(actor),"Самоподъём без модуля.");
            actor.progression.installedModules.Add("item:mod_reanim");
            Check(Reanimation.TryRecover(actor) && !actor.down && !actor.organs.Exhausted &&
                actor.health==PlayerRadiation.HealthLimit(actor),"Самоподъём.");
            actor=StateJson.Copy(actor);
            actor.down=true;actor.health=0;
            Check(!Reanimation.Advance(actor,.25),"Лишняя публикация таймера внутри секунды.");
            Reanimation.Advance(actor,358.75);
            Check(!Reanimation.TryRecover(actor) && actor.progression.reanimationRemaining==1,"Перезарядка.");
            Reanimation.Advance(actor,1);
            Check(Reanimation.TryRecover(actor),"Повторный самоподъём.");
            var other=new ActorState {id="b",player=true,connected=true,health=0,down=true,level=actor.level,progression=new CharacterProgression()};
            var room=new RoomLayout {platforms=Array.Empty<RoomSurface>()};
            ActorTypes.Load();
            var catalog=ProgressionCatalog.Original;
            var hit=new AttackEvent {id="sample",attacker=actor.id,weapon="oldr"};
            Check(catalog.AttackArmorPiercing(actor.progression,hit)==null,"Эффект без модуля.");
            actor.progression.installedModules.Add("item:mod_target");
            int triggered=0;
            for(int i=0;i<256;i++)
            {
                hit.id="module-"+i;
                var value=catalog.AttackArmorPiercing(actor.progression,hit);
                Check(value==catalog.AttackArmorPiercing(actor.progression,hit),"Повторный расчёт модуля.");
                if(value==1000) triggered++;
            }
            Check(triggered>0 && triggered<256,"Вероятность эффекта модуля.");
            var progress=new RevivalProgress();
            Reanimation.Advance(actor,360);
            var team=new WorldState();
            team.actors.Add(actor);team.actors.Add(other);
            Check(progress.Step(actor,other,true,.01f,room) &&
                HealingRules.ApplyOnce(team,actor,other,false,null,"assist",room) && !other.down &&
                actor.progression.reanimationRemaining==360 && other.progression.reanimationRemaining==0,
                "Поднятие без аптечки.");
            var point=InventorySource.BodyBounds(other).center;
            Check(SatsTarget.UnderCursor(team.actors,actor,point)==other &&
                SatsTarget.UnderCursor(team.actors,actor,point+Vector2.right*100)==null &&
                TypeHitProtectionRule.BaseProtection(other)>=0,"Цель анализатора.");
            other.down=true;
            Check(SatsTarget.UnderCursor(team.actors,actor,point)==null,"Анализ недоступной цели.");
            other.down=false;
            actor.down=true;
            Check(!Reanimation.TryRecover(actor),"Двойная трата заряда.");
            actor.down=false;other.down=true;other.health=0;
            progress.Reset();
            InventoryStacks.Add(actor,SharedInventory.Create("heal",1));
            Check(!progress.Step(actor,other,true,.01f,room) && progress.Step(actor,other,true,1.5f,room) &&
                HealingRules.ApplyOnce(team,actor,other,false,null,"medkit",room) && !other.down &&
                InventoryJournal.Count(actor,"heal")==0 && actor.progression.reanimationRemaining==360,"Обычная помощь на перезарядке.");
            var world=new WorldState {seed=104,mechanismVersion=1};
            try
            {
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                FactoryContentSources.Prepare(world,actor.level);
                var layout=RoomPhysicalContent.Read(FactoryContentSources.Require(world,actor.level),actor.level);
                world.containers.AddRange(layout.containers);
                Check(FactoryContainerLoot.InstallMetal(world,layout) && !FactoryContainerLoot.InstallMetal(world,layout),"Повторная генерация.");
                var finds=world.containers.SelectMany(c=>c.items).Where(i=>i.requiredLootItem==FactoryContainerLoot.Detector).ToArray();
                Check(finds.Length>0 && finds.Select(i=>i.id).Distinct().Count()==finds.Length,"Общие находки.");
                var loot=StateJson.Copy(finds[0]);
                var box=new ContainerState {id="test",level=actor.level,x=actor.x,y=actor.y};
                box.items.Add(loot);
                var shared=new WorldState();
                shared.containers.Add(box);shared.actors.Add(actor);shared.actors.Add(other);
                var service=new SharedInventory(shared);
                Check(!ContainerAccess.VisibleTo(actor,loot) && !service.PrepareClaim("hidden",box.id,loot.id,actor),"Видимость без модуля.");
                actor.progression.installedModules.Add(FactoryContainerLoot.Detector);
                other.progression.installedModules.Add(FactoryContainerLoot.Detector);
                Check(ContainerAccess.VisibleTo(actor,loot) && ContainerAccess.VisibleTo(other,loot) &&
                    service.PrepareClaim("first",box.id,loot.id,actor) && !service.PrepareClaim("second",box.id,loot.id,other),"Общий подбор.");
                service.CommitGrant(shared.pendingGrants.Single());
                Check(actor.inventory.Single(i=>i.definition==loot.definition).requiredLootItem==null,"Ограничение осталось после подбора.");
                Debug.Log($"ModuleChecks PASS finds={finds.Length}");
            }
            finally {FactoryContentSources.Clear();}
        }
    }
}
