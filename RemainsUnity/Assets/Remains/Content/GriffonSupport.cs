using System;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // UnitRaider.emit: acquire an enemy, create one vortex, wait at least 300 ticks until a new contact.
    public sealed class GriffonSupport
    {
        public const string Trial="grav";
        readonly string level,parent;
        readonly NpcLayout[] roster;

        internal GriffonSupport(FactoryLevelRoot root,int seed)
        {
            level=root.Prepared.Level;
            var point=root.Objects.Single(p=>p.Source.Type=="remains:obj:merc" && p.Source.Params.ContainsKey("emit"));
            parent=point.Id;
            if(point.Source.Params["emit"]!="3" || point.Source.Params["tr"]!="3" || point.Source.Params["weap"]!="antidrak")
                throw new FormatException("Неизвестный вызов подкрепления "+parent);
            var entry=CreatureCatalog.Load().Require("vortex");
            roster=new NpcLayout[3];
            for(int i=0;i<roster.Length;i++)
            {
                string key=parent.Substring(level.Length+1)+":emit:"+i;
                var spawn=new TrainingPlacement{id=key,type=entry.actorType,facing=1,x=point.Position.x,y=point.Position.y};
                var drone=entry.spawn.Create(spawn,level);
                drone.factoryEnemy=FactoryEnemyScaling.Roll(seed,drone.id,point.Room.Cell.Floor,FactoryEnemyScaling.Unit,drone.health);
                drone.health=drone.factoryEnemy.maxHealth;
                var layout=new NpcLayout {patch=parent+":vortex-v1:"+i,level=level,actors=new[]{drone}};
                if(entry.spawn.ReadInventory() is {} loot)layout.loot=new[]{new NpcLootBinding {actor=drone.id,table=loot}};
                roster[i]=layout;
            }
        }

        internal bool Step(WorldState world,double now)
        {
            var progress=world.trials[level];
            if(progress.completed || progress.support?.emitted>=roster.Length)return false;
            var actor=world.Find(parent);
            if(actor==null || actor.down || actor.health<=0 || actor.level!=level)return false;
            var state=progress.support;
            bool engaged=actor.perception.securityAlert && !string.IsNullOrEmpty(actor.target);
            if(engaged==(state?.engaged??false))return false;
            state=progress.support??=new TrialProgress.Reinforcement();
            state.engaged=engaged;
            if(!engaged || now<state.ready)return true;
            var layout=roster[state.emitted];
            var drone=layout.actors[0];
            drone.Position=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.5f);
            drone.facing=actor.facing;
            if(!NpcContentInstaller.Apply(world,layout))throw new InvalidOperationException("Повторный вызов "+layout.patch);
            var guard=world.Find(drone.id);
            guard.perception.securityAlert=true;
            guard.perception.hasKnownPosition=actor.perception.hasKnownPosition;
            guard.perception.knownX=actor.perception.knownX;
            guard.perception.knownY=actor.perception.knownY;
            guard.perception.remainingSeconds=ActorTypes.Get(drone.actorType).perception.memorySeconds;
            WorldChanges.Mark(world,guard);
            state.emitted++;
            state.ready=now+10;
            return true;
        }
    }
}
