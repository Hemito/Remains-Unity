using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Content
{
    // Precompute the roster on room preparation. The host publishes only the due wave.
    public sealed class TrialWavePlan
    {
        readonly string level;
        readonly RoomTrial trial;
        readonly NpcLayout[] waves;
        public bool Available {get;}

        public static TrialWavePlan Prepare(WorldState world,FactoryLevelRoot root)
        {
            var trial=root.Prepared.Trial;
            if(trial==null || trial.waves.Length==0)return null;
            var spawns=root.Objects.Where(p=>p.Source.Type=="remains:obj:enspawn").OrderBy(p=>p.Index).ToArray();
            if(spawns.Length==0)throw new InvalidOperationException($"Нет точек волн {trial.id}.");
            return new TrialWavePlan(world.seed,root.Prepared.Level,trial,spawns[0].Room.Cell.Floor,
                spawns.Select(p=>p.Position).ToArray(),root.Prepared.Grid.Layout,root);
        }

        public TrialWavePlan(int seed,string level,RoomTrial trial,int floor,Vector2[] points,FactoryLayout layout,FactoryLevelRoot root=null)
        {
            this.level=level;this.trial=trial;
            var catalog=CreatureCatalog.Load();
            waves=new NpcLayout[trial.waves.Length];
            var missing=new SortedSet<string>(StringComparer.Ordinal);
            for(int w=0;w<waves.Length;w++)
            {
                var wave=trial.waves[w];
                if(wave.units.Length==0 || points.Length==0 || w<waves.Length-1 && wave.seconds<=0)
                    throw new FormatException($"Испытание {level}/{trial.id}: неверная волна {w+1}, точек {points.Length}.");
                var actors=new List<ActorState>();
                var loot=new List<NpcLootBinding>();
                for(int n=0;n<wave.units.Length;n++)
                {
                    var unit=wave.units[n];
                    string local=FormattableString.Invariant($"0,0:wave:{w}:{n}");
                    var random=FactoryRandomEncounters.VariantRandom(layout,local);
                    string name=unit.type.Substring("remains:obj:".Length);
                    string type=null,reason=null;
                    if(catalog.TryObject(name,out var rule))
                    {
                        if(!string.IsNullOrEmpty(rule.variantRule))
                            type=unit.variant<0?CreatureCatalog.ChooseVariant(rule,FactoryEnemyScaling.Difficulty(level,floor),random,out reason):
                                CreatureCatalog.SelectVariant(rule,unit.variant,FactoryEnemyScaling.Difficulty(level,floor),random,out reason,null);
                        else if(unit.variant<0)type=catalog.ChooseStableVariant(rule,FactoryEnemyScaling.Difficulty(level,floor),(int)(random()*int.MaxValue));
                        else type=rule.actorTypes.SingleOrDefault(t=>catalog.Require(t).sourceId==name+unit.variant);
                    }
                    if(type==null)
                    {
                        missing.Add($"{name}/{unit.variant} {reason??catalog.GapReason(name)}");
                        continue;
                    }
                    var entry=catalog.Require(type);
                    // Location.waveSpawn reuses a random marker if a wave exceeds the point count.
                    var spawn=points[n<points.Length?n:(int)(random()*points.Length)];
                    var marker=new TrainingPlacement {id=local,type=type,facing=random()<.5?-1:1,x=spawn.x,y=spawn.y};
                    var actor=entry.spawn.Create(marker,level);
                    string kind=NpcCreatureBehaviours.Fixed(entry.family)?FactoryEnemyScaling.Turret:FactoryEnemyScaling.Unit;
                    actor.factoryEnemy=FactoryEnemyScaling.Roll(seed,actor.id,floor,kind,actor.health,unit.hero);
                    actor.health=actor.factoryEnemy.maxHealth;
                    FactoryEnemyScalingContent.GrantChampionLoot(actor);
                    actors.Add(actor);
                    var items=PowerArmorLoot.Items(root,entry,local,floor);
                    if(RoomActorPlacement.Inventory(entry.spawn,items,local) is { } table)loot.Add(new NpcLootBinding {actor=actor.id,table=table});
                }
                waves[w]=new NpcLayout {level=level,patch=level+":trial-wave-v1:"+w,actors=actors.ToArray(),loot=loot.ToArray()};
            }
            Available=missing.Count==0;
            if(!Available)Debug.LogWarning($"Испытание {level}/{trial.id}: запуск волн недоступен, нет участников: {string.Join(", ",missing)}.");
        }

        public bool Advance(WorldState world,TrialProgress state,double now)
        {
            if(!Available || !state.wavesStarted || state.completed || state.wavesRemaining==0 || now<state.nextWaveAt)return false;
            int index=waves.Length-state.wavesRemaining;
            if(state.id!=trial.id || index<0 || index>=waves.Length || world.trials[level]!=state)
                throw new InvalidOperationException($"Прогресс волн не соответствует {level}/{trial.id}.");
            var batch=waves[index];
            if(!NpcContentInstaller.Apply(world,batch))throw new InvalidOperationException("Повторная публикация "+batch.patch);
            foreach(var actor in batch.actors)
            {
                state.remaining.Add(actor.id,"unit");
                GriffonOrdnance.Register(world,actor);
            }
            state.wavesRemaining--;
            state.nextWaveAt=state.wavesRemaining==0?0:now+trial.waves[index].seconds;
            return true;
        }
    }
}
