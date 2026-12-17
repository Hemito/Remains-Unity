using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Content
{
    // One plan per authoritative session. Only occupied levels advance their nests.
    public sealed class TrialNestPlan
    {
        readonly WorldState world;
        readonly Dictionary<string,int> parents=new(StringComparer.Ordinal);
        readonly CreatureCatalog catalog;

        public TrialNestPlan(WorldState world)
        {
            this.world=world;
            for(int i=0;i<world.actors.Count;i++)
            {
                var actor=world.actors[i];
                if(actor.actorType!="ebloat" || !WorldFactories.IsMainLevel(actor.level))continue;
                catalog??=CreatureCatalog.Load();
                world.factoryNests??=new();
                if(!world.factoryNests.TryGetValue(actor.level,out var nests))
                    world.factoryNests.Add(actor.level,nests=new());
                parents.Add(actor.id,i);
                if(!nests.TryGetValue(actor.id,out var nest))
                    nests.Add(actor.id,nest=new TrialNest {id=actor.id,type=actor.actorType,x=actor.x,y=actor.y,
                        floor=FactoryEnemyScaling.PlacementFloor(actor.id,actor.level)});
                if(TrialProgress.IsDefeatedEnemy(actor))nest.destroyed=true;
            }
            if(world.factoryNests!=null)catalog??=CreatureCatalog.Load();
            if(world.trials==null)return;
            foreach(var pair in world.trials)
            {
                var state=pair.Value;
                if(state.id is not ("ant_breeding" or "bloat_breeding"))continue;
                catalog??=CreatureCatalog.Load();
                // Also bind newly installed targets in worlds that visited the trial before nests existed.
                foreach(var target in state.remaining.Keys)
                {
                    var actor=world.Find(target);
                    if(actor==null || actor.actorType is not ("eant" or "ebloat"))continue;
                    parents.Add(target,world.actors.IndexOf(actor));
                    if(!state.nests.ContainsKey(target))
                        state.nests.Add(target,new TrialNest {id=target,type=actor.actorType,x=actor.x,y=actor.y,
                            floor=FactoryEnemyScaling.PlacementFloor(target,pair.Key)});
                }
            }
        }

        readonly HashSet<string> stepped=new(StringComparer.Ordinal);

        public bool StepFactories(IReadOnlyList<ActorState> players,Func<string,double> clock,Func<ActorState,bool> visible)
        {
            if(world.factoryNests==null)return false;
            stepped.Clear();
            bool changed=false;
            for(int i=0;i<players.Count;i++)
            {
                var player=players[i];
                if(!player.connected || !world.factoryNests.TryGetValue(player.level,out var group) || !stepped.Add(player.level))continue;
                changed|=AdvanceGroup(player.level,group,null,clock(player.level),visible);
            }
            return changed;
        }

        public bool Advance(string level,TrialProgress state,double now,Func<ActorState,bool> visible)=>
            AdvanceGroup(level,state.nests,state,now,visible);

        bool AdvanceGroup(string level,Dictionary<string,TrialNest> group,TrialProgress state,double now,Func<ActorState,bool> visible)
        {
            bool changed=false;
            foreach(var nest in group.Values)
                changed|=nest.Advance(state==null?nest.destroyed:!state.remaining.ContainsKey(nest.id),now,CanSee,Spawn);
            return changed;

            bool CanSee(TrialNest nest)
            {
                // Remote owners replace the object in its slot. Only reindex after removal or reordering.
                if(!parents.TryGetValue(nest.id,out int slot))return false;
                if(slot>=world.actors.Count || world.actors[slot].id!=nest.id)
                {
                    slot=world.actors.FindIndex(a=>a.id==nest.id);
                    if(slot<0)throw new InvalidOperationException("Исчезла незачтённая цель "+nest.id);
                    parents[nest.id]=slot;
                }
                var actor=world.actors[slot];
                return !actor.down && visible(actor);
            }
            string Spawn(TrialNest nest,int ordinal)
            {
                string local=nest.id.Substring(level.Length+1)+":child:"+ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                int hash=world.seed;
                foreach(char c in local)hash=unchecked(hash*31+c);
                var random=new Random(hash);
                bool ant=nest.type=="eant";
                double danger=FactoryEnemyScaling.Difficulty(level,nest.floor);
                string unit=ant?"ant":"bloat";
                if(!catalog.TryObject(unit,out var rule))throw new InvalidOperationException("Нет потомства гнезда "+nest.id+": "+unit);
                string type=!ant && danger<=3?"bloat0":catalog.ChooseStableVariant(rule,danger,random.Next());
                var entry=catalog.Require(type);
                var actor=entry.spawn.Create(new TrainingPlacement {id=local,type=type,facing=random.Next(2)==0?-1:1,
                    x=nest.x,y=nest.y+(ant?.8f:0)},level);
                actor.factoryEnemy=FactoryEnemyScaling.Roll(world.seed,actor.id,nest.floor,FactoryEnemyScaling.Unit,actor.health);
                actor.health=actor.factoryEnemy.maxHealth;
                if(entry.spawn.ReadInventory() is { } table)
                {
                    actor.inventory.AddRange(table.Generate(world.worldId,actor.id));
                    InventoryStacks.Consolidate(actor.inventory,actor.inventoryAliases);
                }
                world.actors.Add(actor);
                WorldChanges.Mark(world,actor);
                return actor.id;
            }
        }
    }
}
