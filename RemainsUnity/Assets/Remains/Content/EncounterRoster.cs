using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal static class EncounterRoster
    {
        internal static NpcLayout Prepare(WorldState world,CreatureCatalog catalog,string level,int floor,
            string type,string local,Vector2 point,Func<double> random,string patch)
        {
            var entry=catalog.Require(type);
            var actor=entry.spawn.Create(new TrainingPlacement {id=local,type=type,facing=random()<.5?-1:1,x=point.x,y=point.y},level);
            actor.factoryEnemy=FactoryEnemyScaling.Roll(world.seed,actor.id,floor,FactoryEnemyScaling.Unit,actor.health);
            actor.health=actor.factoryEnemy.maxHealth;
            var layout=new NpcLayout {patch=patch,level=level,actors=new[]{actor}};
            if(entry.spawn.ReadInventory() is { } loot)layout.loot=new[]{new NpcLootBinding {actor=actor.id,table=loot}};
            return layout;
        }
    }
}
