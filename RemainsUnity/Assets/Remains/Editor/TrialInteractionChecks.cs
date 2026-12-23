using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TrialInteractionChecks
    {
        static ActorState Visitor(WorldState world,string level,string id)
        {
            var actor=new ActorState {id=id,owner=id,level=level,player=true,connected=true,anatomy="pony"};
            world.actors.Add(actor);
            return actor;
        }

        private sealed class Roll : System.Random
        {
            private readonly double value;
            public Roll(double value)=>this.value=value;
            public override double NextDouble()=>value;
        }

        static void CheckTerminalAlarm(WorldState original,string level,string trial)
        {
            var security=FactoryContentSources.Security(original,level);
            var terminal=security.Panels.Single(p=>p.Alarm!=null);
            var alarm=terminal.Alarm;
            var room=FactoryContentSources.Require(original,level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var points=security.Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray();
            var actor=new ActorState {id="visitor",player=true,connected=true,level=level,health=100,
                Position=terminal.area.center,progression=new CharacterProgression()};
            var world=StateJson.Copy(original);
            void Expect(FactoryPanel expected)
            {
                var choice=InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),terminal.area.center,
                    mechanismPoints:points,room:room);
                if(choice.kind!=InteractionKind.Panel || choice.id!=expected.id || choice.panel!=expected ||
                    !expected.Available(world,actor,room) || (expected==alarm?terminal:alarm).Available(world,actor,room))
                    throw new InvalidOperationException($"{trial}: ожидалось {expected.id}, выбрано {choice.id}");
            }
            Expect(alarm);
            var state=new PanelState();
            var cells=security.Devices.Where(d=>d.IsCell).ToArray();
            if(cells.Length!=(trial=="director"?3:4) || cells.Any(d=>security.Panel(d.id)?.kind!=PanelKind.Cell))
                throw new InvalidOperationException($"{trial}: зарегистрировано ячеек {cells.Length}");
            void CheckCells(int count)
            {
                int present=cells.Count(d=>world.Find(d.robots.actors[0].id)!=null && world.contentPatches.Contains(d.id));
                if(present!=count) throw new InvalidOperationException($"{trial}: выпущено {present} роботов вместо {count}");
            }
            if(security.AttemptPanel(world,alarm,state,actor,new Roll(.65))!=FactoryPanel.Result.Retry || state.resolved)
                throw new InvalidOperationException("После неудачи изменилась защита "+trial);
            Expect(alarm);
            CheckCells(0);
            var retry=StateJson.Copy(world);
            if(security.AttemptPanel(world,alarm,state,actor,new Roll(0))!=FactoryPanel.Result.Triggered || !state.resolved)
                throw new InvalidOperationException("Тревога не сняла защиту "+trial);
            FactorySecurity.Signal(world,new FactorySignal {level=level,id=alarm.id});
            world=StateJson.Copy(world);
            Expect(terminal);
            CheckCells(cells.Length);
            if(security.ReleaseRobots(world,terminal.area.center))
                throw new InvalidOperationException("Повторная выдача роботов после загрузки "+trial);
            if(trial=="director" && world.wallBlocks.Count(b=>b.level==level && b.Destroyed)!=20)
                throw new InvalidOperationException("Тревога терминала не изменила перегородки");
            world=retry;
            actor.progression.skills["sneak"]=20;
            if(security.AttemptPanel(world,alarm,world.factoryPanels[alarm.id],actor,new Roll(.99))!=FactoryPanel.Result.Success)
                throw new InvalidOperationException("Не снята защита "+trial);
            world=StateJson.Copy(world);
            CheckCells(0);
            actor.id="second-visitor";
            Expect(terminal);
            if(world.factorySignals.Any(s=>s.id==alarm.id) || world.trials[level].completed ||
                trial=="director" && !world.containers.Single(c=>c.id==level+":0,0:directorF1").AlarmArmed)
                throw new InvalidOperationException("Снятие защиты изменило цель испытания "+trial);
            world.factoryPanels.Remove(alarm.id);
            world.factoryPanels.Add(terminal.id,new PanelState {resolved=true});
            if(alarm.Available(world,actor,room) || terminal.Available(world,actor,room))
                throw new InvalidOperationException("Повторная защита решённого терминала "+trial);
            Debug.Log("PASS защита терминала "+trial);
        }

        // A quiet visit from the actual arrival point. No teleport to the safe or direct completion.
        // Original hint: keep both timed openings occupied. Test the timed leg, not the setup route.
        public static void RunBetweenButtons(WorldState world,string level,RoomAuthoring room)
        {
            var actor=Visitor(world,level,"buttons-runner");
            actor.actorType="pony";actor.health=100;
            var buttons=world.mechanismButtons.Where(b=>b.level==level && b.trial!=null).OrderBy(b=>b.x).ToArray();
            if(buttons.Length!=3)throw new InvalidOperationException("Две стороны: ожидаются три кнопки.");
            var controls=new TrialControls(world);
            var ops=new MechanismOperations(world);
            double now=1;
            float Reach(MechanismButtonState b)=>MechanismCatalogAsset.Load().Button(b.definition).CreateDefinition().interactionRadius;
            void Press(MechanismButtonState b)
            {
                var result=ops.TryToggleDoors(actor,b,Reach(b),b.revision,"mechanism:"+Guid.NewGuid().ToString("N"),now);
                if(!result.Changed)throw new InvalidOperationException(b.id+": "+result.Reason);
            }
            actor.Position=new Vector2(buttons[1].x,buttons[1].y);
            Press(buttons[1]);
            var doors=buttons[1].doors.Select(world.FindDoor).ToArray();
            if(doors.Length!=2 || doors.Any(d=>!d.open || d.closeAt!=now+3))
                throw new InvalidOperationException("Две стороны: неверная связь верхней кнопки с дверями.");
            foreach(var door in doors)
            {
                var prop=DroppedItemTransfer.Preview(actor,door.id,"item:disc",door.Bounds.center,Vector2.zero);
                prop.y=door.Bounds.yMin+prop.anchorHeight;
                world.containers.Add(prop);
            }
            now+=4;
            controls.Step(new[]{actor},_=>now);
            if(doors.Any(d=>!d.open))throw new InvalidOperationException("Две стороны: дверь закрылась поверх предмета.");
            using var geometry=new SimulationGeometry(_=>room.CreateLayout(false));
            var layout=geometry.PrepareEntry(world,level);
            var runner=new MovementController(layout);
            var visitors=new[]{actor};
            actor.Position=new Vector2(buttons[0].x,doors[0].Bounds.yMin);
            Press(buttons[0]);
            double start=now;
            float radius=Reach(buttons[2]);
            for(int i=1;i<=420 && MechanismButtonAccess.Rejection(actor,buttons[2],radius)!=null;i++)
            {
                runner.Step(actor,Vector2.right,false,1f/60,sprint:true);
                now=start+i/60d;
                controls.Step(visitors,_=>now);
            }
            Press(buttons[2]);
            if(now-start>=7 || !world.trials[level].completed)
                throw new InvalidOperationException("Две стороны: бег не уложился в таймер.");
            Debug.Log($"Две стороны PASS, бег от первой кнопки до второй за {now-start:F2} с из 7, обе двери удержаны предметами.");
        }

        public static void WalkDirector(WorldState world,string level,RoomAuthoring room)
        {
            var security=FactoryContentSources.Security(world,level);
            var terminal=security.Panels.Single(p=>p.kind==PanelKind.Locks);
            var door=world.doors.Single(d=>d.level==level);
            var safe=world.containers.Single(c=>world.trials[level].remaining.ContainsKey(c.id));
            var actor=Visitor(world,level,"director-visitor");
            actor.actorType="pony";actor.health=100;
            actor.progression=new CharacterProgression();
            actor.progression.skills["sneak"]=20;
            actor.progression.skills[LockSkillRules.SkillId(LockSkillRules.Electronic)]=20;
            var hull=Anatomy.Movement("pony");
            using var geometry=new SimulationGeometry(_=>room.CreateLayout(false));
            var layout=geometry.PrepareEntry(world,level);
            actor.Position=new Vector2(layout.spawnX,layout.spawnY);
            void Walk(float x)
            {
                for(int i=0;i<400 && Mathf.Abs(actor.x-x)>.01f;i++)
                {
                    var delta=new Vector2(Mathf.Clamp(x-actor.x,-.08f,.08f),-.02f);
                    actor.Position=ActorTerrainMotion.Move(layout,hull,actor.Position,delta,false);
                }
                if(Mathf.Abs(actor.x-x)>.01f)
                    throw new InvalidOperationException($"Директор: путь к {x} прерван в {actor.Position}.");
            }
            Walk(door.x+Mathf.Sign(actor.x-door.x)*1.3f);
            if(door.Locked)
            {
                var rune=SharedInventory.Create("item:runa",1);
                InventoryStacks.Add(actor,rune);
                if(!LockTools.TryDoor(world,actor,door,new NearbyDoorAccess(),door.revision,rune.id,"director-rune") ||
                    door.Locked || InventoryJournal.Count(actor,"item:runa")!=0)
                    throw new InvalidOperationException("Директор: не удалось открыть замок руной.");
            }
            if(DoorOperations.SetOpen(door,actor,door.revision,true,new NearbyDoorAccess(),false,out var reason)!=DoorChange.Changed)
                throw new InvalidOperationException("Директор: входная дверь. "+reason);
            layout=geometry.PrepareEntry(world,level);
            Walk(terminal.area.center.x);
            foreach(var panel in new[]{terminal.Alarm,terminal})
            {
                var choice=InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),terminal.area.center,
                    mechanismPoints:security.Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray(),room:layout);
                if(choice.panel!=panel || !panel.Available(world,actor,layout) || !panel.AcceptsDuration(actor,1) ||
                    security.AttemptPanel(world,panel,new PanelState(),actor,new Roll(panel==terminal?0:.99))!=FactoryPanel.Result.Success)
                    throw new InvalidOperationException($"Директор: {panel.id} недоступен из {actor.Position}, выбор {choice.id}.");
            }
            security.Unlock(world,terminal.id);
            if(safe.AlarmArmed || safe.lockLevel!=0 || world.trials[level].completed ||
                security.Devices.Any(d=>world.Find(d.robots.actors[0].id)!=null))
                throw new InvalidOperationException("Директор: тихий путь изменил охрану или цель.");
            Walk(safe.x);
            if(ContainerInspectionRules.Apply(world,actor,new ContainerInspectionContext(world,actor,safe),false,null,null,
                out reason)!=ContainerInspectChange.Changed || !world.trials[level].completed)
                throw new InvalidOperationException("Директор: осмотр сейфа. "+reason);
            var restored=StateJson.Copy(world);
            RoomContentInstaller.Apply(restored,RoomContentBatch.Read(room,level));
            if(!restored.trials[level].completed || restored.containers.Single(b=>b.id==safe.id).AlarmArmed ||
                terminal.Alarm.Available(restored,restored.Find(actor.id),layout))
                throw new InvalidOperationException("Директор: потеря состояния кабинета после загрузки.");
            Debug.Log("PASS кабинет директора, проход от входа к терминалу и сейфу, повторная установка.");
        }

        static void CheckConcealed(WorldState world,string level,string trial)
        {
            int expected=trial switch {"director"=>4,"lasertag"=>13,"platform"=>1,"robots"=>4,_=>0};
            if(expected==0)return;
            var source=FactoryContentSources.Require(world,level);
            var layout=source.CreateLayout(false);
            if(layout.concealedSight?.Count!=expected)
                throw new InvalidOperationException($"{trial}: ожидалось {expected} скрытых турелей.");
            int strengthened=0;
            foreach(var pair in layout.concealedSight)
            {
                var actor=StateJson.Copy(world.Find(pair.Key));
                float expectedScale=trial=="robots"?.35f:0;
                if(actor==null || layout.TurretSightScale(actor)!=expectedScale ||
                    !actor.actorType.StartsWith("turret0-",StringComparison.Ordinal) || trial=="director" && actor.actorType!="turret0-1")
                    throw new InvalidOperationException($"Размещение {pair.Key}: {actor?.actorType}, обзор {pair.Value}.");
                float baseHealth=CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth;
                if(actor.factoryEnemy.baseHealth==10*baseHealth)strengthened++;
                else if(actor.factoryEnemy.baseHealth!=baseHealth)throw new InvalidOperationException("Здоровье "+pair.Key);
                var type=ActorTypes.Get(actor.actorType);
                var perception=new NpcPerception(type.perception);
                var visitor=new ActorState {id="test",level=level,player=true,connected=true,health=100,
                    Position=actor.Position+Vector2.right*actor.facing};
                bool See()=>perception.CanSee(actor,visitor,(a,b)=>true,sightScale:layout.TurretSightScale(actor));
                if(expectedScale==0 && See())throw new InvalidOperationException("Видит до тревоги "+pair.Key);
                var cursor=InventorySource.BodyBounds(actor).center;
                ActorState Pick()=>SatsTarget.UnderCursor(new[]{actor},visitor,cursor,layout);
                if(Pick()!=null)throw new InvalidOperationException("Скрытая турель в SATS "+pair.Key);
                var origin=actor.Position;
                if(perception.ListenToBroadcast(layout,actor,"pulse",level,origin,true)!=HearingResult.New)
                    throw new InvalidOperationException("Не слышит тревогу "+pair.Key);
                NpcTurret.Step(actor,type,null,false,actor.perception.KnownPosition,layout,1f/30,new System.Random(5));
                if(layout.TurretSightScale(actor)!=1 || !See() || Pick()!=actor)
                    throw new InvalidOperationException("Нет пробуждения "+pair.Key);
            }
            if(strengthened!=(trial=="lasertag"?5:0))
                throw new InvalidOperationException($"{trial}: усиленных турелей {strengthened}.");
            Debug.Log($"PASS скрытые турели {trial}: {expected}, усилено {strengthened}.");
        }

        static void CheckTerminalSettings(WorldState world,string level,string trial)
        {
            if(trial is not ("director" or "lasertag" or "sentinels")) return;
            var kind=trial=="lasertag"?PanelKind.Robots:PanelKind.Locks;
            var panel=FactoryContentSources.Security(world,level).Panels.Single(p=>p.kind==kind);
            var actor=new ActorState {progression=new CharacterProgression()};
            var skill=LockSkillRules.SkillId(LockSkillRules.Electronic);
            int difficulty=trial=="director"?10:1;
            actor.progression.skills[skill]=difficulty;
            if(panel.AcceptsDuration(actor,.6) || !panel.AcceptsDuration(actor,1))
                throw new InvalidOperationException($"Испытание {trial}: неверная сложность терминала {panel.id}");
            actor.progression.skills[skill]++;
            if(!panel.AcceptsDuration(actor,.6))
                throw new InvalidOperationException($"Испытание {trial}: не учтён навык выше сложности {difficulty}");
            if(trial=="sentinels")
            {
                var state=new PanelState();
                actor.progression.skills[skill]=0;
                for(int i=1;i<=100;i++)
                {
                    if(panel.Attempt(state,actor,new System.Random(0))!=FactoryPanel.Result.Retry || state.remaining!=100-i)
                        throw new InvalidOperationException($"Терминал {panel.id}: после попытки {i} осталось {state.remaining}");
                    if(i==1)state=Remains.Serialization.StateJson.Copy(state);
                }
                Debug.Log("PASS sentinels: 100 попыток с сохранением остатка");
                if(panel.Attempt(state,actor,new System.Random(0))!=FactoryPanel.Result.Locked)
                    throw new InvalidOperationException($"Терминал {panel.id}: принята лишняя попытка");
            }
            Debug.Log($"PASS параметры терминала {trial}: сложность {difficulty}, проверка удержания.");
        }

        static void CheckFireAnts(WorldState world,string level)
        {
            var ants=world.actors.Where(a=>a.level==level && a.actorType==FireAnt.Type).ToArray();
            int ordinary=world.actors.Count(a=>a.level==level && a.actorType is "ant1" or "ant2");
            int nests=world.actors.Count(a=>a.level==level && a.actorType=="eant");
            if(ants.Length!=5 || ordinary!=9 || nests!=5)
                throw new InvalidOperationException($"{level}: огненных {ants.Length}, обычных {ordinary}, гнёзд {nests}.");
            var antType=ActorTypes.Get(FireAnt.Type);
            if(antType.hitProtection!=2 || antType.DamageMultiplier(DamageTypes.Fire)!=.25f || antType.DamageMultiplier(DamageTypes.Cryo)!=1.5f ||
                ProgressionCatalog.Original.DefeatExperience(FireAnt.Type)!=160)
                throw new InvalidOperationException("Муравей: защита, уязвимость к холоду или опыт.");
            var actor=ants.First().Copy();
            actor.facing=1;
            var target=new ActorState {id="visitor",level=level,x=actor.x+1.5f,y=actor.y,connected=true,player=true,health=100};
            var roll=new Roll(.6);
            const float dt=1f/30;
            if(!FireAnt.Breathing(actor,target,true,false,dt,roll))throw new InvalidOperationException("Муравей не начал огненную атаку.");
            var shot=FireAnt.Shot(actor,target);
            var definition=WeaponCatalog.Get(FireAnt.Weapon);
            if(shot==null || FireAnt.Shot(actor,target)!=null || definition.damage!=2 || definition.damageType!="fire" ||
                !Mathf.Approximately(definition.cooldown,2*dt) || !Mathf.Approximately(definition.igniteChance,.1f))
                throw new InvalidOperationException("Огонь муравья: урон, поджог или период выстрела.");
            shot.sourceOwner="owner";
            RangedShotPreparation.ValidateOwner(shot,actor,"world",definition,new SmoothWeaponRecoilRule());
            ProjectileLaunch.PrepareOwnerLaunch(shot,definition,.5f,.5f);
            var copy=StateJson.Copy(shot);
            RangedShotPreparation.ValidateReceived(copy,"world");
            ProjectileLaunch.Create(copy,definition);
            if(FireAnt.Breathing(actor,target,false,false,dt,roll) || FireAnt.Breathing(actor,target,true,true,dt,roll))
                throw new InvalidOperationException("Муравей продолжает дышать огнём за преградой или в воде.");
        }

        public static void Check(WorldState original,string level,RoomTrial trial)
        {
            if(trial.id=="ant_breeding")CheckFireAnts(original,level);
            if(trial.id is "buttons1" or "sentinels")
            {
                int count=original.actors.Count(a=>a.level==level && a.actorType.StartsWith("turret2-",StringComparison.Ordinal));
                if(count!=(trial.id=="buttons1"?0:2))throw new InvalidOperationException($"{level}: автономных настенных турелей {count}.");
            }
            TrialDoorChecks.Check(original,level,trial);
            TimedDoorChecks.Check(original,level,trial.id);
            CheckConcealed(original,level,trial.id);
            CheckTerminalSettings(original,level,trial.id);
            if(trial.id is "data" or "director")CheckTerminalAlarm(original,level,trial.id);
            CheckCalm(original,level,trial);
            if(trial.id=="tower2")CheckTowerPlatform(original,level);
            if(trial.targets.Any(t=>t.kind=="unit"))CheckDefeats(original,level);
            CheckHelp(original,level,trial);
            TrialRewardChecks.Check(original,level,trial);
            CheckTerrain(original,level,trial.id);
            if(trial.id=="generator")CheckGenerator(original,level);
            if(trial.id=="pit")CheckBurial(original,level);
            if(trial.id is "sliv" or "turrets")CheckSwitch(original,level,trial.id=="sliv");
            if(trial.id is "scorpions" or "floating")CheckCollapse(original,level,trial.id=="scorpions");
            if(trial.id=="buttons4")
            {
                TypedButtons(StateJson.Copy(original),level,trial);
                return;
            }
            if(trial.id is "director" or "radioactive" || !trial.targets.Any(t=>IsContainer(t)))return;
            var world=StateJson.Copy(original);
            if(trial.id=="doors")Doors(world,level);
            Inspect(world,level);
        }

        static void CheckTowerPlatform(WorldState original,string level)
        {
            var world=StateJson.Copy(original);
            var source=FactoryContentSources.Require(original,level);
            var layout=RoomMechanismContent.Read(source,level);
            // Older tower2 saves had no mechanism patch because all three records were skipped.
            world.movingPlatforms.RemoveAll(p=>p.level==level);
            world.mechanismButtons.RemoveAll(b=>b.level==level);
            if(!world.contentPatches.Remove(layout.patch) || !MechanismContentInstaller.Apply(world,layout) ||
                MechanismContentInstaller.Apply(world,layout))
                throw new InvalidOperationException("Башня: неверная установка механизмов в старом испытании.");
            var type=layout.platformDefinitions.Single();
            var platform=world.movingPlatforms.Single(p=>p.level==level);
            var buttons=world.mechanismButtons.Where(b=>b.level==level).OrderBy(b=>b.y).ToArray();
            if(platform.repeating || platform.groupId!="d1" || buttons.Length!=2 ||
                buttons.Any(b=>b.platformId!=platform.id) || !Mathf.Approximately(platform.End.y,platform.Start.y) ||
                !Mathf.Approximately(Mathf.Abs(platform.End.x-platform.Start.x),26*.8f))
                throw new InvalidOperationException("Башня: неверный маршрут или связь двух кнопок с платформой.");
            PonyAnimationData.Load();
            var actor=Visitor(world,level,"tower-visitor");
            var rider=Visitor(world,level,"tower-rider");
            rider.actorType="pony";rider.pose="idle";rider.health=100;rider.facing=1;
            rider.Position=new Vector2(buttons[0].x,buttons[0].y);
            var operations=new MechanismOperations(world);
            for(int i=0;i<2;i++)
            {
                var button=buttons[i];
                actor.x=button.x;actor.y=button.y;
                double start=i*10;
                var result=operations.TryActivate(actor,button,platform,type,start,button.revision,2,"mechanism:tower-start-"+i);
                if(!result.Changed || platform.segment?.durationSeconds!=5 || platform.segment.fromEndpoint!=i)
                    throw new InvalidOperationException("Башня: кнопка не начала пятисекундную поездку "+result.Reason);
                long sequence=platform.segment.sequence;
                // The platform starts underneath solid masonry. Board after it emerges.
                if(i==0)
                {
                    var top=new MovingPlatformMotion(type).Evaluate(platform,start+1).SupportBounds;
                    rider.Position=new Vector2(top.center.x,top.yMax);
                }
                RideTower(world,platform,type,start+(i==0?1:0),start+2.5,60);
                if(operations.Complete(platform,type,start+2.5,sequence).Changed)
                    throw new InvalidOperationException("Башня: платформа прибыла досрочно.");
                world=StateJson.Copy(world);
                operations=new MechanismOperations(world);
                actor=world.Find(actor.id);
                platform=world.movingPlatforms.Single(p=>p.level==level);
                buttons=world.mechanismButtons.Where(b=>b.level==level).OrderBy(b=>b.y).ToArray();
                RideTower(world,platform,type,start+2.5,start+5,60);
                if(!operations.Complete(platform,type,start+5,sequence).Changed || platform.endpoint!=1-i || platform.segment!=null)
                    throw new InvalidOperationException("Башня: потеряно движение платформы после загрузки.");
            }
            Debug.Log("Tower platform PASS: 26 клеток, 2 кнопки, по 5 с в обе стороны с пассажиром и восстановлением.");
        }

        static void RideTower(WorldState world,MovingPlatformState platform,MovingPlatformDefinition type,double start,double end,int fps)
        {
            string level=platform.level;
            var rider=world.Find("tower-rider");
            using var geometry=new SimulationGeometry(id=>RoomAuthoring.Load(id,world).CreateLayout(false));
            geometry.Reconcile(world);
            var room=geometry.Get(level);
            double now=start;
            using var simulation=new PlatformSimulation(geometry,()=>world,id=>id==level,_=>now,
                id=>id==type.id?type:throw new InvalidOperationException("Неожиданная платформа "+id));
            var motion=new MovementController(room);
            var carry=motion.ObserveEntrySupport(rider);
            ActorBodySupport.Bind(rider,room);
            try
            {
                bool stopped=false;
                for(int frame=0;frame<=(int)((end-start)*fps);frame++)
                {
                    now=start+(double)frame/fps;
                    if(frame>0)
                    {
                        simulation.Step(1d/fps);
                        motion.Step(rider,Vector2.zero,false,1f/fps);
                    }
                    if(!simulation.TrySample(platform.id,out var sample))
                        throw new InvalidOperationException("Нет платформы "+platform.id);
                    var top=sample.SupportBounds;
                    var expected=new Vector2(top.center.x,top.yMax);
                    var hull=Anatomy.Movement(rider);
                    if(!ActorTerrainMotion.IsClear(room,hull,rider.Position))
                        throw new InvalidOperationException($"Башня: пассажир внутри стены в {now:F3}, {rider.Position:F4}.");
                    if(platform.segment.toEndpoint==0 && !ActorTerrainMotion.IsClear(room,hull,expected))
                    {
                        if(!stopped && carry?.Blocked!=true)
                            throw new InvalidOperationException("Башня: нет остановки у стены.");
                        stopped=true;
                    }
                    if(!stopped && (Vector2.Distance(rider.Position,expected)>.01f ||
                       !ActorTerrainMotion.Supported(room,hull,rider.Position)))
                        throw new InvalidOperationException($"Башня: потеря опоры в {now:F3}, пассажир {rider.Position:F4}, платформа {expected:F4}, vy={rider.vy}, blocked={carry?.Blocked}, delta={carry?.LastAppliedDelta}, support={carry?.SupportId}, seq={carry?.ConsumedSequence}, continuous={room.dynamicSurfaces.Pose(0).Continuous}, clear={ActorTerrainMotion.IsClear(room,Anatomy.Movement(rider),rider.Position)}.");
                }
                if(end==platform.segment.EndElapsedSeconds && platform.segment.toEndpoint==0 && !stopped)
                    throw new InvalidOperationException("Башня: не проверена остановка у стены.");
            }
            finally {ActorBodySupport.Unbind(rider);}
        }

        static void CheckCalm(WorldState world,string level,RoomTrial trial)
        {
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var guards=root.Objects.Where(p=>p.Source.Params.TryGetValue("ai",out var ai) && (ai is "quiet" or "stay")).ToArray();
            var exempt=root.Objects.Where(p=>p.Source.Params.ContainsKey("unres")).Select(p=>p.Id).ToArray();
            int expected=trial.id is "data" or "generator" or "lair"?1:0;
            if(exempt.Length!=expected)throw new InvalidOperationException("Изменился состав unres в "+trial.id);
            if(guards.Length==0 && expected==0)return;
            var room=RoomLayout.Load(level,world);
            if((room.ignoresBroadcast?.Count??0)!=expected)throw new InvalidOperationException("Не совпадают исключения тревоги "+trial.id);
            foreach(string id in exempt)
            {
                var npc=StateJson.Copy(world.Find(id));
                var hearing=new NpcPerception(ActorTypes.Get(npc.actorType).perception);
                foreach(bool siren in new[]{true,false})
                {
                    npc.perception=new NpcPerceptionMemory();
                    if(hearing.ListenToBroadcast(room,npc,"check",level,npc.Position,siren)!=HearingResult.Inaudible ||
                       npc.perception.hasKnownPosition)
                        throw new InvalidOperationException("Постовой услышал общий сигнал "+id);
                    npc.id+=":ordinary";
                    if(hearing.ListenToBroadcast(room,npc,"check",level,npc.Position,siren)!=HearingResult.New ||
                       !npc.perception.hasKnownPosition)
                        throw new InvalidOperationException("Обычный NPC пропустил сигнал "+id);
                    npc.id=id;
                }
            }
            if(room.stationaryWhenCalm==null || !room.stationaryWhenCalm.SetEquals(guards.Select(g=>g.Id)))
                throw new InvalidOperationException("Не совпадают посты "+trial.id);
            var random=new System.Random(104);
            foreach(var guard in guards)
            {
                var actor=StateJson.Copy(world.Find(guard.Id));
                var settings=ActorTypes.Get(actor.actorType).raider;
                var mind=new RaiderMind();
                var pony=new PonyMind();
                for(int i=0;i<20;i++)
                {
                    mind.timer=0;
                    pony.clock=pony.calm=0;
                    if(settings.robot)
                        RaiderBrain.Tick(mind,settings,actor,room,default,false,random);
                    else
                        PonyBrain.Tick(pony,mind,settings,actor,room,default,false,random,settings.attacker);
                    if(settings.robot?mind.state==RaiderState.Stroll:!pony.idle)
                        throw new InvalidOperationException("Прогулка до тревоги "+guard.Id);
                }
            }
            Debug.Log($"Trial guard PASS {trial.id}: {guards.Length}");
        }

        internal static void Defeat(WorldState world,string level,string id,double now,DamageReceiver receiver)
        {
            var actor=world.Find(id)??throw new InvalidOperationException("Нет цели "+id);
            if(actor.level!=level || TrialProgress.RecordDefeat(world,actor,now) ||
                !receiver.ApplyContact(actor,"trial-check:"+actor.id,actor.actorType==NpcCreatureBehaviours.Necros?DamageTypes.Laser:DamageTypes.Physical,actor.health*1000f) ||
                !TrialProgress.RecordDefeat(world,actor,now) || TrialProgress.RecordDefeat(world,actor,now))
                throw new InvalidOperationException($"Зачёт {actor.id}: HP={actor.health}, down={actor.down}, целей={world.trials[level].remaining.Count}");
            WorldChanges.Mark(world,actor);
        }

        static void CheckDefeats(WorldState original,string level)
        {
            var world=StateJson.Copy(original);
            var progress=world.trials[level];
            var targets=progress.remaining.Keys.ToArray();
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            for(int i=0;i<targets.Length;i++)
            {
                Defeat(world,level,targets[i],0,receiver);
                if(progress.completed!=(i==targets.Length-1))
                    throw new InvalidOperationException("Неверный момент завершения "+progress.id);
            }
            if(!progress.completed || world.containers.Any(c=>c.level==level && c.trialSealed) ||
                world.doors.Any(d=>d.level==level && d.trialSealed))
                throw new InvalidOperationException("Остались заблокированные награды "+level);
            Debug.Log($"Trial defeats PASS {progress.id}: {targets.Length}");
        }

        static void CheckHelp(WorldState world,string level,RoomTrial trial)
        {
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            var security=FactoryContentSources.Security(world,level);
            foreach(var terminal in root.Objects.Where(p=>p.Source.Type=="remains:obj:termh"))
            {
                var help=security.Panel(terminal.Id);
                var room=root.Prepared.Physics;
                var actor=new ActorState {id="reader",anatomy="pony",player=true,connected=true,level=level,Position=terminal.Position};
                if(help==null || help.kind!=PanelKind.TrialHelp)
                    throw new InvalidOperationException("Не подключён терминал "+terminal.Id);
                var selection=InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),help.area.center,
                    mechanismPoints:security.Panels.Select(p=>new MechanismInteractionPoint(p)).ToArray(),room:room);
                if(selection.kind!=InteractionKind.Panel || selection.id!=help.id)
                    throw new InvalidOperationException($"Терминал {terminal.Id} не выбран, цель {selection.kind}/{selection.id}.");
                var progress=world.trials[level];
                string text=TrialInstructions.Read(progress,room,help.area.center);
                if(!text.Contains(TrialInstructions.Goal(trial)) || text.Contains("trial.goal.") || text.Contains("map:") ||
                    world.factoryPanels.ContainsKey(help.id) || !help.Available(world,actor,room))
                    throw new InvalidOperationException("Подсказка испытания "+trial.id);
                Debug.Log("Trial help PASS "+trial.id);
            }
        }

        static void CheckGenerator(WorldState original,string level)
        {
            var world=StateJson.Copy(original);
            var power=world.mechanismButtons.Single(b=>b.level==level && b.trial?.action=="generator");
            var doors=world.doors.Where(d=>power.doors.Contains(d.id)).ToArray();
            var actor=Visitor(world,level,"mechanic");
            actor.Position=new Vector2(power.x,power.y);
            actor.progression=new CharacterProgression {skills={["repair"]=13}};
            var visitor=Visitor(world,level,"scout");
            visitor.Position=FactoryContentSources.Security(world,level).GeneratorArea.center;
            var controls=FactoryContentSources.CreateTrialControls(world);
            var operations=new MechanismOperations(world);
            int before=world.actors.Count;
            long lamps=world.lampRevision;
            MechanismOperationOutcome Repair(string op)
            {
                op="mechanism:"+op;
                var progress=new ButtonRepairProgress();
                var start=progress.Begin(op,actor,power,power.RepairDuration(3),1.6f);
                if(start.Outcome==ButtonRepairOutcome.Rejected)return MechanismOperationOutcome.Rejected;
                if(progress.Step(actor,power,true,false,1).Outcome!=ButtonRepairOutcome.InProgress)
                    throw new InvalidOperationException("Генератор: ремонт прерван или завершён раньше срока.");
                return operations.ApplyRepair(actor,power,progress.Step(actor,power,true,false,.5).Candidate,1.6f,op).Outcome;
            }
            if(doors.Length!=5 || doors.Count(d=>d.open)!=4 || doors.Any(d=>!d.switchLocked) ||
                power.RepairDuration(3)!=1.5 || Repair("low")==MechanismOperationOutcome.Changed ||
                controls.Step(new[]{visitor},_=>1) || world.actors.Count!=before)
                throw new InvalidOperationException($"Генератор до запуска: двери {doors.Length}, открыто {doors.Count(d=>d.open)}, выключено {doors.Count(d=>d.switchLocked)}.");
            actor.progression.skills["repair"]=14;
            if(Repair("start")!=MechanismOperationOutcome.Changed || !power.pressed || world.lampRevision!=lamps+1 ||
                doors.Any(d=>d.switchLocked || d.open) || Repair("again")==MechanismOperationOutcome.Changed ||
                !controls.Step(new[]{visitor},_=>2) || world.actors.Count!=before+3 || world.trials[level].completed)
                throw new InvalidOperationException($"Генератор после ремонта: активен {power.pressed}, открыто {doors.Count(d=>d.open)}, подкрепление {world.actors.Count-before}.");
            var restored=StateJson.Copy(world);
            FactoryContentSources.CreateTrialControls(restored).Step(new[]{restored.Find(visitor.id)},_=>3);
            if(restored.actors.Count!=before+3 || !restored.mechanismButtons.Single(b=>b.id==power.id).pressed)
                throw new InvalidOperationException("Генератор: повторный выход роботов или сброс питания.");
            Debug.Log("Generator repair PASS: fields, lamps, 3 robots, reload");
        }

        static void CheckSwitch(WorldState original,string level,bool indirect)
        {
            var world=StateJson.Copy(original);
            var room=FactoryContentSources.Require(world,level).CreateLayout(false);
            var security=FactoryContentSources.Security(world,level);
            var panel=security.Panels.Single(p=>p.kind==PanelKind.Trigger);
            var actor=Visitor(world,level,"visitor");
            actor.Position=new Vector2(panel.area.center.x,panel.area.yMin);
            var state=new PanelState();
            if(!panel.Available(world,actor,room) || panel.Attempt(state,actor,null)!=FactoryPanel.Result.Success)
                throw new InvalidOperationException("Недоступная кнопка "+panel.id);
            world.factoryPanels.Add(panel.id,state);
            bool triggered=false;
            security.ActivateSwitch(world,panel.id,hazard=>
            {
                if(!indirect || hazard.id!=level+":0,0:slivA2" ||
                    HazardRules.Detonate(world,hazard,Array.Empty<string>())==null)
                    throw new InvalidOperationException("Ошибка цели кнопки "+panel.id);
                security.OnHazardEvent(world,hazard);
                triggered=true;
            });
            var saved=StateJson.Copy(world);
            var blocks=saved.wallBlocks.Where(b=>b.level==level).ToArray();
            if(triggered!=indirect || panel.Available(saved,actor,room) || saved.trials[level].completed ||
                blocks.Length!=(indirect?3:34) || blocks.Any(b=>!b.Destroyed || b.revision!=1))
                throw new InvalidOperationException("Ошибка обрушения "+level);
            Debug.Log($"Trial trigger PASS {world.trials[level].id}: {blocks.Length}");
        }

        static void CheckBurial(WorldState original,string level)
        {
            var room=FactoryContentSources.Require(original,level).CreateLayout(false);
            var world=StateJson.Copy(original);
            string prefix=level+":0,0:pitU";
            var gates=room.wakeAfterDefeat;
            if(gates?.Count!=6)throw new InvalidOperationException("Нет шести ожидающих гулей "+level);
            var first=world.trials[level].remaining.Keys.Single(id=>!gates.ContainsKey(id));
            for(int stage=0;stage<3;stage++)
            {
                if(stage>0)
                {
                    string previous=stage==1?first:prefix+"1";
                    if(!TrialProgress.Record(world,level,previous,"unit") || TrialProgress.Record(world,level,previous,"unit"))
                        throw new InvalidOperationException("Повторное событие "+previous);
                    world=StateJson.Copy(world);
                }
                for(int i=1;i<=6;i++)
                {
                    var actor=world.Find(prefix+i);
                    int group=i<=3?1:2;
                    if(actor==null || gates[actor.id]!=(group==1?first:prefix+"1"))
                        throw new InvalidOperationException("Неверная связь пробуждения "+prefix+i);
                    bool scripted=ZombieBrain.ScriptedBurial(world,room,actor,out bool started);
                    if(scripted!=(stage<=group) || started!=(stage==group) || ActorPresence.Hidden(actor)!=(stage<group) ||
                        stage>=group && ZombieBrain.ScriptedBurial(world,room,actor,out _))
                        throw new InvalidOperationException($"Этап {stage}: неверное пробуждение {actor.id}");
                }
                if(world.trials[level].completed)throw new InvalidOperationException("Преждевременный зачёт "+level);
            }
            if(!TrialProgress.Record(world,level,prefix+"4","unit") || !world.trials[level].completed ||
                world.trials[level].prizes.Count!=2 ||
                world.containers.Single(c=>world.trials[level].prizes.Contains(c.id)).trialSealed ||
                world.doors.Single(d=>world.trials[level].prizes.Contains(d.id)).trialSealed)
                throw new InvalidOperationException("Закрытая награда "+level);
            Debug.Log("Trial pit PASS: две группы по три, три цели, загрузка между событиями");
        }

        static void CheckCollapse(WorldState original,string level,bool automatic)
        {
            var world=StateJson.Copy(original);
            var source=FactoryContentSources.Require(world,level);
            var layout=source.CreateLayout(false);
            int expected=automatic?43:3;
            // Floating has a separate debris cell outside the two cells linked to the terminal.
            var debris=automatic?null:layout.wallBlocks.Single(b=>b.texture=="texture:tWood").WorldId(level);
            var blocks=world.wallBlocks.Where(b=>b.level==level).ToArray();
            if(layout.wallBlocks.Length!=expected || blocks.Length!=expected || blocks.Any(b=>b.Destroyed))
                throw new InvalidOperationException($"Обрушение {level}: блоков {blocks.Length}/{expected}");
            var first=Visitor(world,level,"outside");
            var second=Visitor(world,level,"inside");
            first.Position=second.Position=new Vector2(layout.right-1,layout.top-1);
            var players=new[]{first,second};
            var controls=FactoryContentSources.CreateTrialControls(world);
            var trial=world.trials[level];
            int remaining=trial.remaining.Count;
            if(controls.Step(players,_=>1))throw new InvalidOperationException("Раннее обрушение "+level);
            if(automatic)
            {
                var cell=layout.wallBlocks[expected/2];
                second.Position=new Vector2(cell.x+cell.width*.5f,cell.y+cell.height);
                second.connected=false;
                if(controls.Step(players,_=>2))throw new InvalidOperationException("Сработал отключённый игрок "+level);
                second.connected=true;
                if(!controls.Step(players,_=>3) || controls.Step(players,_=>4))
                    throw new InvalidOperationException("Ошибка входа второго игрока "+level);
            }
            else
            {
                var security=FactoryContentSources.Security(world,level);
                var panel=security.Panels.Single(p=>p.kind==PanelKind.Data);
                second.Position=new Vector2(panel.area.center.x,panel.area.yMin);
                second.progression=new CharacterProgression();
                second.progression.skills["science"]=20;
                var state=new PanelState();
                if(panel.Available(world,first,layout) || !panel.Available(world,second,layout) ||
                    panel.Attempt(state,second,new System.Random(104))!=FactoryPanel.Result.Success)
                    throw new InvalidOperationException("Нет доступа к кнопке "+panel.id);
                world.factoryPanels.Add(panel.id,state);
                security.ReadData(world,second,panel.id);
                if(panel.Available(StateJson.Copy(world),second,layout))
                    throw new InvalidOperationException("Повторный доступ к панели "+panel.id);
            }
            var restored=StateJson.Copy(world);
            using var geometry=new Remains.Gameplay.SimulationGeometry(_=>source.CreateLayout(false));
            var surviving=geometry.PrepareEntry(restored,level).platforms.Where(p=>p.sourceWallBlockId!=null).ToArray();
            if(blocks.Any(b=>b.id==debris ? b.Destroyed || b.revision!=0 : !b.Destroyed || b.revision!=1) ||
                trial.completed || trial.remaining.Count!=remaining ||
                surviving.Length!=(automatic?0:1) || surviving.Any(p=>p.sourceWallBlockId!=debris) ||
                FactoryContentSources.CreateTrialControls(restored).Step(players,_=>5))
                throw new InvalidOperationException("Ошибка сохранения обрушения "+level);
            Debug.Log($"Trial collapse PASS {trial.id}: {expected}");
        }

        static void CheckTerrain(WorldState original,string level,string id)
        {
            var (count,hp)=id switch
            {
                "labirint"=>(13,40),"ant_breeding"=>(7,40),"platform"=>(6,40),
                "sentinels"=>(4,40),"telekin"=>(5,40),
                "digger"=>(639,100),"sliv"=>(3,1000),"turrets"=>(34,10000),
                "buttons4" or "lasertag" or "lift"=>(2,1),_=>(0,0)
            };
            if(count==0)return;
            var source=FactoryContentSources.Require(original,level);
            var layout=source.CreateLayout(false);
            var art=source.GetComponent<FactoryLevelRoot>().Catalog.Art;
            if(layout.wallBlocks.Length!=count || layout.wallBlocks.Any(b=>b.maxHealth!=hp || b.damageThreshold>hp) ||
                layout.wallBlocks.Select(b=>b.texture).Distinct().Any(t=>art.Texture(t)==null))
                throw new InvalidOperationException($"Область {id}: блоков {layout.wallBlocks.Length}/{count}, ожидается прочность {hp}");
            var world=StateJson.Copy(original);
            using var geometry=new Remains.Gameplay.SimulationGeometry(_=>source.CreateLayout(false));
            int Surfaces(WorldState copy)=>geometry.PrepareEntry(copy,level).platforms.Count(p=>p.sourceWallBlockId!=null);
            var target=world.wallBlocks.First(b=>b.level==level);
            if(Surfaces(world)!=count || target.ApplyContact("test-block",hp)!=WallBlockDamageResult.Destroyed ||
                Surfaces(StateJson.Copy(world))!=count-1)
                throw new InvalidOperationException("Не сохранён пролом "+id);
            Debug.Log($"Trial terrain PASS {id}: {count} × {hp}");
        }

        static bool IsContainer(RoomTrial.Target t)=>t.type is "remains:obj:safe" or "remains:obj:wallsafe" or "remains:obj:chest";

        internal static void ModelUnlock(ContainerState box,ActorState actor)
        {
            actor.progression??=new CharacterProgression();
            actor.progression.skills[LockSkillRules.SkillId(LockSkillRules.Type(box))]=20;
            if(box.trialSealed || box.AlarmArmed || ((InventorySource)box).LockJammed ||
                LockSkillRules.ContainerChance(box,actor.progression)<=0)
                throw new InvalidOperationException($"Цель {box.id} недоступна с навыком 20, сложность {box.lockLevel}");
            // Simulate a successful roll. Opening the lock alone must not advance the trial.
            box.lockLevel=0;
        }

        public static void Inspect(WorldState world,string level)
        {
            var trial=world.trials[level];
            var first=Visitor(world,level,"visitor-1");
            var second=Visitor(world,level,"visitor-2");
            int count=trial.remaining.Count;
            foreach(string id in trial.remaining.Keys.ToArray())
            {
                var box=world.containers.Single(c=>c.id==id);
                first.Position=second.Position=new Vector2(box.x,box.y);
                var request=new ContainerInspectionContext(world,first,box);
                if(ContainerInspectionRules.Apply(world,first,request,true,null,null,out _)!=ContainerInspectChange.Rejected ||
                    !trial.remaining.ContainsKey(id))throw new InvalidOperationException("Зачёт на паузе "+id);
                if(LockSkillRules.IsLocked(box))
                {
                    if(trial.id!="floating" || ContainerInspectionRules.Apply(world,first,request,false,null,null,out _)!=ContainerInspectChange.Rejected)
                        throw new InvalidOperationException("Неожиданный доступ к замку "+id);
                    ModelUnlock(box,first);
                    if(!trial.remaining.ContainsKey(id))throw new InvalidOperationException("Преждевременный зачёт "+id);
                }
                if(ContainerInspectionRules.Apply(world,first,request,false,null,null,out var reason)!=ContainerInspectChange.Changed)
                    throw new InvalidOperationException($"Осмотр {trial.id}/{id}: {reason}, замок {box.lockLevel}");
                long revision=world.revision;
                if(ContainerInspectionRules.Apply(world,second,new ContainerInspectionContext(world,second,box),false,null,null,out _)!=ContainerInspectChange.Unchanged ||
                    world.revision!=revision || trial.remaining.Count!=--count || trial.completed!=(count==0) ||
                    trial.prizes.Any(key=>world.containers.Single(c=>c.id==key).trialSealed==trial.completed))
                    throw new InvalidOperationException("Повторный осмотр изменил состояние "+id);
                (first,second)=(second,first);
            }
            if(!trial.completed)throw new InvalidOperationException("Не завершён осмотр "+trial.id);
            Debug.Log("Trial inspection PASS "+trial.id);
        }

        static void Doors(WorldState world,string level)
        {
            var actor=Visitor(world,level,"switch-tester");
            var ops=new MechanismOperations(world);
            var switches=world.mechanismButtons.Where(b=>b.level==level && b.trial?.action=="swap").OrderBy(b=>b.x).ToArray();
            var reset=world.mechanismButtons.Single(b=>b.level==level && b.trial?.action=="close");
            var doors=world.doors.Where(d=>reset.doors.Contains(d.id)).ToArray();
            if(switches.Length!=7 || doors.Length!=7 || doors.Any(d=>d.CanInteract))
                throw new InvalidOperationException("Неверная группа семи дверей "+level);
            void Press(MechanismButtonState b)
            {
                actor.Position=new Vector2(b.x,b.y);
                var result=ops.TryToggleDoors(actor,b,1,b.revision,"mechanism:"+Guid.NewGuid().ToString("N"));
                if(!result.Changed)throw new InvalidOperationException(b.id+": "+result.Reason);
            }
            Press(switches[2]);
            Press(reset);
            if(doors.Any(d=>d.open))throw new InvalidOperationException("Не сброшена комбинация "+level);
            var room=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>().Prepared.Grid.Rooms.Single();
            const string prefix="remains:decor:h";
            var clue=room.Template.Decor.Single(d=>d.Type==prefix+"109");
            int code=int.Parse(clue.Type.Substring(prefix.Length),System.Globalization.CultureInfo.InvariantCulture);
            for(int i=0;i<switches.Length;i++)
                if((code & (1<<(switches.Length-1-i)))!=0)Press(switches[i]);
            if(doors.Any(d=>!d.open) || world.trials[level].completed)
                throw new InvalidOperationException("Не открылись семь дверей "+level);
        }

        static void TypedButtons(WorldState world,string level,RoomTrial trial)
        {
            var controls=new TrialControls(world);
            var room=FactoryContentSources.Require(world,level).CreateLayout();
            int[] types={5,3,9,10,6,11};
            for(int i=0;i<types.Length;i++)
            {
                var b=world.mechanismButtons.Single(x=>x.id==level+":0,0:buttons4F"+(i+1));
                var center=b.trial.Bounds(b).center;
                bool Hit(string type)=>controls.Flight(level,center-Vector2.right*.1f,center+Vector2.right*.1f,type,room,42);
                var accepted=DamageTypes.FromOriginal(types[i]);
                if(b.trial.manual || Hit(DamageTypes.Bullet) || !Hit(accepted) || Hit(accepted) ||
                    world.trials[level].completed!=(i==types.Length-1))
                    throw new InvalidOperationException($"Не сработал фильтр {b.id}: {accepted}/{b.trial.damageType}");
            }
            Debug.Log("Trial typed buttons PASS "+trial.id);
        }
    }
}
