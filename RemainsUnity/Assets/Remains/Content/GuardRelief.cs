using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // rooms_mtn has three enspawn points, all in the room of maneStory1.
    internal sealed class GuardRelief
    {
        const string Level="mtn";
        readonly Rect bounds;
        readonly string[] boxes;
        readonly List<string> guards=new();
        readonly HashSet<string> called=new(StringComparer.Ordinal);
        readonly NpcLayout[] roster;
        int next;
        internal int Capacity=>roster.Length;

        // Land.setLocDif: biom 3, difficulty 17, tipEnemy 3..5 with a 10% override to 6.
        internal static int Count(Func<double> random)
        {
            int type=3+(int)(random()*3);
            if(random()<.1)type=6;
            if(type!=5)return 2+(int)(random()*3);
            return random()>.4?1+(int)(random()*3):0;
        }

        internal static GuardRelief Prepare(WorldState world,FactoryLevelRoot root,GuardGripPlan plan,string[] boxes,Func<double> budget)
        {
            var points=root.Objects.Where(p=>p.Source.Type=="remains:obj:enspawn").OrderBy(p=>p.Index).ToArray();
            if(points.Length!=3 || points.Any(p=>p.Room!=points[0].Room))
                throw new InvalidOperationException($"Подкрепление МТН, ожидались три точки в одном зале, получено {points.Length}.");
            return new GuardRelief(world,root,plan,boxes,points,Count(budget));
        }

        GuardRelief(WorldState world,FactoryLevelRoot root,GuardGripPlan plan,string[] boxes,FactoryPlacedObject[] points,int capacity)
        {
            this.boxes=boxes;
            var first=points[0];
            bounds=root.Prepared.Physics.BoundsAt(first.Position);
            foreach(var p in root.Objects.Where(p=>p.Room==first.Room && GuardTelekinesis.Guard(world.Find(p.Id))).OrderBy(p=>p.Index))
                guards.Add(p.Id);
            roster=new NpcLayout[capacity];
            var catalog=CreatureCatalog.Load();
            for(int i=0;i<roster.Length;i++)
            {
                string local=first.Id.Substring(Level.Length+1)+":alarm:"+i;
                var random=FactoryRandomEncounters.VariantRandom(root,local);
                var pos=points[(int)(random()*points.Length)].Position;
                string type="alicorn"+(1+(int)(random()*3));
                var entry=catalog.Require(type);
                var actor=entry.spawn.Create(new TrainingPlacement {id=local,type=type,facing=random()<.5?-1:1,x=pos.x,y=pos.y},Level);
                actor.factoryEnemy=FactoryEnemyScaling.Roll(world.seed,actor.id,first.Room.Cell.Floor,FactoryEnemyScaling.Unit,actor.health);
                actor.health=actor.factoryEnemy.maxHealth;
                actor.creature??=new NpcCreatureState();
                actor.creature.alicorn=new AlicornCombat {arrival=1};
                var layout=new NpcLayout {level=Level,actors=new[]{actor}};
                if(entry.spawn.ReadInventory() is {} loot)layout.loot=new[]{new NpcLootBinding {actor=actor.id,table=loot}};
                roster[i]=layout;
                string prefix=actor.id+":caller:";
                string receipt=world.contentPatches.SingleOrDefault(p=>p.StartsWith(prefix,StringComparison.Ordinal));
                if(receipt==null)continue;
                called.Add(receipt.Substring(prefix.Length));
                next=i+1;
                if(world.Find(actor.id)!=null)Register(plan,actor.id);
            }
        }

        void Register(GuardGripPlan plan,string id)
        {
            guards.Add(id);
            plan.Add(Level,id,boxes);
        }

        internal bool Step(WorldState world,GuardGripPlan plan,IReadOnlyList<ActorState> players,Func<string,bool> paused)
        {
            if(next>=roster.Length)return false;
            bool present=false;
            foreach(var player in players)
                if(player.connected && player.level==Level && bounds.Contains(player.Position)){present=true;break;}
            if(!present || paused(Level))return false;
            for(int i=0;i<guards.Count;i++)
            {
                string id=guards[i];
                if(called.Contains(id))continue;
                var caller=world.Find(id);
                if(caller==null || caller.down || caller.creature?.alicorn?.alertTicks!=-1 ||
                    caller.creature.holdingField || !string.IsNullOrEmpty(caller.creature.dormantUntil) ||
                    caller.level!=Level || !bounds.Contains(caller.Position))continue;
                var batch=roster[next];
                var guard=batch.actors[0];
                batch.patch=guard.id+":caller:"+id;
                if(!NpcContentInstaller.Apply(world,batch))throw new InvalidOperationException("Повтор вызова охраны "+batch.patch);
                next++;
                called.Add(id);
                Register(plan,guard.id);
                var reinforcement=world.Find(guard.id);
                var memory=reinforcement.perception;
                memory.securityAlert=memory.hasKnownPosition=true;
                memory.remainingSeconds=ActorTypes.Get(guard.actorType).perception.memorySeconds;
                memory.knownX=caller.perception.knownX;
                memory.knownY=caller.perception.knownY;
                WorldChanges.Mark(world,reinforcement);
                return true;
            }
            return false;
        }
    }
}
