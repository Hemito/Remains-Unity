using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitBossNecr.spawn. Владелец ведёт чередование атак, хост принимает каждый призыв один раз.
    [Serializable]
    public sealed class MinistrySummons
    {
        public const float AttackScale=.5f; // globalDif 2
        public static bool IsChild(string id)=>MinistryFight.Story.Owns(id) || MinistryFight.Practice.Owns(id);
        public int processed;
        public List<string> children=new();

        public void Validate()=>Validate(MinistryFight.Story);
        internal void Validate(MinistryFight fight)
        {
            if(processed<1 || processed%2!=1 || children==null || children.Count>6 ||
                children.Exists(id=>!fight.Owns(id)) || new HashSet<string>(children).Count!=children.Count)
                throw new System.IO.InvalidDataException("Повреждён список призванных помощников Мчави.");
        }

        internal static bool Step(WorldState world,MinistryFight fight,Vector2[] points)
        {
            var boss=world.Find(fight.Boss);
            if(boss==null || world.campaign==null)return false;
            ref var state=ref fight.Summons(world);
            if(boss.down || boss.health<=0)return state?.Dismiss(world,fight)==true;
            var mind=boss.creature?.necromancer;
            if(mind==null || mind.invocation<1 || mind.invocation<=(state?.processed??0) ||
                !NecromancerCombat.Active(world.campaign,boss))return false;
            if(mind.invocation>mind.attacks || mind.invocation%2!=1 ||
                mind.invocationKind!=mind.invocation%6 && !(boss.creature.secondPhase && mind.invocationKind==mind.invocation%8))
                throw new InvalidOperationException($"Некорректный призыв {boss.id}, атака {mind.attacks}, вызов {mind.invocation}/{mind.invocationKind}.");
            state??=new MinistrySummons();
            state.Spawn(world,boss,points,mind.invocation,mind.invocationKind);
            return true;
        }

        void Spawn(WorldState world,ActorState boss,Vector2[] points,int number,int kind)
        {
            (string type,float hp)=kind switch
            {
                1=>("zombie7",.85f),
                3=>("zombie8",.75f),
                5=>("necros",.65f),
                7=>("zombie9",.65f),
                _=>throw new InvalidOperationException($"Неизвестный тип призыва {boss.id}/{kind}.")
            };
            children.RemoveAll(id=>world.Find(id) is not {down:false,health:>0});
            int count=Math.Min(3,6-children.Count);
            if(count>0)
            {
                string key=boss.id+":reinforcement:"+number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var group=new NpcLayout{level=boss.level,patch=key,actors=new ActorState[count]};
                var spawn=CreatureCatalog.Load().Require(type).spawn;
                var target=boss.target==null?null:world.Find(boss.target);
                for(int i=0;i<count;i++)
                {
                    var point=points[i];
                    var placement=new TrainingPlacement{id=key.Substring(boss.level.Length+1)+":"+i,type=type,
                        facing=boss.facing,x=point.x,y=point.y};
                    var child=spawn.Create(placement,boss.level);
                    child.factoryEnemy=FactoryEnemyScaling.Roll(world.seed,child.id,boss.factoryEnemy.floor,FactoryEnemyScaling.Unit,child.health*hp,0);
                    child.health=child.factoryEnemy.maxHealth;
                    child.perception.securityAlert=true;
                    if(target!=null && target.level==boss.level)
                    {
                        child.perception.hasKnownPosition=true;
                        child.perception.remainingSeconds=ActorTypes.Get(type).perception.memorySeconds;
                        child.perception.knownX=target.x;
                        child.perception.knownY=target.y;
                    }
                    group.actors[i]=child;
                }
                if(!NpcContentInstaller.Apply(world,group))throw new InvalidOperationException("Повторная группа "+key);
                foreach(var child in group.actors)
                {
                    children.Add(child.id);
                    WorldChanges.Mark(world,world.Find(child.id));
                }
            }
            processed=number;
        }

        bool Dismiss(WorldState world,MinistryFight fight)
        {
            if(children.Count==0)return false;
            var damage=new DamageReceiver(new PrototypeDamageRule());
            foreach(string id in children)
            {
                if(!fight.Owns(id))throw new InvalidOperationException("Чужой NPC в группе Мчави "+id);
                var unit=world.Find(id);
                if(!damage.SelfDestruct(unit,id+":dismiss"))continue;
                unit.generation++;
                unit.owner=null;
                WorldChanges.Mark(world,unit);
            }
            children.Clear();
            return true;
        }
    }
}
