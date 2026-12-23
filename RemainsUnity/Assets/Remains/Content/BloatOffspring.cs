using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Content
{
    // UnitBloat.dropLoot copies questId to both children before Probation.check.
    internal static class BloatOffspring
    {
        public static bool Record(WorldState world,TrialProgress state,string level,string id)
        {
            var parent=world.Find(id);
            if(parent==null || parent.level!=level || !TrialProgress.IsDefeatedEnemy(parent))return false;
            string type=parent.actorType switch
            {
                "bloat10"=>"bloat9","bloat9"=>"bloat8","bloat8"=>"bloat7","bloat7"=>null,
                _=>throw new InvalidOperationException("Неизвестный участник испытания "+id+" "+parent.actorType)
            };
            if(type==null)return true;
            var entry=CreatureCatalog.Load().Require(type);
            int floor=parent.factoryEnemy?.floor??throw new InvalidOperationException("Не задан этаж для "+id);
            var pair=new NpcLayout {level=level,patch=id+":split-v1",actors=new ActorState[2]};
            var loot=new List<NpcLootBinding>();
            for(int i=0;i<2;i++)
            {
                string key=id.Substring(level.Length+1)+":child"+i;
                var spawn=new TrainingPlacement {id=key,type=type,facing=i==0?-1:1,x=parent.x,y=parent.y};
                var child=entry.spawn.Create(spawn,level);
                child.factoryEnemy=FactoryEnemyScaling.Roll(world.seed,child.id,floor,FactoryEnemyScaling.Unit,child.health);
                child.health=child.factoryEnemy.maxHealth;
                pair.actors[i]=child;
                if(entry.spawn.ReadInventory() is { } table)loot.Add(new NpcLootBinding {actor=child.id,table=table});
            }
            pair.loot=loot.ToArray();
            if(!NpcContentInstaller.Apply(world,pair))
                throw new InvalidOperationException("Повторное деление при активной исходной цели "+id);
            foreach(var child in pair.actors)
            {
                state.remaining.Add(child.id,"unit");
                WorldChanges.Mark(world,child);
            }
            return true;
        }
    }
}
