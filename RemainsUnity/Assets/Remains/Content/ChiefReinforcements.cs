using System;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // One finite roster per room. Every reinforcement has a persistent ID and world patch.
    public sealed class ChiefReinforcements
    {
        readonly string level,parent;
        readonly NpcLayout[] roster;
        readonly bool drones;
        int next,observedDamage;

        // UnitBossRaider.tr starts at 1 (carbine); only tr=2 selects the flamer.
        internal static bool UsesDrones(FactoryPlacedObject boss)
        {
            if(!boss.Source.Params.TryGetValue("tr",out var variant) || variant=="1")return true;
            if(variant=="2")return false;
            throw new FormatException($"Неизвестный вариант главаря {boss.Id}, tr={variant}.");
        }

        internal static ChiefReinforcements Prepare(WorldState world,FactoryLevelRoot root)
        {
            string parent=ChiefCombat.Encounter(root.Prepared.Level);
            if(parent==null || world.campaign==null)return null;
            var boss=root.Objects.SingleOrDefault(p=>p.Id==parent);
            if(boss==null)throw new InvalidOperationException("В комнате главаря нет "+parent);
            return new ChiefReinforcements(world,root,boss);
        }

        ChiefReinforcements(WorldState world,FactoryLevelRoot root,FactoryPlacedObject boss)
        {
            level=root.Prepared.Level;parent=boss.Id;drones=UsesDrones(boss);
            // Reloading after a hit that crossed several thresholds is not a second hit.
            observedDamage=world.Find(parent)?.damageSequence??0;
            var points=root.Objects.Where(p=>p.Room==boss.Room && p.Source.Type=="remains:obj:enspawn")
                .OrderBy(p=>p.Index).Select(p=>p.Position).ToArray();
            // UnitBossRaider.damage проверяет четверти здоровья. Location.enemySpawn
            // отдельно ограничивает число вызовов параметром kolspawn конкретной комнаты.
            int limit=ChiefCombat.MaxDrones;
            if(!drones && (!boss.Room.Template.Options.TryGetValue("kolspawn",out var count) ||
                !int.TryParse(count,out limit) || limit<0 || limit>4))
                throw new InvalidOperationException($"Подкрепление {parent}: неверный kolspawn в {boss.Room.Template.Template}.");
            if(!drones && points.Length!=2)throw new InvalidOperationException($"Подкрепление {parent}: точек появления {points.Length} вместо двух.");
            var catalog=CreatureCatalog.Load();
            if(!catalog.TryObject("raider",out var rule))throw new InvalidOperationException("Нет правила рейдеров для "+parent);
            int floor=boss.Room.Cell.Floor;
            roster=new NpcLayout[limit];
            for(int i=0;i<roster.Length;i++)
            {
                string local=parent.Substring(level.Length+1)+":reinforcement:"+i;
                var random=FactoryRandomEncounters.VariantRandom(root,local);
                var point=drones?boss.Position:points[(int)(random()*points.Length)];
                string type="vortex";
                if(!drones)
                {
                    type=CreatureCatalog.ChooseVariant(rule,FactoryEnemyScaling.Difficulty(level,floor),random,out string reason);
                    if(type==null)throw new InvalidOperationException($"Не выбрано подкрепление {local}: {reason}");
                }
                var layout=EncounterRoster.Prepare(world,catalog,level,floor,type,local,point,random,parent+":support-v1:"+i);
                roster[i]=layout;
                if(world.contentPatches.Contains(layout.patch))next=i+1;
            }
        }

        public bool Step(WorldState world)
        {
            if(next>=roster.Length)return false;
            var boss=world.Find(parent);
            if(boss==null || boss.level!=level || boss.actorType!=(drones?ChiefCombat.Carbine:ChiefCombat.Flamer))return false;
            if(drones)
            {
                if(boss.down || boss.creature?.chief==null || boss.creature.chief.drones<=next)return false;
                roster[next].actors[0].Position=boss.Position+Vector2.up;
            }
            else
            {
                if(observedDamage==boss.damageSequence)return false;
                observedDamage=boss.damageSequence;
                float max=boss.factoryEnemy.maxHealth;
                if(max<=0 || Mathf.FloorToInt((max-boss.health)*4/max)<=next)return false;
            }
            var batch=roster[next];
            bool added=NpcContentInstaller.Apply(world,batch);
            next++;
            if(!added)return false;
            var reinforcement=world.Find(batch.actors[0].id);
            if(!drones && boss.target!=null && world.Find(boss.target) is { } target && target.level==level)
            {
                reinforcement.perception.securityAlert=true;
                reinforcement.perception.hasKnownPosition=true;
                reinforcement.perception.remainingSeconds=ActorTypes.Get(reinforcement.actorType).perception.memorySeconds;
                reinforcement.perception.knownX=target.x;reinforcement.perception.knownY=target.y;
            }
            WorldChanges.Mark(world,reinforcement);
            return true;
        }
    }
}
