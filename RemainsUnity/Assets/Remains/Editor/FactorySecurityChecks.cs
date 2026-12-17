using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    public static class FactorySecurityChecks
    {
        public static void AuthorAndCheck()
        {
            var art=FactoryCatalogAsset.Load().Art;
            void Write(string name,string key)
            {
                var node=new GameObject(name);
                try
                {
                    var renderer=node.AddComponent<SpriteRenderer>();
                    node.AddComponent<FactoryDeviceView>().Configure(renderer,art.Tile("object:"+key+":1").sprite,
                        art.Tile("object:"+key+":3").sprite);
                    if(!PrefabUtility.SaveAsPrefabAsset(node,"Assets/Remains/Resources/Presentation/"+name+".prefab"))
                        throw new InvalidOperationException("Не записан префаб "+name);
                }
                finally {Object.DestroyImmediate(node);}
            }
            Write("FactoryAlarm","alarm");Write("FactoryRobotCell","robocell");
            Check();
        }

        private sealed class Roll : System.Random
        {
            private readonly double value;
            public Roll(double value)=>this.value=value;
            public override double NextDouble()=>value;
        }

        private static void CheckAttached(WorldState world,string level,FactorySecurity layout)
        {
            var room=FactoryContentSources.Require(world,level);
            var doors=RoomDoorContent.Read(room,level).doors;
            var boxes=RoomPhysicalContent.Read(room,level).containers;
            Debug.Log($"FactorySecurity attached doors={doors.Count(d=>d.alarmLevel>0)}/{doors.Length} boxes={boxes.Count(b=>b.AlarmArmed)}/{boxes.Length}");
            if(boxes.Any(b=>b.mineLevel>0 && b.signalTrap==null)) throw new InvalidOperationException("Потерян тип защиты.");
            var types=doors.GroupBy(d=>d.definition).Select(g=>g.Key+"="+g.Count());
            Debug.Log("FactorySecurity doors "+string.Join(",",types)+" trapped="+boxes.Count(b=>b.mineLevel>0));
            var copy=StateJson.Copy(world);
            var actor=new ActorState {level=level,health=100,progression=new CharacterProgression()};
            var door=new DoorState {id="test-door",level=level,alarmLevel=2,skillLock=new DoorSkillLock {difficulty=2}};
            copy.doors.Add(door);
            var panel=FactoryPanel.AttachedTo(copy,level,door.id);
            var state=new PanelState();
            if(panel.Attempt(state,actor,new Roll(.5))!=FactoryPanel.Result.Retry || state.resolved || door.alarmLevel!=2 ||
                panel.Attempt(state,actor,new Roll(0))!=FactoryPanel.Result.Triggered)
                throw new InvalidOperationException("Исходы попыток на двери.");
            panel.ClearProtection(copy);
            if(!door.Locked || door.alarmLevel!=0 || door.revision!=1) throw new InvalidOperationException("Снятие защиты двери изменило замок.");
            var box=StateJson.Copy(boxes.FirstOrDefault(b=>b.AlarmArmed)??boxes.First());
            box.signalTrap=true;box.mineLevel=2;box.lockLevel=1;
            copy.containers.Add(box);
            var container=FactoryPanel.AttachedTo(copy,level,box.id);
            if(container.Attempt(new PanelState(),actor,new Roll(.99))!=FactoryPanel.Result.Success)
                throw new InvalidOperationException("Снятие сигнализации контейнера.");
            container.ClearProtection(copy);
            if(StateJson.Copy(copy).containers.Single().mineLevel!=0 || box.lockLevel!=1)
                throw new InvalidOperationException("Защита контейнера после загрузки.");
            var cell=layout.Devices.First(d=>d.IsCell);
            if(!layout.ReleaseRobots(copy,cell.area.center) || layout.ReleaseRobots(copy,cell.area.center))
                throw new InvalidOperationException("Повторная активация ячейки.");
        }

        private static void CheckCellExhaustion(WorldState world,string level,FactorySecurity layout)
        {
            var copy=StateJson.Copy(world);
            var cell=layout.Panel(layout.Devices.First(d=>d.IsCell).id);
            var actor=new ActorState {level=level,health=100,progression=new CharacterProgression()};
            var state=new PanelState {remaining=2};
            var miss=new Roll(.99999);
            if(layout.AttemptPanel(copy,cell,state,actor,miss)!=FactoryPanel.Result.Retry ||
                state.remaining!=1 || copy.actors.Count!=0)
                throw new InvalidOperationException("Преждевременный выход робота "+cell.id);
            if(layout.AttemptPanel(copy,cell,state,actor,miss)!=FactoryPanel.Result.Retry ||
                state.remaining!=0 || copy.actors.Count!=1 || copy.factorySignals.Count!=0)
                throw new InvalidOperationException("Последняя попытка у ячейки "+cell.id);
            copy.actors.Clear();
            var restored=StateJson.Copy(copy);
            var saved=restored.factoryPanels[cell.id];
            if(layout.AttemptPanel(restored,cell,saved,actor,miss)!=FactoryPanel.Result.Locked ||
                saved.attempts!=2 || layout.ReleaseRobots(restored,cell.area.center) || restored.actors.Count!=0)
                throw new InvalidOperationException("Повторный выход после загрузки "+cell.id);
        }

        private static void CheckPanels(FactorySecurity layout,WorldState world)
        {
            var robots=layout.Panels.Where(p=>p.kind==PanelKind.Robots).ToArray();
            int locks=layout.Panels.Count(p=>p.kind==PanelKind.Locks);
            Debug.Log($"FactorySecurity seed104 robots={robots.Length} locks={locks}");
            var copy=StateJson.Copy(world);
            var alarm=layout.Panels.First(p=>p.kind==PanelKind.Alarm);
            var actor=new ActorState {id="test",actorType="pony",level=alarm.level,health=100,
                progression=new CharacterProgression(),Position=alarm.area.center};
            actor.perception.securityAlert=true;
            var state=new PanelState();
            actor.progression.skills["sneak"]=20;
            if(alarm.Attempt(state,actor,new System.Random(1))!=FactoryPanel.Result.Success)
                throw new InvalidOperationException("Снятие сигнализации.");
            copy.factoryPanels.Add(alarm.id,state);
            if(layout.Observe(copy,actor,NpcCreatureBehaviours.Raider,1) || !FactorySecurity.Disabled(StateJson.Copy(copy),alarm.id))
                throw new InvalidOperationException("Сработала отключённая кнопка.");
            var root=FactoryContentSources.Require(world,alarm.level).GetComponent<FactoryLevelRoot>();
            var targets=root.Objects.Where(o=>o.Source.Type is "remains:obj:door2" or "remains:obj:door3" or "remains:obj:wallsafe").ToArray();
            foreach(var item in targets)
                copy.doors.Add(new DoorState {level=alarm.level,id=item.Id,skillLock=new DoorSkillLock()});
            var terminal=layout.Panels.Where(p=>p.kind==PanelKind.Locks)
                .OrderByDescending(p=>targets.Count(t=>t.Room==root.Objects.Single(o=>o.Id==p.id).Room)).First();
            var expected=root.Objects.Single(o=>o.Id==terminal.id).Room;
            layout.Unlock(copy,terminal.id);
            foreach(var item in targets)
                if(copy.doors.Single(d=>d.id==item.Id).Locked==(item.Room==expected))
                    throw new InvalidOperationException("Неверная область действия "+item.Id);
            copy.doors.Clear();
            var panel=robots.First();
            var turret=new ActorState {id="test-turret",actorType="turret0-1",level=panel.level,health=100,
                Position=panel.area.center,target=actor.id};
            copy.actors.Add(turret);
            int awards=0;
            layout.Control(copy,panel.id,false,_=>awards++);
            if(turret.turretControl!=TurretControl.Offline || turret.target!=null || awards!=0)
                throw new InvalidOperationException("Отключение турели.");
            for(int i=0;i<2;i++) layout.Control(copy,panel.id,true,_=>awards++);
            if(awards!=1 || StateJson.Copy(copy).actors.Last().turretControl!=TurretControl.Allied)
                throw new InvalidOperationException("Перепрограммирование турели.");
            var index=new ActorFrameIndex();
            copy.actors.Add(actor);
            index.Reconcile(copy);
            var candidates=new System.Collections.Generic.List<ActorState>();
            index.NearbyNpcs(turret,2,candidates);
            if(candidates.Contains(turret)) throw new InvalidOperationException("Турель выбрала себя.");
            var sight=new NpcPerception(ActorTypes.Get(turret.actorType).perception);
            actor.Position=turret.Position;
            actor.actorType="turret0-1";
            index.Observe(actor);
            index.NearbyNpcs(turret,2,candidates);
            if(!candidates.Contains(actor)) throw new InvalidOperationException("Нет цели в индексе турели.");
            if(!sight.CanSee(turret,actor,(_,_)=>true)) throw new InvalidOperationException("Нет цели у союзной турели.");
            actor.player=true;actor.connected=true;
            if(sight.CanSee(turret,actor,(_,_)=>true)) throw new InvalidOperationException("Союзная турель выбрала игрока.");
        }

        public static void Check()
        {
            Anatomy.Load();WeaponCatalog.Load();
            if(!GameAssets.Load<AudioClip>("Content/FactorySiren")) throw new InvalidOperationException("Нет звука.");
            foreach(var name in new[]{"FactoryAlarm","FactoryRobotCell"})
            {
                var view=Object.Instantiate(GameAssets.Load<FactoryDeviceView>("Presentation/"+name));
                try {view.Prepare();view.SetActiveFrame(true);}
                finally {Object.DestroyImmediate(view.gameObject);}
            }
            var world=new WorldState {seed=104,mechanismVersion=1};
            const string level="factory:0";
            try
            {
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                FactoryContentSources.Prepare(world,level);
                var layout=FactoryContentSources.Security(world,level);
                var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
                root.GetComponent<FactoryLevelView>().InstallSecurity(root,layout);
                var views=root.GetComponentsInChildren<FactoryDeviceView>(true);
                foreach(var device in layout.Devices)
                {
                    var view=views.Single(v=>v.name==device.id);
                    view.SetActiveFrame(false,true);
                    view.SetActiveFrame(false);
                    var anchor=(Vector2)root.transform.InverseTransformPoint(view.transform.position);
                    if(Vector2.Distance(anchor,device.position+Vector2.up*.02f)>.001f)
                        throw new InvalidOperationException("Сдвиг устройства "+device.id);
                }
                int alarms=layout.Devices.Count(d=>!d.IsCell),cells=layout.Devices.Count-alarms;
                Debug.Log($"FactorySecurity seed104 alarms={alarms} cells={cells}");
                if(alarms==0 || cells==0) throw new InvalidOperationException("Нет устройств в плане.");
                CheckCellExhaustion(world,level,layout);
                CheckAttached(world,level,layout);
                CheckPanels(layout,world);
                var test=new ActorState {id="test",actorType="pony",level=level,health=100};
                foreach(var device in layout.Devices)
                {
                    test.Position=device.position;test.perception.securityAlert=false;test.perception.hasKnownPosition=true;
                    var behavior=device.IsCell?NpcCreatureBehaviours.Robobrain:NpcCreatureBehaviours.Raider;
                    if(layout.Observe(world,test,behavior,1)) throw new InvalidOperationException("Сработало без тревоги.");
                    test.perception.securityAlert=true;
                    layout.Observe(world,test,behavior,2);
                    if(layout.Observe(world,test,behavior,3)) throw new InvalidOperationException("Повтор устройства "+device.id);
                }
                var restored=StateJson.Copy(world);
                if(restored.factorySignals.Any(s=>s.started!=2 || s.level!=level) ||
                    restored.factorySignals.Select(s=>s.id).Distinct().Count()!=alarms)
                    throw new InvalidOperationException("Сигналы потеряли время, уровень или уникальность.");
                if(restored.factorySignals.Count!=alarms || restored.actors.Count!=cells)
                    throw new InvalidOperationException($"Не совпали устройства: кнопки={restored.factorySignals.Count}, роботы={restored.actors.Count}.");
                foreach(var device in layout.Devices)
                {
                    test.Position=device.position;
                    if(layout.Observe(restored,test,device.IsCell?NpcCreatureBehaviours.Robobrain:NpcCreatureBehaviours.Raider,5))
                        throw new InvalidOperationException("Повтор после загрузки "+device.id);
                }
                foreach(var actor in restored.actors) FactoryEnemyScaling.Validate(actor.factoryEnemy);
                var signal=new FactorySignal {started=2};
                if(signal.Pulse(1)!=-1 || signal.Pulse(2)!=0 || signal.Pulse(9.99)!=7 || signal.Pulse(10)!=-1)
                    throw new InvalidOperationException("Неверное время сирены.");
                NpcPerceptionChecks.CheckSiren();
                Debug.Log("FactorySecurity PASS");
            }
            finally {FactoryContentSources.Clear();}
        }
    }
}
