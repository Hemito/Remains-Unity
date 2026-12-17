using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    public static class ContainerPointerChecks
    {
        private sealed class Access : ILootRule,IDepositRule
        {
            public int Calls;
            public string Denied;
            public string AccessRejection(LootAccessContext context)
            {
                Calls++;
                return context.containerId==Denied?"Закрыто для проверки":null;
            }
            public string ClaimRejection(LootClaimContext context)=>null;
            public string Rejection(DepositContext context)=>null;
        }
        private static void CheckDoors(RoomAuthoring room,ActorState actor)
        {
            var world=new WorldState {seed=104,worldId="door-pointer"};
            string level=actor.level;
            DoorContentInstaller.Apply(world,RoomDoorContent.Read(room,level));
            var index=new DoorPointerIndex();
            var focus=new InteractionFocus();
            var rules=GameplayRuleSet.CreateDefault();
            int queries=0,visits=0,doors=world.doors.Count;
            for(int i=0;i<2048;i++)world.doors.Add(new DoorState {id="other"+i,level="other",width=1,height=1});
            index.Reconcile(world,level,WorldChangeKind.All,null);
            if(index.Count!=doors || doors==0)throw new InvalidOperationException("Не совпадает состав дверей завода");
            void Compare(Vector2 point)
            {
                actor.Position=point;
                var expected=InteractionSelection.Select(world,actor,rules,point);
                focus.Step(world,actor,rules,point,false,null,doors:index);
                var actual=focus.Target;
                if(actual.kind!=expected.kind || actual.id!=expected.id || actual.panel?.kind!=expected.panel?.kind)
                    throw new InvalidOperationException($"Курсор {point}, ожидалась дверь {expected.id}, получена {actual.id}");
                queries++;
                visits+=index.Candidates(world,level,point).Count;
            }
            foreach(var door in world.doors)
                if(door.level==level)
                {
                    Compare(door.InteractionBounds.min);
                    Compare(door.InteractionBounds.center);
                    Compare(door.InteractionBounds.max);
                }
            if(visits>=queries*doors/2)throw new InvalidOperationException("Слишком широкий поиск дверей");
            DoorState Sample(float x)=>new DoorState {level=level,id="sample",x=x,y=-550,width=1,height=2,
                interaction=new DoorInteractionVolume {offsetX=5,width=2,height=1}};
            void Change()=>index.Reconcile(world,level,WorldChangeKind.Doors,new[]{"doors:sample"});
            var sample=Sample(-550);
            var first=sample.InteractionBounds.center;
            world.doors.Add(sample);Change();Compare(first);
            if(focus.Target.id!=sample.id)throw new InvalidOperationException("Не учтено смещение области двери");
            sample.open=true;sample.alarmLevel=1;Change();Compare(first);
            world.doors[world.doors.Count-1]=Sample(-650);Change();Compare(first);
            Compare(world.doors[world.doors.Count-1].InteractionBounds.center);
            world.branchId="alternate";
            world.doors[world.doors.Count-1]=sample;
            index.Reconcile(world,level,WorldChangeKind.Actors,null);Compare(first);
            world.doors.RemoveAt(world.doors.Count-1);Change();Compare(first);
            Debug.Log($"Door pointer PASS: дверей {doors}, запросов {queries}, кандидатов {visits}, вне уровня 2048");
        }

        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PropCatalog.Load();
            const string level="factory:0";
            var actor=new ActorState {id="tester",level=level,player=true,connected=true,health=100,progression=new CharacterProgression()};
            var world=new WorldState {seed=104,mechanismVersion=1,worldId="pointer-check"};
            FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
            FactoryContentSources.Prepare(world,level);
            try
            {
                var room=FactoryContentSources.Require(world,level);
                CheckDoors(room,actor);
                var layout=RoomPhysicalContent.Read(room,level);
                PhysicalContentInstaller.Apply(world,layout);
                var physics=room.GetComponent<FactoryLevelRoot>().Prepared.Physics;
                var index=new ContainerPointerIndex();
                var rules=GameplayRuleSet.CreateDefault();
                var focus=new InteractionFocus();
                void Require(bool ok,string reason)
                {
                    if(!ok)throw new InvalidOperationException("Индекс взаимодействия: "+reason);
                }
                index.Reconcile(world,level,WorldChangeKind.All,null);
                int queries=0,visits=0,max=0;
                void Compare(ContainerState box,Vector2 point)
                {
                    actor.x=box.x;actor.y=box.y;
                    var candidates=index.Candidates(world,level,point);
                    Require(candidates.Contains(box),"нет "+box.id+" в "+point);
                    queries++;visits+=candidates.Count;max=Math.Max(max,candidates.Count);
                    var expected=InteractionSelection.Select(world,actor,rules,point,room:physics);
                    focus.Step(world,actor,rules,point,false,null,room:physics,containers:index);
                    Require(expected.id==focus.Target.id && expected.kind==focus.Target.kind &&
                        ReferenceEquals(focus.Target.terminalBox,expected.terminalBox),"цель "+expected.id+" заменена на "+focus.Target.id);
                }
                foreach(var box in world.containers)
                {
                    var bounds=((InventorySource)box).Bounds;
                    Compare(box,bounds.center);
                    Compare(box,bounds.min);
                    Compare(box,Vector2.Lerp(bounds.center,bounds.max,.99f));
                }
                Require(index.Count>1000 && max<index.Count/10,"слишком широкий поиск или неполный завод");
                Debug.Log($"Курсор завода: {index.Count} контейнеров, {queries} запросов, просмотрено {visits} вместо {(long)queries*index.Count}, максимум {max}.");
                var added=new ContainerState {id="moving",level=level,x=-2.6f,y=1};
                world.containers.Add(added);
                void Change()=>index.Reconcile(world,level,WorldChangeKind.Containers,new[]{"containers:moving"});
                Change();
                Vector2 before=((InventorySource)added).Bounds.center;
                Compare(added,before);
                added.x=12;added.y=-24;
                index.Moved(added,before);
                Require(!index.Candidates(world,level,before).Contains(added),"прежняя клетка после движения");
                Compare(added,((InventorySource)added).Bounds.center);
                var copy=new ContainerState {id=added.id,level=level,x=12,y=-24};
                world.containers[world.containers.Count-1]=copy;
                Change();
                index.Moved(added,before);
                Compare(copy,((InventorySource)copy).Bounds.center);
                copy.width=50;
                Change();
                Compare(copy,((InventorySource)copy).Bounds.min);
                world.containers.Remove(copy);
                Change();
                Require(!index.Candidates(world,level,copy.Position).Contains(copy),"удалённая цель");
                index.Reconcile(world,"hub",WorldChangeKind.Actors,null);
                Require(index.Count==0,"завод остался в хабе");
                index.Reconcile(world,level,WorldChangeKind.Actors,null);
                Require(index.Count==layout.containers.Length,"возврат на завод");
                var changed=new string[4096];
                for(int i=0;i<changed.Length;i++)
                {
                    var drop=DroppedItemTransfer.Preview(actor,"pointer-"+i,"item:disc",
                        new Vector2(i%64-500,i/64-500),Vector2.zero,i%360);
                    drop.items.Add(new ItemStack {id="disc-"+i,definition="item:disc",count=1});
                    world.containers.Add(drop);
                    changed[i]="containers:"+drop.id;
                }
                index.Reconcile(world,level,WorldChangeKind.Containers,changed);
                Require(index.Count==world.containers.Count,"не добавлены выброшенные предметы");
                max=queries=visits=0;
                for(int i=layout.containers.Length;i<world.containers.Count;i+=17)
                {
                    var drop=world.containers[i];
                    Compare(drop,((InventorySource)drop).Bounds.center);
                    Require(focus.Target.kind==InteractionKind.Pickup && focus.Target.id==drop.id &&
                        ReferenceEquals(InventorySource.Resolve(world,drop.id).Part,drop),"подбор "+drop.id);
                }
                Require(max<25,"поиск среди выброшенных предметов не локален");
                var origin=new Vector2(-450.75f,-450.75f);
                actor.x=origin.x;actor.y=origin.y;
                for(int i=layout.containers.Length;i<world.containers.Count;i++)
                {
                    var drop=world.containers[i];
                    var previous=drop.Position;
                    drop.x=origin.x;drop.y=origin.y+drop.anchorHeight-drop.height*.5f;
                    index.Moved(drop,previous);
                }
                var access=new Access();
                var custom=new GameplayRuleSet(rules.Damage,rules.Knockdown,rules.PartyDefeat,access,rules.Pause,access,rules.Telekinesis);
                string Pick(Vector2 pointer)
                {
                    var expected=InteractionSelection.Select(world,actor,custom,pointer);
                    access.Calls=0;
                    focus.Step(world,actor,custom,pointer,false,null,containers:index);
                    Require(focus.Target.kind==expected.kind && focus.Target.id==expected.id,"неверный выбор из кучи "+focus.Target.id+" вместо "+expected.id);
                    return focus.Target.id;
                }
                var first=Pick(origin);
                Require(first!=null && access.Calls==1 && index.PickupVisits==changed.Length,"первый выбор в куче");
                Require(Pick(origin)==first && access.Calls==1 && index.PickupVisits==0,"повтор поиска в неподвижной куче");
                access.Denied=first;
                string second=Pick(origin);
                Require(second!=null && second!=first,"закрытый верхний предмет скрывает соседний");
                access.Denied=null;
                Require(Pick(origin)==first && access.Calls==1,"не восстановлен доступ");
                var top=(ContainerState)WorldProps.Find(world,first);
                top.x+=.6f;
                index.Moved(top,origin);
                Require(Pick(origin)==second && access.Calls==1,"перемещение в той же клетке");
                Require(Pick(top.Position)==first,"курсор не следует за новым положением");
                var mixed=new ContainerState {id="mixed",level=level,x=origin.x,y=origin.y-.5f,width=1,height=1};
                world.containers.Add(mixed);
                index.Reconcile(world,level,WorldChangeKind.Containers,new[]{"containers:mixed"});
                Require(Pick(origin)==mixed.id,"нарушен приоритет контейнера при совпадении центров");
                Debug.Log($"Плотная куча: PASS — {changed.Length} предметов, повтор без обхода, отказ, перенос, смена цели и смешанный выбор.");
                InteractionHotPathChecks.RunDomain(rules);
                Debug.Log($"ContainerPointerChecks PASS — {changed.Length} предметов, {queries} запросов, максимум {max}.");
            }
            finally {FactoryContentSources.Clear();}
        }
    }
}
