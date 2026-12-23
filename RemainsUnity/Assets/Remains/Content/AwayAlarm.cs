using System;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // RoomsProb: the bottom-right strip triggers alarm, then off. Location.signal
    // starts one delayed alicorn. The guard is not a completion target.
    internal static class AwayAlarm
    {
        internal const string Trigger="nnfscHD3LC7nOKqH";
        internal static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            string level=root.Prepared.Level;
            string patch=level+":trial-alarm-v1";
            if(world.contentPatches.Contains(patch))return;
            var point=root.Objects.Single(p=>p.Source.Code==Trigger);
            var marker=root.Objects.Single(p=>p.Source.Type=="remains:obj:enspawn");
            var options=point.Room.Template.Options;
            if(!options.TryGetValue("spawn",out var kind) || kind!="alicorn" ||
                !options.TryGetValue("kolspawn",out var count) || count!="1")
                throw new InvalidOperationException("Неизвестный состав подкрепления "+point.Id);
            var area=CampaignAreas.AreaBounds(point);
            string local="0,0:"+marker.Source.Id+":alarm";
            var random=FactoryRandomEncounters.VariantRandom(root,local);
            // Location decrements t_alarmsp only while positive. A zero roll never spawns.
            int ticks=(int)(75*random()+.25);
            string type=kind+(1+(int)(3*random()));
            var entry=CreatureCatalog.Load().Require(type);
            var position=marker.Position;
            var spawn=new TrainingPlacement{id=local,type=type,facing=random()<.5?-1:1,x=position.x,y=position.y};
            var actor=entry.spawn.Create(spawn,level);
            actor.factoryEnemy=FactoryEnemyScaling.Roll(world.seed,actor.id,marker.Room.Cell.Floor,FactoryEnemyScaling.Unit,actor.health);
            actor.health=actor.factoryEnemy.maxHealth;
            var layout=new NpcLayout{level=level,patch=patch,actors=new[]{actor}};
            if(entry.spawn.ReadInventory() is { } loot)layout.loot=new[]{new NpcLootBinding{actor=actor.id,table=loot}};
            var signal=world.factorySignals.SingleOrDefault(s=>s.id==point.Id);
            controls.OnContact(level,point.Source.Id,area,now=>
            {
                if(signal!=null)return;
                signal=new FactorySignal{id=point.Id,level=level,x=area.center.x,y=area.yMin,started=now};
                FactorySecurity.Signal(world,signal);
            },_=>signal==null);
            if(ticks==0)return;
            controls.ArmAlarm(level,now=>
            {
                if(signal==null || now<signal.started+ticks/30d)return false;
                if(!NpcContentInstaller.Apply(world,layout))
                    throw new InvalidOperationException("Повторное подкрепление "+patch);
                var guard=world.Find(actor.id);
                guard.perception.securityAlert=true;
                guard.perception.hasKnownPosition=true;
                guard.perception.knownX=signal.x;
                guard.perception.knownY=signal.y;
                guard.perception.remainingSeconds=ActorTypes.Get(type).perception.memorySeconds;
                WorldChanges.Mark(world,guard);
                return true;
            });
        }
    }
}
