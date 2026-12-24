using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GutsyChecks
    {
        static void Check(bool ok,string info)
        {
            if(!ok)throw new InvalidOperationException("Защитник. "+info);
        }

        public static void CheckLevel(WorldState world,string level)
        {
            bool shop=level=="workshop";
            var ids=shop?new[]{"workshop:1,1:VxT3HPXitwgq6BDH","workshop:1,1:uZculF93qggkRJX1"}:
                new[]{"art:4,1:bNa4lX5kJlmP1n7T","art:6,0:KLF50EiN6MqO0wlp","art:6,0:PH3y0jMGtYlryUlo",
                    "art:6,0:QklO5S5d34jufJml","art:4,2:3GGjO5RHSxyqXL7a"};
            var room=FactoryContentSources.Require(world,level);
            var physics=room.GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var layout=RoomContentBatch.Read(room,level).npcs;
            var extra=layout.expansion;
            Check(extra!=null,"Нет обновления "+level);
            // v51 introduced the guards. The next local update adds guns only.
            var guns=shop?new[]{"workshop:1,2:turr1b"}:room.GetComponent<FactoryLevelRoot>().Objects
                .Where(o=>o.Source.Type=="remains:obj:cturret").Select(o=>o.Id).ToArray();
            Check(guns.Length==(shop?1:14) && extra.previousPatch==level+":base:factory-generated:creatures-v51" &&
                extra.additions.OrderBy(x=>x).SequenceEqual(guns.OrderBy(x=>x)) && extra.earlierVersions.Length>0,
                $"Обновление после защитников {extra.previousPatch}, установки {string.Join(",",extra.additions)}");
            var guarded=new WorldState {worldId=world.worldId,seed=world.seed};
            guarded.contentPatches.Add(extra.previousPatch);
            Check(NpcContentInstaller.Apply(guarded,layout) && guarded.actors.Count==guns.Length &&
                guns.All(id=>guarded.Find(id)!=null && guarded.Find(id).actorType==world.Find(id)?.actorType) &&
                !NpcContentInstaller.Apply(guarded,layout),"Повторное добавление защитников "+level);
            var guards=extra.earlierVersions[0];
            var expected=ids.Concat(guns).ToArray();
            Check(expected.OrderBy(x=>x).SequenceEqual(guards.additions.OrderBy(x=>x)),
                level+" добавлено "+string.Join(",",guards.additions));
            foreach(string id in ids)
            {
                var actor=world.Find(id);
                bool scorpion=id==ids[ids.Length-1] && !shop;
                Check(actor?.actorType==(scorpion?"scorp3":GutsyAttack.Defender) &&
                    actor.factoryEnemy?.baseHealth==(shop || scorpion?240:480),
                    $"{id} тип {actor?.actorType}, исходное здоровье {actor?.factoryEnemy?.baseHealth}");
                if(shop)Check(actor.facing==-1 && physics.stationaryWhenCalm.Contains(id),"Тихая охрана "+id);
                if(!scorpion)Check(actor.weapon=="weapon:roboplasma2:grade:0","Оружие "+id);
            }
            var old=new WorldState {worldId=world.worldId,seed=world.seed};
            old.contentPatches.Add(guards.previousPatch);
            Check(NpcContentInstaller.Apply(old,layout) && old.actors.Count==expected.Length && expected.All(id=>old.Find(id)!=null),
                "Обновление "+guards.previousPatch);
            var lost=old.Find(ids[0]);lost.health=0;lost.down=true;lost.inventory.Clear();
            var copy=StateJson.Copy(old);
            Check(!NpcContentInstaller.Apply(copy,layout) && copy.actors.Count==expected.Length &&
                copy.Find(lost.id) is {down:true,health:0} && copy.Find(lost.id).inventory.Count==0,"Возврат после гибели "+level);
            Debug.Log($"Охрана {level}: {expected.Length} новых противников, повторная загрузка без дублей.");
        }

        public static void CheckAttack(ActorState actor,RoomLayout room)
        {
            var random=new System.Random(3);
            var mind=new RaiderMind();
            RaiderIntent Step(float x)
            {
                mind.point=new Vector2(x,1);
                var result=new RaiderIntent();
                RaiderLegs.Attack(mind,ActorTypes.Get(actor.actorType).raider,RaiderAttacker.Ranged,actor,false,random,ref result);
                return result;
            }
            Check(Step(6).spit==null && mind.burst==0 && Step(5).spit==GutsyAttack.Flame && Step(8).spit==GutsyAttack.Flame &&
                Step(.5f).bodyHit==1,"Дистанции "+actor.actorType);
            mind.burst=25;
            Check(Step(3).spit==null,"Пауза в конце очереди");
            var gun=WeaponCatalog.Get(GutsyAttack.Flame);
            var target=new ActorState {id="target",health=100,connected=true,level=actor.level,x=3};
            var shot=CreatureSpells.Shot(actor,target,gun.id,room);
            Check(shot!=null && !CreatureSpells.Allows(target,gun.id) && CreatureSpells.Active(null,actor,gun.id),
                "Принадлежность огнемёта");
            RangedShotPreparation.ValidateOwner(shot,actor,"check",gun,null);
            Check(gun.magazineSize==90 && gun.reloadSeconds==1.5f && Mathf.Approximately(gun.damage,2.2f) &&
                GutsyAttack.DamageFactor(actor)==(actor.actorType==GutsyAttack.Defender?2:1),"Параметры огнемёта");
            var copy=actor.Copy();
            for(int i=0;i<gun.magazineSize;i++)GutsyAttack.Consume(copy,gun.magazineSize,gun.reloadSeconds);
            copy=StateJson.Copy(copy);
            Check(copy.creature is {flameSpent:0,flameReload:1.5f} && copy.revision==actor.revision+90 &&
                ActorVersion.CanPublishOwnerState(copy,actor),"Сохранение перезарядки");
            var before=copy.Copy();
            Check(!GutsyAttack.AdvanceReload(copy,1) && copy.creature.flameReload==.5f &&
                GutsyAttack.AdvanceReload(copy,.51f) && copy.creature.flameReload==0 &&
                ActorVersion.CanPublishOwnerState(copy,before) && !GutsyAttack.AdvanceReload(copy,.51f),
                "Одно оповещение при окончании перезарядки");
        }
    }
}
