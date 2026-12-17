using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Remains.Editor
{
    public static class WorldActorLookupChecks
    {
        public static void CheckDoors()
        {
            Run();
            var world=new WorldState();
            void Verify(int i)
            {
                var door=world.doors[i];
                if(world.DoorIndex(door.id)!=i || world.FindDoor(door.id)!=door)
                    throw new InvalidOperationException($"Не совпала дверь {door.id} в позиции {i}.");
            }
            for(int n=0;n<10;n++)
            {
                for(int i=0;i<200;i++)world.doors.Add(new DoorState {id=$"door:{n}:{i}",level="factory:"+n});
                int last=world.doors.Count-1;
                Verify(last);
                if(n!=0 && n!=9)continue;
                var timer=Stopwatch.StartNew();
                for(int i=0;i<50000;i++)Verify(last);
                timer.Stop();
                Debug.Log($"Поиск двери: {world.doors.Count} дверей, 50000 пар запросов за {timer.Elapsed.TotalMilliseconds:F2} мс.");
            }
            var replacement=new DoorState {id=world.doors[1999].id,open=true};
            world.doors[1999]=replacement;
            Verify(1999);world.doors.Reverse();Verify(0);
            world.doors.RemoveAt(0);
            if(world.FindDoor(replacement.id)!=null || world.DoorIndex(replacement.id)!=-1)
                throw new InvalidOperationException("Сохранилась удалённая дверь.");
            Verify(1998);
            world.doors=new List<DoorState>(world.doors){[1]=replacement};Verify(1);
            replacement.id="renamed";Verify(1);
            if(world.FindDoor("door:9:199")!=null)throw new InvalidOperationException("Устаревший ID двери.");
            world.doors.Clear();world.doors.Add(replacement);
            string before=StateJson.ToJson(world);Verify(0);
            if(before!=StateJson.ToJson(world) || before.Contains("doorSlots") || world.Copy().FindDoor(replacement.id)?.open!=true)
                throw new InvalidOperationException("Поиск двери изменил сохранение.");
            Debug.Log($"Door lookup PASS: {DoorBarrierChecks.RunDomain()} проверок проёмов.");
            InventoryItemActionChecks.CheckGuestDoorTicks();
            CheckOccupiedTimer();
        }

        private static void CheckOccupiedTimer()
        {
            Anatomy.Load();
            const string level="factory:0";
            var world=new WorldState();
            var door=new DoorState {id="timed",level=level,definition="door",surfaceTexture="door:metal",
                width=1,height=2,open=true,closeDelay=2,closeAt=42};
            world.doors.Add(door);
            var player=new ActorState {id="visitor",player=true,connected=true,level=level,x=-4};
            world.actors.Add(player);
            for(int i=0;i<4096;i++)
                world.containers.Add(new ContainerState {id="box:"+i,level=level,x=5+i,hasPhysicalBody=true});
            var blocker=world.containers[4095];
            blocker.x=.5f;blocker.y=.5f;blocker.held=true;
            var controls=new TrialControls(world);
            string before=StateJson.ToJson(door);
            if(!DoorOccupancy.IsOccupied(world,door,out int first) || first!=4097)
                throw new InvalidOperationException("Не найден ящик в проёме");
            for(int i=0;i<300;i++)
                if(controls.Step(world.actors,_=>43) || !DoorOccupancy.IsOccupied(world,door,out int count) || count!=1)
                    throw new InvalidOperationException("Повторная проверка занятого проёма "+i);
            if(StateJson.ToJson(door)!=before || before.Contains("occupancySlot"))
                throw new InvalidOperationException("Поиск препятствия изменил сохранение двери");
            world.containers.Reverse();
            if(!DoorOccupancy.IsOccupied(world,door))throw new InvalidOperationException("Перестановка потеряла ящик");
            world.containers[0]=new ContainerState {id=blocker.id,level=level,x=5,hasPhysicalBody=true};
            var other=new ActorState {id="other",player=true,connected=false,x=.5f,level=level};
            world.actors.Add(other);
            if(controls.Step(world.actors,_=>44) || !door.open)throw new InvalidOperationException("Дверь закрылась на отключённом игроке");
            other.level="hub";
            world.props.Add(new PropState {id="prop",x=.5f,y=.5f,level=level,hasPhysicalBody=true});
            if(controls.Step(world.actors,_=>45) || !door.open)throw new InvalidOperationException("Дверь закрылась на предмете");
            world.props.Clear();
            if(!controls.Step(world.actors,_=>46) || door.open || door.closeAt!=0 || door.revision!=1 ||
                controls.Step(world.actors,_=>47))throw new InvalidOperationException("Свободный проём не закрылся однократно");
            Debug.Log($"Door occupancy PASS: первый обход {first}, 300 повторов по одному кандидату");
        }

        public static void Run()
        {
            var world=new WorldState();
            for(int n=0;n<10;n++)
            {
                for(int i=0;i<200;i++)
                    world.actors.Add(new ActorState{id=$"npc:{n}:{i}",level="factory:"+n});
                if(n!=0 && n!=9)continue;
                var last=world.actors[world.actors.Count-1];
                Expect(world,last);
                var timer=Stopwatch.StartNew();
                for(int i=0;i<100000;i++)Expect(world,last);
                timer.Stop();
                Debug.Log($"Поиск актёра: {n+1} уровней, {world.actors.Count} актёров, 100000 запросов за {timer.Elapsed.TotalMilliseconds:F2} мс.");
            }
            var actor=new ActorState{id="npc:9:199",level="hub"};
            world.actors[1999]=actor;
            Expect(world,actor);
            world.actors.Reverse();
            Expect(world,actor);
            world.actors.RemoveAt(0);
            if(world.Find(actor.id)!=null)throw new InvalidOperationException("Удалённый актёр остался в мире.");
            Expect(world,world.actors[1998]);
            world.actors=new List<ActorState>(world.actors){[1]=actor};
            Expect(world,actor);
            actor.id="new";
            Expect(world,actor);
            if(world.Find("npc:9:199")!=null)throw new InvalidOperationException("Устаревший ID актёра.");
            world.actors.Clear();
            world.actors.Add(actor);
            string before=StateJson.ToJson(world);
            Expect(world,actor);
            if(before!=StateJson.ToJson(world) || before.Contains("actorSlots"))throw new InvalidOperationException("Поиск меняет сохранение.");
            var restored=world.Copy();
            Expect(restored,restored.actors[0]);
            Debug.Log("World actor lookup PASS");
        }
        private static void Expect(WorldState world,ActorState actor)
        {
            if(world.Find(actor.id)!=actor)throw new InvalidOperationException("Потерян актёр "+actor.id);
        }
    }
}
