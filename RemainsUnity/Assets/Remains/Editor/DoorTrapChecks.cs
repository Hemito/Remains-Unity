using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class DoorTrapChecks
    {
        const string Door="hql:4,0:w6PlxPqelOBYvOmb";
        internal const string Rack="hql:4,0:hqlDam1";
        static void Require(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Дверь штаба "+Door+": "+context);
        }

        public static void Run(WorldState source,HazardLayout layout)
        {
            // A v4 save in which every other hazard is already gone.
            var world=new WorldState {seed=source.seed,worldId=source.worldId};
            world.contentPatches.Add("hql:"+FactoryHazardAdapter.PatchLinked);
            var batch=new RoomContentBatch {hazards=layout};
            Require(RoomContentInstaller.Apply(world,batch) && world.hazards.Count==1 &&
                world.hazards.Single().id==Rack && world.hazards.Single().launcher.profile=="item:plagr",
                "Обновление v4 восстановило снятые ловушки или пропустило плазменную установку.");
            var door=StateJson.Copy(source.FindDoor(Door));
            world.doors.Add(door);
            var actor=new ActorState {id="guest",level=door.level,player=true,connected=true,health=100,
                actorType="pony",x=door.x-1,y=door.y};
            world.actors.Add(actor);
            var access=new NearbyDoorAccess();
            DoorChange Toggle(bool open,long revision,bool paused=false)=>DoorRequestRules.Apply(world,actor,world.worldId,
                Door,actor.generation,actor.lifecycleSequence,revision,open,paused,access,out _);
            HazardState RackState()=>world.hazards.Single();
            var rack=RackState();
            Require(Toggle(true,door.revision,true)==DoorChange.Rejected && Toggle(false,door.revision)==DoorChange.Unchanged &&
                rack.launcher.pending==0,"Отказ или отсутствие изменений запустили установку.");
            var client=StateJson.Copy(world);
            var composer=new WorldTickComposer();
            WorldChanges.Track(world);
            Require(composer.Next(world,p=>WorldChanges.IsMarked(world,p))==null,"Непустой начальный тик.");
            long previous=door.revision;
            Require(Toggle(true,previous)==DoorChange.Changed && rack.launcher.pending==3,"Нет команды при открытии.");
            world.revision++;
            Require(!composer.TryDoor(world,world.DoorIndex(Door),out _),"Передана только дверь.");
            var tick=composer.Next(world,p=>WorldChanges.IsMarked(world,p),false);
            Require(tick!=null && tick.lists.Any(x=>x.name=="doors") && tick.lists.Any(x=>x.name=="hazards"),
                "Дверь и команда не попали в один тик.");
            var parsed=WorldTickApplier.Parse(client,StateJson.Copy(tick),new WorldTickTexts(client));
            WorldTickApplier.Apply(client,parsed,null);
            Require(StateJson.ToJson(client)==StateJson.ToJson(world),"Копия гостя разошлась с миром.");
            WorldChanges.Clear(world);
            bool Fire(double now)=>LinkedTraps.Fire(world,RackState(),now,"guest",null);
            Require(Fire(1) && Toggle(true,previous)==DoorChange.Rejected &&
                Toggle(false,door.revision)==DoorChange.Changed && rack.launcher.pending==2,
                "Повтор или закрытие изменили активную очередь.");
            world=new RecoverySnapshot(StateJson.ToJson(world)).CreateLiveWorld();
            door=world.FindDoor(Door);
            actor=world.actors.Single();
            Require(!Fire(1) && Fire(1.034) && Fire(1.068) && !Fire(2) &&
                world.grenades.Select(g=>g.id).Distinct().Count()==3 && world.grenades.All(g=>g.weapon=="item:plagr" &&
                    g.attacker==Rack && g.remaining==1.5f && g.owner=="guest"),"Очередь после загрузки.");
            world.hazards.Remove(RackState());
            RoomContentInstaller.Apply(world,batch);
            Require(Toggle(true,door.revision)==DoorChange.Changed && world.hazards.Count==0 && world.grenades.Count==3,
                "Повторный запуск после расхода.");
            Debug.Log("DoorTrap225 PASS "+Door);
        }
    }
}
