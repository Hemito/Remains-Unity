using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class RegionChecks
    {
        internal static void CheckInstalledWaves(WorldState original,string level)
        {
            var world=StateJson.Copy(original);
            string trialId=world.trials[level].id;
            var (counts,prizeCount)=trialId switch
            {
                "w_raiders"=>(new[]{3,5,5,5},2),
                "w_zombie"=>(new[]{4,5,5,5},3),
                "w_robots"=>(new[]{6,6,6,5},6),
                "w_encl"=>(new[]{7,5,5,5},2),
                "w_necros"=>(new[]{7,7,5,6},4),
                "w_grif"=>(new[]{6,6,5,4},5),
                _=>throw new InvalidOperationException("Неизвестный состав волн "+trialId)
            };
            int total=counts.Sum(),defeated=0;
            var damage=new DamageReceiver(new PrototypeDamageRule());
            var eliminated=new System.Collections.Generic.List<string>();
            GameLocalization.Initialize();
            var hud=new Remains.Presentation.TrialHud();
            WorldState live=null;
            var sender=new WorldTickComposer();
            var receiver=new WorldTickReceiver();
            void StartSession()
            {
                WorldChanges.Track(world);
                sender=new WorldTickComposer();
                sender.Next(world,part=>WorldChanges.IsMarked(world,part));
                receiver.Reset(StateJson.Copy(world),sender.Seq);
                live=StateJson.Copy(world);
                hud.Refresh(live,level,out _);
                if(hud.Counter!=$"{defeated}/{total}")throw new InvalidOperationException("Счётчик при входе "+trialId);
            }
            WorldState Transfer(bool recovery)
            {
                var tick=sender.Next(world,part=>WorldChanges.IsMarked(world,part));
                if(tick==null)throw new InvalidOperationException("Нет изменений испытания "+level);
                if(recovery)tick.recovery=WorldTickLists.Template(world);
                WorldTick accepted=null;
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,part=>
                {
                    if(receiver.Receive(part,out var received)==WorldTickReceiver.Result.Applied)accepted=received;
                });
                var client=receiver.Canonical;
                var progress=world.trials[level];
                if(accepted==null || accepted.seq!=tick.seq ||
                    StateJson.ToJson(client.trials[level])!=StateJson.ToJson(progress) ||
                    progress.remaining.Keys.Any(id=>client.Find(id)==null) ||
                    eliminated.Any(id=>client.Find(id) is not {down:true,health:0}) ||
                    progress.prizes.Any(id=>client.containers.Single(c=>c.id==id).trialSealed==progress.completed))
                    throw new InvalidOperationException($"Расхождение испытания {level}, тик {tick.seq}");
                // Mirror client applies the parsed tick a second time to a detached live world for prediction and UI.
                live=WorldTickLists.ShallowCopy(live);
                WorldTickApplier.Apply(live,receiver.LastParsed,ValidatedStateCopy.Copy);
                var visible=live.trials[level];
                hud.Refresh(live,level,out string notice);
                if(ReferenceEquals(visible,client.trials[level]) || StateJson.ToJson(visible)!=StateJson.ToJson(progress) ||
                    eliminated.Any(id=>live.Find(id) is not {down:true,health:0}) ||
                    visible.prizes.Any(id=>live.containers.Single(c=>c.id==id).trialSealed==visible.completed) ||
                    hud.Counter!=$"{defeated}/{total}" || (notice!=null)!=visible.completed ||
                    hud.Refresh(live,level,out _))
                    throw new InvalidOperationException($"Клиент {trialId}: тик {tick.seq}, HUD {hud.Counter}, ожидалось {defeated}/{total}, завершено {visible.completed}.");
                WorldChanges.Clear(world);
                if(!recovery)return client;
                var json=receiver.Texts.Composition(accepted.recovery).Json;
                if(json!=StateJson.ToJson(world))throw new InvalidOperationException("Копия восстановления отличается от мира "+level);
                return StateJson.FromJson<WorldState>(json);
            }
            StartSession();
            var plan=FactoryContentSources.Waves(world,level);
            var switchId=world.mechanismButtons.Single(b=>b.level==level && b.trial?.action=="wave").id;
            var button=world.mechanismButtons.Single(b=>b.id==switchId);
            TrialSwitch.Press(world,button,1);
            TrialSwitch.Press(world,button,2);
            int before=world.actors.Count;
            double now=4;
            for(int i=0;i<counts.Length;i++)
            {

                var state=world.trials[level];
                if(state.prizes.Count!=prizeCount || state.prizes.Any(id=>!world.containers.Single(c=>c.id==id).trialSealed) ||
                    plan.Advance(world,state,now-.01) || !plan.Advance(world,state,now) || state.remaining.Count!=counts[i])
                    throw new InvalidOperationException($"Волна {i} не стартовала в {now} на {level}");
                if(trialId=="w_grif")GriffonChecks.Wave(world,level,i,now);
                if(trialId=="w_necros")
                {
                    var sources=new[]{
                        "bloodwing2 bloodwing2 bloodwing2 scorp3 scorp3 bloat5 bloat5",
                        "zombie5 zombie6 zombie7 zombie8 zombie9 bloat6 bloat6",
                        "alicorn1 alicorn2 alicorn3 necros necros",
                        "zombie7 zombie8 zombie9 alicorn3 necros necros"
                    }[i].Split(' ');
                    var catalog=CreatureCatalog.Load();
                    for(int n=0;n<sources.Length;n++)
                    {
                        var actor=world.Find($"{level}:0,0:wave:{i}:{n}");
                        bool elite=i==0 && n==2 || i==3 && n<3;
                        if(actor?.actorType=="bloat5")BloatAttackChecks.CheckShooter(actor);
                        if(actor?.actorType=="bloat6")BloatAttackChecks.CheckBite(actor);
                        if(actor==null || catalog.Require(actor.actorType).sourceId!=sources[n] ||
                            actor.factoryEnemy.trialHero!=elite)
                            throw new InvalidOperationException($"Волна {i+1}, {level}. Ожидался {sources[n]}, получен {actor?.actorType}, элита {elite}.");
                    }
                    if(state.nextWaveAt!=(i==3?0:now+new[]{30,60,80}[i]))
                        throw new InvalidOperationException("Срок следующей волны "+level);
                }
                if(trialId=="w_encl")
                {
                    var sources=new[]{
                        "roller2 roller2 roller2 dron1 dron2 dron3 dron3","encl1 encl1 encl2 encl3 encl4",
                        "hellhound1 dron3 hellhound1 dron3 hellhound1","encl2 encl3 encl4 hellhound1 hellhound1"
                    }[i].Split(' ');
                    var roster=Enumerable.Range(0,counts[i]).Select(n=>world.Find($"{level}:0,0:wave:{i}:{n}")).ToArray();
                    var catalog=CreatureCatalog.Load();
                    if(!roster.Select(a=>catalog.Require(a.actorType).sourceId).SequenceEqual(sources) ||
                        roster.Count(a=>a.factoryEnemy.trialHero)!=new[]{0,1,1,3}[i] ||
                        roster.Any(a=>a.actorType=="hellhound1" && a.inventory.Count(x=>x.definition=="item:kogt")!=(a.factoryEnemy.rolledChampion>0?1:0)) ||
                        state.nextWaveAt!=(i==3?0:now+30*(i+1)))
                        throw new InvalidOperationException($"Неверная волна Анклава {i+1} на {level}");
                }
                if(trialId=="w_robots" && i==2)
                    for(int n=1;n<=6;n++)
                        if(!state.remaining.Keys.Any(id=>world.Find(id).actorType.StartsWith("slaver"+n+"-",StringComparison.Ordinal)))
                            throw new InvalidOperationException("Нет участника slaver"+n);
                Transfer(false);
                foreach(var id in state.remaining.Keys.ToArray())
                {
                    TrialInteractionChecks.Defeat(world,level,id,now,damage);
                    eliminated.Add(id);
                    defeated++;
                    if(i==1 && state.remaining.Count==counts[i]-1)
                    {
                        world=Transfer(true);
                        state=world.trials[level];
                        if(TrialProgress.RecordDefeat(world,world.Find(id),now) || plan.Advance(world,state,now))
                            throw new InvalidOperationException("Повтор цели или волны после восстановления "+level);
                        StartSession();
                    }
                }
                now+=10;
            }
            var saved=Transfer(true);
            var end=saved.trials[level];
            if(!end.completed || saved.actors.Count!=before+counts.Sum() || plan.Advance(saved,end,now) ||
                end.prizes.Any(id=>saved.containers.Single(c=>c.id==id).trialSealed))
                throw new InvalidOperationException("Награды после волн "+level);
            Debug.Log($"{end.id} PASS: тики, клиентский HUD и восстановление, целей {counts.Sum()}, волн {counts.Length}, наград {end.prizes.Count}");
        }

        static void CheckPlates(WorldState original,string level,FactoryLevelRoot root)
        {
            var gun=root.Objects.Single(p=>p.Source.Type=="remains:obj:damshot");
            CheckMagazine(original,level,root,gun,null);
            // Only override the in-memory test fixture. Restore its seeded variant even on failure.
            var parameters=gun.Source.Params;
            bool explicitVariant=parameters.TryGetValue("tr",out string saved);
            try
            {
                int variant=0;
                foreach(string id in new[]{"lshot","hunt","assr","dartgun","flamer"})
                {
                    parameters["tr"]=(++variant).ToString();
                    CheckMagazine(original,level,root,gun,$"weapon:{id}:grade:0");
                }
            }
            finally
            {
                if(explicitVariant)parameters["tr"]=saved;
                else parameters.Remove("tr");
            }
        }

        static void CheckMagazine(WorldState original,string level,FactoryLevelRoot root,FactoryPlacedObject gun,string expected)
        {
            var world=StateJson.Copy(original);
            var plates=root.Objects.Where(p=>p.Source.Type=="remains:obj:trplate").ToArray();
            var visitors=plates.Select(p=>new ActorState {id=p.Id,owner=p.Id,player=true,connected=true,level=level,
                anatomy="pony",Position=p.Position+Vector2.up*.2f}).ToArray();
            var shots=new System.Collections.Generic.List<AttackEvent>();
            var controls=FactoryContentSources.CreateTrialControls(world);
            controls.Shot+=shots.Add;
            controls.Step(visitors,_=>0);
            if(plates.Length!=2 || world.trials[level].guns!=null)throw new InvalidOperationException("Плита сработала в воздухе.");
            for(int i=0;i<2;i++)visitors[i].Position=plates[i].Position;
            controls.Step(visitors,_=>1);
            if(shots.Count==0 || world.trials[level].occupiedSensors.Count!=2)
                throw new InvalidOperationException($"Плиты {level}: выстрелов {shots.Count}, контактов {world.trials[level].occupiedSensors?.Count}.");
            if(expected!=null && shots[0].weapon!=expected)throw new InvalidOperationException("Неверный профиль "+expected);
            var weapon=WeaponCatalog.Get(shots[0].weapon);
            int capacity=weapon.magazineSize==1?3:weapon.magazineSize;
            int burst=shots[0].weapon switch {"weapon:assr:grade:0"=>6,"weapon:flamer:grade:0"=>20,_=>1};
            if(shots.Count!=weapon.Pellets || world.trials[level].guns[gun.Id].pending!=burst-1)
                throw new InvalidOperationException("Две плиты должны запускать одну очередь "+shots[0].weapon);
            world=StateJson.Copy(world);
            controls=FactoryContentSources.CreateTrialControls(world);
            controls.Shot+=shots.Add;
            controls.Step(Array.Empty<ActorState>(),_=>50);
            controls.Step(visitors,_=>1.001);
            if(shots.Count!=weapon.Pellets)throw new InvalidOperationException("Повтор при загрузке или в пустой комнате.");
            visitors[0].connected=false;
            double now=2;
            for(int i=0;i<burst+1;i++)controls.Step(visitors,_=>now++);
            if(shots.Count!=weapon.Pellets*burst)throw new InvalidOperationException("Повтор при удержании плиты.");
            var state=world.trials[level].guns[gun.Id];
            for(int i=0;i<capacity/burst+2;i++)
            {
                visitors[1].Position=Vector2.zero;
                controls.Step(visitors,_=>now++);
                visitors[1].Position=plates[i%2].Position;
                for(int j=0;j<burst;j++)controls.Step(visitors,_=>now++);
            }
            if(shots.Count!=capacity*weapon.Pellets || shots.Select(s=>s.id).Distinct().Count()!=shots.Count ||
                state.fired!=capacity || state.pending!=0)throw new InvalidOperationException("Ошибка общего магазина "+gun.Id);
            for(int i=0;i<shots.Count;i++)
            {
                var shot=shots[i];
                var flight=ProjectileLaunch.Create(shot,weapon);
                int first=i-i%weapon.Pellets;
                if(shot.attacker!=gun.Id || shot.level!=level || flight.owner!=visitors[first==0?0:1].owner ||
                    shot.volley!=(first==i?null:shots[first].id) || (shot.endX>shot.originX)!=gun.Room.Cell.Mirror)
                    throw new InvalidOperationException("Ошибка траектории или владельца "+shot.id);
            }
            Debug.Log($"Плиты PASS {level}, {state.profile}, очередь {burst}, магазин {capacity}, полётов {shots.Count}.");
        }

        static void CheckLaserSignals(WorldState original,string level,FactoryLevelRoot root)
        {
            var sensors=root.Objects.Where(p=>p.Source.Type=="remains:obj:trlaser" &&
                !p.Source.Params.ContainsKey("allact")).ToArray();
            int guards=root.Prepared.Trial.id=="platform"?1:5;
            if(sensors.Length!=(guards==1?1:19) || sensors.Count(p=>TrialSensors.OwnsGuard(p.Source))!=guards)
                throw new InvalidOperationException("Состав сигнализации "+level);
            var room=root.Authoring.CreateLayout(false);
            var world=StateJson.Copy(original);
            var players=new[]{new ActorState {id="laser-test",player=true,connected=true,level=level,anatomy="pony"}};
            int pulses=0;
            var ids=new System.Collections.Generic.HashSet<string>();
            void Pulse(string id,string where,Vector2 origin,bool noise)
            {
                var point=sensors.Single(p=>p.Id==id);
                if(!noise || where!=level || point.Position!=origin || !ids.Add(id))
                    throw new InvalidOperationException($"Повтор или неверный источник шума {id}.");
                pulses++;
                if(!TrialSensors.OwnsGuard(point.Source))return;
                var guard=StateJson.Copy(world.Find(id+":guard"));
                if(guard==null || guard.y<=origin.y || Mathf.Abs(guard.x-origin.x)>.01f ||
                    room.TurretSightScale(guard)!=0 || guard.health<=0)
                    throw new InvalidOperationException("Нет охраны над датчиком "+id);
                var policy=new NpcPerception(ActorTypes.Get(guard.actorType).perception);
                if(policy.ListenToBroadcast(room,guard,id,where,origin,false,true)!=HearingResult.New)
                    throw new InvalidOperationException("Охрана не слышит датчик "+id);
            }
            var control=FactoryContentSources.CreateTrialControls(world);
            control.LaserTriggered+=Pulse;
            foreach(var sensor in sensors)
            {
                players[0].Position=sensor.Position;
                control.Step(players,_=>1);
                if(!ids.Contains(sensor.Id))throw new InvalidOperationException("Не сработал лазер "+sensor.Id);
                control.Step(players,_=>2);
                if(sensor==sensors[0])
                {
                    world=StateJson.Copy(world);
                    control=FactoryContentSources.CreateTrialControls(world);
                    control.LaserTriggered+=Pulse;
                    control.Step(players,_=>3);
                }
                players[0].Position=Vector2.zero;
                control.Step(players,_=>4);
                ids.Clear();
            }
            if(pulses<sensors.Length || AudioClipSource.Load(AudioClipSource.ExportedPrefix+TrialSensors.LaserSound).samples<=0)
                throw new InvalidOperationException("Лазер без сигнала "+level);
            Debug.Log($"Сигнализация PASS {level}, датчиков {sensors.Length}, охрана {guards}.");
        }

        static void CheckLaserDoors(WorldState original,string level,FactoryLevelRoot root)
        {
            var sensors=root.Objects.Where(p=>p.Source.Type=="remains:obj:trlaser" &&
                p.Source.Params.TryGetValue("allact",out var action) && action=="open").ToArray();
            if(sensors.Length!=7)throw new InvalidOperationException("Лазертаг: датчиков проходов "+sensors.Length);
            var world=StateJson.Copy(original);
            world.actors.RemoveAll(a=>a.level==level);
            world.props.RemoveAll(p=>p.level==level);
            world.containers.RemoveAll(c=>c.level==level);
            var players=new[]{new ActorState {id="first",player=true,connected=true,level=level,anatomy="pony"},
                new ActorState {id="second",player=true,connected=true,level=level,anatomy="pony"}};
            var controls=FactoryContentSources.CreateTrialControls(world);
            double now=0;
            foreach(var sensor in sensors)
            {
                string group=sensor.Source.Params["allid"];
                var ids=root.Objects.Where(p=>p.Source.Params.TryGetValue("allid",out var g) && g==group).Select(p=>p.Id).ToHashSet();
                var doors=world.doors.Where(d=>ids.Contains(d.id)).ToArray();
                if(doors.Length!=(group=="d1"?1:2))throw new InvalidOperationException("Лазертаг: группа "+group);
                players[0].Position=players[1].Position=sensor.Position;
                bool? alarm=null;
                void Signal(string id,string where,Vector2 origin,bool noise){if(id==sensor.Id)alarm=noise;}
                controls.LaserTriggered+=Signal;
                now+=10;
                if(!controls.Step(players,_=>now) || alarm!=(group=="d1") || doors.Any(d=>!d.open || d.closeAt!=now+d.closeDelay) ||
                    world.trials[level].occupiedSensors?.Count!=1)
                    throw new InvalidOperationException("Лазертаг: не открыт проход или неверная тревога "+sensor.Id);
                controls.LaserTriggered-=Signal;
                players[0].Position=Vector2.zero;
                world=StateJson.Copy(world);
                controls=FactoryContentSources.CreateTrialControls(world);
                bool repeated=controls.Step(players,_=>now+1);
                var loaded=world.doors.Where(d=>ids.Contains(d.id)).ToArray();
                if(repeated || loaded.Any(d=>Math.Abs(d.closeAt-now-d.closeDelay)>1e-8))
                    throw new InvalidOperationException($"Лазертаг {sensor.Id}: повтор {repeated}, время {now}, сроки "+string.Join(",",loaded.Select(d=>$"{d.closeAt:R}/{d.closeDelay:R}")));
                players[1].Position=Vector2.zero;
                if(!controls.Step(players,_=>now+6) || world.doors.Any(d=>ids.Contains(d.id) && d.open) ||
                    world.trials[level].occupiedSensors.Count!=0)
                    throw new InvalidOperationException("Лазертаг: проход не закрылся "+sensor.Id);
                players[1].Position=sensor.Position;
                if(!controls.Step(players,_=>now+7) || world.doors.Any(d=>ids.Contains(d.id) && !d.open))
                    throw new InvalidOperationException("Лазертаг: повторный вход "+sensor.Id);
                players[1].Position=Vector2.zero;
                now+=13;
                controls.Step(players,_=>now);
            }
            var occupied=world.trials[level].occupiedSensors;
            players[0].Position=players[1].Position=sensors[0].Position;
            if(!controls.Step(players,_=>now) || occupied.Count!=1)
                throw new InvalidOperationException("Лазертаг: не начата проверка отключения.");
            ActorSessionRules.Disconnect(players[0]);
            if(controls.Leave(level,players) || occupied.Count!=1)
                throw new InvalidOperationException("Лазертаг: потерян контакт напарника.");
            ActorSessionRules.Disconnect(players[1]);
            if(!controls.Leave(level,players) || occupied.Count!=0 || controls.Leave(level,players))
                throw new InvalidOperationException("Лазертаг: датчик занят после отключения группы.");
            ActorSessionRules.Connect(players[0],"first");
            ActorSessionRules.Connect(players[1],"second");
            players[1].Position=Vector2.zero;
            if(!controls.Step(players,_=>now+10) || occupied.Count!=1)
                throw new InvalidOperationException("Лазертаг: повторное подключение не активировало датчик.");
            ActorSessionRules.Disconnect(players[0]);
            if(!controls.Leave(level,players) || occupied.Count!=0)
                throw new InvalidOperationException("Лазертаг: напарник вне датчика удержал контакт.");
            players[1].Position=sensors[0].Position;
            if(!controls.Step(players,_=>now+11) || occupied.Count!=1)
                throw new InvalidOperationException("Лазертаг: пропущен вход напарника между тактами.");
            Debug.Log("Laser doors PASS: 7 sensors, 3 doors, overlap, reload, disconnect and re-entry");
        }

        static void CheckExit(WorldState original,string level,RoomTrial trial)
        {
            var world=StateJson.Copy(original);
            var expected=trial.id=="robots"?10:3;
            var doors=world.doors.Where(d=>d.level==level && !d.trialSealed && !d.Destroyed).ToArray();
            foreach(var door in doors){TrialSwitch.SetOpen(world,door,true,0);door.Validate();door.closeAt=57;}
            // Isolate occupancy from the placement of the original NPCs.
            world.actors.RemoveAll(a=>a.level==level);
            world.props.RemoveAll(p=>p.level==level);
            world.containers.RemoveAll(c=>c.level==level);
            var controls=FactoryContentSources.CreateTrialControls(world);
            var players=new[]{new ActorState {player=true,connected=true,level="hub"},
                new ActorState {player=true,connected=true,level=level}};
            if(controls.Leave(level,players) || doors.Any(d=>!d.open))
                throw new InvalidOperationException("Выход напарника закрыл группу "+level);
            players[1].level="hub";
            if(!controls.Leave(level,players) || doors.Count(d=>!d.open)!=expected ||
                doors.Any(d=>d.closeAt!=(d.open?57:0)) || controls.Leave(level,players))
                throw new InvalidOperationException($"Выход {level}: закрыто {doors.Count(d=>!d.open)}/{expected}");
            var restored=StateJson.Copy(world);
            if(restored.doors.Count(d=>d.level==level && !d.open && !d.trialSealed && !d.Destroyed)!=expected)
                throw new InvalidOperationException("Потеря состояния дверей "+level);
            var blocked=doors.First(d=>!d.open);
            TrialSwitch.SetOpen(world,blocked,true,0);
            var obstruction=new PropState {id="exit-check",level=level,hasPhysicalBody=true,
                x=blocked.Bounds.center.x,y=blocked.Bounds.center.y,width=.2f,height=.2f};
            world.props.Add(obstruction);
            if(controls.Leave(level,players) || !blocked.open)
                throw new InvalidOperationException("Закрыт занятый проём "+blocked.id);
            world.props.Remove(obstruction);
            if(!controls.Leave(level,players) || blocked.open)
                throw new InvalidOperationException("Не закрылся свободный проём "+blocked.id);
            Debug.Log($"Exit PASS {trial.id}: {expected}, occupancy PASS");
        }

        static void CheckData(WorldState world,string level)
        {
            var security=FactoryContentSources.Security(world,level);
            var terminals=security.Panels.Where(p=>p.kind==PanelKind.Data).ToArray();
            if(terminals.Length!=5)throw new InvalidOperationException("Состав терминалов "+level);
            var actor=new ActorState {id="data-tester",level=level,health=100,progression=new CharacterProgression()};
            var target=world.trials[level].remaining.Keys.Single();
            var rolls=new System.Random(104);
            var failed=new PanelState();
            if(security.Panel(target).Attempt(failed,actor,rolls)!=FactoryPanel.Result.Retry || failed.remaining!=3)
                throw new InvalidOperationException("Число попыток терминала "+target);
            actor.progression.skills["science"]=20;
            foreach(var terminal in terminals.OrderBy(p=>p.id==target))
            {
                if(world.trials[level].completed)throw new InvalidOperationException("Преждевременный зачёт "+target);
                var state=new PanelState();
                if(terminal.Attempt(state,actor,rolls)!=FactoryPanel.Result.Success)
                    throw new InvalidOperationException("Ошибка доступа "+terminal.id);
                world.factoryPanels.Add(terminal.id,state);
                security.ReadData(world,actor,terminal.id);
            }
            if(!world.trials[level].completed || world.doors.Count(d=>d.level==level && d.open)!=6 ||
                actor.inventory.Count(i=>i.definition=="item:data_eqd" || i.definition=="item:bdpass")!=2)
                throw new InvalidOperationException("Прогресс или награды терминалов "+level);
            Debug.Log("Trial data terminals PASS");
        }

        static void CheckPlatforms(WorldState world,string level)
        {
            var platforms=world.movingPlatforms.Where(p=>p.level==level).ToArray();
            if(platforms.Length!=7 || platforms.Any(p=>!p.repeating))throw new InvalidOperationException("Неверная группа платформ "+level);
            var button=world.mechanismButtons.Single(b=>b.level==level && b.platformId!=null);
            var lead=platforms.Single(p=>p.id==button.platformId);
            var type=MechanismCatalogAsset.Load().Platform(lead.definition).CreateDefinition();
            var actor=new ActorState {id="region-tester",connected=true,player=true,health=100,level=level,x=button.x,y=button.y};
            world.actors.Add(actor);
            var operations=new MechanismOperations(world);
            var result=operations.TryActivate(actor,button,lead,type,12,button.revision,2,"mechanism:region-test");
            world.actors.Remove(actor);
            if(!result.Changed)throw new InvalidOperationException(result.Reason);
            var motion=new MovingPlatformMotion(type);
            foreach(var p in StateJson.Copy(platforms))
            {
                double half=p.waitSeconds+p.travelSeconds;
                if(p.segment?.startElapsedSeconds!=12 || motion.Evaluate(p,12).Anchor!=p.Start ||
                    motion.Evaluate(p,12+half).Anchor!=p.End || motion.Evaluate(p,12+half*2).Anchor!=p.Start ||
                    motion.Evaluate(p,12+p.waitSeconds+p.travelSeconds*.5).Anchor!=(p.Start+p.End)*.5f)
                    throw new InvalidOperationException("Цикл платформы "+p.id);
            }
            Debug.Log("Trial platform cycles PASS");
        }

        static void CheckFlow(RoomLift field)
        {
            var prefab=GameAssets.Load<Remains.Presentation.LiftFlowView>(Remains.Presentation.LiftFlowView.Resource);
            var view=UnityEngine.Object.Instantiate(prefab);
            try
            {
                view.Bind(field);
                view.Refresh(true);
                if(!field.Active)
                {
                    if(view.stream.particleCount>0 || !view.stream.isStopped)throw new InvalidOperationException("Поток в выключенной шахте");
                    return;
                }
                var buffer=new ParticleSystem.Particle[view.stream.main.maxParticles];
                int count=view.stream.GetParticles(buffer);
                if(count==0 || !view.stream.isPaused)throw new InvalidOperationException("Пустой поток или не работает пауза, частиц "+count);
                float low=1,high=0;
                foreach(var particle in buffer.Take(count))
                {
                    Vector2 point=view.transform.TransformPoint(particle.position);
                    if(!field.Bounds.Contains(point))throw new InvalidOperationException($"Частица {point} вне шахты {field.Bounds}");
                    float fraction=(point.y-field.Bounds.yMin)/field.Bounds.height;
                    low=Mathf.Min(low,fraction);high=Mathf.Max(high,fraction);
                }
                if(high<.75f || low>.25f)throw new InvalidOperationException($"Поток заполнен частично: {count}, {low}–{high}");
                view.Refresh(false);
                if(!view.stream.isPlaying)throw new InvalidOperationException("Поток не возобновился");
                Debug.Log($"Lift flow PASS {count}, {low:F2}–{high:F2}");
            }
            finally {UnityEngine.Object.DestroyImmediate(view.gameObject);}
        }
        static void CheckLifts(WorldState world,RoomAuthoring source,string level,int expected)
        {
            var room=source.CreateLayout();
            room.BindLifts(world,level);
            if(room.lifts.Length!=expected)throw new InvalidOperationException($"Подъёмники {level}: {room.lifts.Length}/{expected}");
            var initial=room.lifts.Select(l=>l.Active).ToArray();
            if(expected==2 && initial.Count(x=>x)!=1)throw new InvalidOperationException("Обе шахты имеют одинаковое состояние");
            var control=world.mechanismButtons.SingleOrDefault(b=>b.level==level && b.trial?.action=="lift");
            if(control!=null)
            {
                var visitor=new ActorState {id="lift-tester",connected=true,player=true,health=100,level=level,x=control.x,y=control.y};
                world.actors.Add(visitor);
                var operations=new MechanismOperations(world);
                string operation="mechanism:lift-test:"+level;
                long revision=control.revision;
                var pressed=operations.TryToggleDoors(visitor,control,2,revision,operation,1);
                operations.TryToggleDoors(visitor,control,2,revision,operation,1);
                world.actors.Remove(visitor);
                if(!pressed.Changed || control.revision!=revision+1 || !control.pressed)
                    throw new InvalidOperationException("Ошибка переключения "+level+": "+pressed.Reason);
                var restored=StateJson.Copy(control);
                var snapshot=new WorldState();
                snapshot.mechanismButtons.Add(restored);
                room.BindLifts(snapshot,level);
                if(room.lifts.Where((l,i)=>initial[i]==l.Active).Any())throw new InvalidOperationException("Переключение шахт потеряно "+level);
                TrialSwitch.Press(world,control,2);
            }
            var settings=MovementSettings.Load();
            RoomSurfaces.Prepare(room);
            void Ride(RoomLift lift)
            {
                var hull=Anatomy.Movement("pony");
                var start=new Vector2(lift.Bounds.center.x,lift.Bounds.yMin+.03f);
                while(start.y<lift.Bounds.center.y && !ActorTerrainMotion.IsClear(room,hull,start))start.y+=.05f;
                if(!ActorTerrainMotion.IsClear(room,hull,start))throw new InvalidOperationException("Нет входа в шахту "+level);
                var rider=new ActorState {id="lift-rider",connected=true,player=true,health=100,anatomy="pony",level=level,Position=start};
                var controller=new Remains.Gameplay.MovementController(room,settings);
                float peak=rider.y;
                for(int frame=0;frame<480 && rider.y<lift.Bounds.yMax;frame++)
                {
                    controller.Step(rider,Vector2.zero,false,1f/60);
                    peak=Mathf.Max(peak,rider.y);
                }
                Debug.Log($"Lift ride {level}, start={start}, peak={peak:F2}, top={lift.Bounds.yMax:F2}, height={hull.height:F2}");
                if(peak<lift.Bounds.yMax)throw new InvalidOperationException($"Нет подъёма {level}: {start} -> {rider.Position}, bounds={lift.Bounds}");
            }
            foreach(var lift in room.lifts)
            {
                CheckFlow(lift);
                if(lift.Active)Ride(lift);
                var point=lift.Bounds.center;
                float scale=room.GravityAt(point);
                var actor=new ActorState();
                float step=Remains.Gameplay.VerticalMotion.Step(actor,false,false,.02f,settings,scale);
                if(lift.Active!=(step>0) || lift.Active!=(actor.vy>0) || room.GravityAt(lift.Bounds.max+Vector2.one)!=1)
                    throw new InvalidOperationException("Неверная тяга "+level);
            }
            room.BindLifts(world,level);
            if(control!=null)foreach(var lift in room.lifts){CheckFlow(lift);if(lift.Active)Ride(lift);}
            if(!room.lifts.Select(l=>l.Active).SequenceEqual(initial))throw new InvalidOperationException("Шахты не вернулись "+level);
            Debug.Log($"Lift PASS {level}, fields={expected}, switch={control!=null}");
        }
        internal static void CheckPortals(RoomAuthoring source,string trial)
        {
            int expected=trial switch {"labirint"=>7,"lift"=>3,"sentinels"=>3,"pit"=>1,"grav"=>2,_=>0};
            var room=source.CreateLayout(false);
            if(room.portals.Length!=expected)throw new InvalidOperationException($"Порталы {trial}: {room.portals.Length}/{expected}");
            foreach(var portal in room.portals)
            {
                var feet=new Vector2(portal.Bounds.center.x,portal.Bounds.yMin+.01f);
                var actor=new ActorState {id="visitor",anatomy="pony",player=true,connected=true,Position=feet};
                var controller=new Remains.Gameplay.MovementController(room);
                int jumps=0;
                controller.PositionRecovered+=_=>jumps++;
                controller.Step(actor,Vector2.zero,false,1f/60);
                if(jumps!=1 || Vector2.Distance(actor.Position,portal.Destination)>.05f || actor.mana!=100)
                    throw new InvalidOperationException($"Портал {trial}/{portal.Id} {feet} → {portal.Destination}, позиция {actor.Position}, переходов {jumps}");
                controller.Step(actor,Vector2.zero,false,1f/60);
                if(jumps!=1)throw new InvalidOperationException("Повторный перенос "+portal.Id);
                actor.Position=feet;
                actor.player=false;
                if(portal.TryEnter(room,actor))throw new InvalidOperationException("Перенос NPC "+portal.Id);
                actor.player=true;
                var blocked=new RoomPortal(portal.Id,portal.Bounds,new Vector2(room.left-1,room.bottom));
                if(blocked.TryEnter(room,actor) || actor.Position!=feet)throw new InvalidOperationException("Перенос за границу "+portal.Id);
            }
            if(expected==0)return;
            var prefab=GameAssets.Load<Remains.Presentation.LiftFlowView>(Remains.Presentation.LiftFlowView.Resource);
            var view=UnityEngine.Object.Instantiate(prefab);
            try
            {
                var field=room.portals[0];
                view.Bind(field);
                view.Refresh(true);
                if(!view.stream.isPaused || view.stream.particleCount==0 ||
                    Vector2.Distance(view.transform.localPosition,new Vector2(field.Bounds.center.x,field.Bounds.yMin))>.001f ||
                    Mathf.Abs(view.stream.main.startLifetime.constant*view.stream.velocityOverLifetime.y.constant-field.Bounds.height)>.001f)
                    throw new InvalidOperationException("Ошибка эффекта портала "+field.Id);
                view.Refresh(false);
                if(!view.stream.isPlaying)throw new InvalidOperationException("Эффект портала остался на паузе "+field.Id);
            }
            finally {UnityEngine.Object.DestroyImmediate(view.gameObject);}
            Debug.Log($"Порталы PASS {trial}: {expected}");
        }

        static void CheckRooms(WorldState world,RoomAuthoring main,string parent,int trials)
        {
            var gates=RoomTravelPointAuthoring.ReadAll(main,parent).Where(p=>p.kind==TravelPointKind.Interior && !WorldFactories.IsExitRoom(p.destination)).ToArray();
            int found=0,cryoCount=0;
            var failures=new System.Collections.Generic.List<string>();
            foreach(var group in gates.GroupBy(p=>p.destination))
            {
                string level=group.Key;
                try
                {
                    FactoryContentSources.Prepare(world,level);
                    var room=FactoryContentSources.Require(world,level);
                    var batch=RoomContentBatch.Read(room,level);
                    RoomContentInstaller.Apply(world,batch);
                    if(RoomContentInstaller.Apply(world,batch))throw new InvalidOperationException("Повторная установка "+level);
                    var cryo=room.GetComponent<FactoryLevelRoot>().Objects.Where(p=>p.Source.Type=="remains:obj:slime" &&
                        p.Source.Params.TryGetValue("tr",out var variant) && variant=="1").ToArray();
                    if(cryo.Length>0)
                    {
                        if(cryo.Any(p=>world.Find(p.Id)?.actorType!="cryoslime") ||
                            !cryo.Select(p=>p.Id).OrderBy(id=>id).SequenceEqual(batch.npcs.expansion.additions.OrderBy(id=>id)))
                            throw new InvalidOperationException("Криолаборатория: неверный состав NPC "+level);
                        cryoCount+=cryo.Length;
                    }
                    var points=RoomTravelPointAuthoring.ReadAll(room,level);
                    InteriorTravelChecks.CheckFinish(world,room,points,group.First());
                    if(points.Count(p=>p.kind!=TravelPointKind.TrialFinish)!=group.Count())throw new InvalidOperationException("Не совпадают двери "+level);
                    foreach(var gate in group)
                    {
                        var back=points.Single(p=>p.id==gate.arrivalPoint && p.arrivalPoint==gate.id && p.destination==parent);
                        InteriorTravelChecks.CheckRoundTrip(world,gate,back);
                    }
                    var trial=room.GetComponent<FactoryLevelRoot>().Prepared.Trial;
                    if(trial==null)continue;
                    WaterChecks.Check(room,trial.id=="floating");
                    CheckPortals(room,trial.id);
                    TrialInteractionChecks.Check(world,level,trial);
                    var progress=world.trials[level];
                    if(progress.id!=trial.id || progress.remaining.Count!=trial.targets.Length || progress.completed)
                        throw new InvalidOperationException("Ошибка начального состояния "+trial.id);
                    if(trial.id=="turrets")
                    {
                        CheckPlates(world,level,room.GetComponent<FactoryLevelRoot>());
                        var button=world.mechanismButtons.Single(b=>b.level==level && b.groupId=="d1");
                        TrialSwitch.Press(world,button,1);
                        if(button.doors.Count!=2 || button.doors.Any(id=>!world.doors.Single(d=>d.id==id).open))
                            throw new InvalidOperationException("Не открылись решётки "+level);
                    }
                    if(trial.id is "robots" or "lasertag")CheckExit(world,level,trial);
                    if(trial.id is "lasertag" or "platform")CheckLaserSignals(world,level,room.GetComponent<FactoryLevelRoot>());
                    if(trial.id=="lasertag")CheckLaserDoors(world,level,room.GetComponent<FactoryLevelRoot>());
                    if(trial.waves.Length>0)CheckInstalledWaves(world,level);
                    if(trial.id=="data")CheckData(world,level);
                    if(trial.id is "robots" or "sentinels")
                    {
                        var bots=world.actors.Where(a=>progress.remaining.ContainsKey(a.id)).ToArray();
                        if(trial.id=="sentinels")
                        {
                            if(bots.Length!=2 || bots.Any(a=>!a.actorType.StartsWith("sentinel-",StringComparison.Ordinal)))
                                throw new InvalidOperationException("Стражи: не установлены две обязательные цели "+level);
                        }
                        else if(bots.Count(a=>a.actorType.StartsWith("protect-",StringComparison.Ordinal))!=2 ||
                            bots.Count(a=>a.actorType.StartsWith("eqd-",StringComparison.Ordinal))!=1 ||
                            bots.Count(a=>a.actorType.StartsWith("gutsy-",StringComparison.Ordinal))!=2 ||
                            bots.Count(a=>a.actorType.StartsWith("robobrain-",StringComparison.Ordinal))!=1 || bots.Length!=6)
                            throw new InvalidOperationException("Роботы: неверный состав целей "+string.Join(",",bots.Select(a=>a.actorType)));
                        var snapshot=StateJson.Copy(world);
                        int last=bots.Length-1;
                        for(int i=0;i<=last;i++)
                        {
                            if(i==last)snapshot=StateJson.Copy(snapshot);
                            if(!TrialProgress.Record(snapshot,level,bots[i].id,"unit") ||
                                TrialProgress.Record(snapshot,level,bots[i].id,"unit"))
                                throw new InvalidOperationException("Роботы: неверный зачёт "+bots[i].id);
                            var trialState=snapshot.trials[level];
                            if(trialState.completed!=(i==last) || trialState.remaining.Count!=last-i ||
                                snapshot.doors.Single(d=>trialState.prizes.Contains(d.id)).trialSealed!=(i<last) ||
                                snapshot.containers.Single(c=>trialState.prizes.Contains(c.id)).trialSealed!=(i<last))
                                throw new InvalidOperationException("Роботы: блокировка призов после цели "+bots[i].id);
                        }
                        Debug.Log($"{trial.id} PASS: целей {bots.Length}, восстановление, дверь и сейф");
                    }
                    if(trial.id is "data" or "lift" or "sentinels")CheckLifts(world,room,level,1);
                    if(trial.id=="platform")CheckPlatforms(world,level);
                    found++;
                }
                catch(Exception error)
                {
                    failures.Add(level);
                    Debug.LogError($"Region failure {level}: {error}");
                }
            }
            if(failures.Count>0 || found!=trials)throw new InvalidOperationException($"Переходы {parent}, испытаний {found}/{trials}, ошибки {string.Join(", ",failures)}");
            if(parent==WorldFactories.Stable && cryoCount!=10)throw new InvalidOperationException("Криослизни: "+cryoCount);
            Debug.Log($"Region routes PASS {parent}: pairs={gates.Length}, trials={found}");
        }

        static void CheckExits(WorldState world,RoomAuthoring main,string parent)
        {
            var gates=RoomTravelPointAuthoring.ReadAll(main,parent).Where(p=>WorldFactories.IsExitRoom(p.destination)).ToArray();
            if(gates.Length!=(parent==WorldFactories.Sewer?3:2))throw new InvalidOperationException("Выходы "+parent);
            foreach(var gate in gates)
            {
                string level=gate.destination;
                FactoryContentSources.Prepare(world,level);
                var room=FactoryContentSources.Require(world,level);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                var points=RoomTravelPointAuthoring.ReadAll(room,level);
                var back=points.Single(p=>p.id==gate.arrivalPoint && p.arrivalPoint==gate.id && p.destination==parent);
                var next=points.Single(p=>p.kind==TravelPointKind.Exit);
                InteriorTravelChecks.CheckRoundTrip(world,gate,back);
                var actor=new ActorState {level=level,player=true,connected=true,anatomy="pony",Position=next.Bounds.center};
                InteriorTravelChecks.CheckPointer(world,next,actor,points);
                if(Remains.Presentation.InteractionHint.TravelTitle(gate,false)!=Remains.Presentation.InteractionHint.TravelTitle(next,false))
                    throw new InvalidOperationException("Разные направления у дверей "+level);
                if(FactoryArrival.Rejection(room.GetComponent<FactoryLevelRoot>().Prepared.Physics,Anatomy.Movement("pony"),back.Arrival)!=null ||
                    FactoryArrival.Rejection(main.GetComponent<FactoryLevelRoot>().Prepared.Physics,Anatomy.Movement("pony"),gate.Arrival)!=null ||
                    TravelRules.Rejection(actor,level,next.destination,0,0,false,next)!=null ||
                    TravelRules.Rejection(actor,level,next.destination,0,0)==null)
                    throw new InvalidOperationException("Проверка перехода "+level);
            }
        }

        static void CheckRegionalNests(WorldState source,FactoryLevelRoot root,NpcLayout layout)
        {
            string level=layout.level;
            var ids=root.Objects.Where(p=>p.Source.Type=="remains:obj:ebloat").Select(p=>p.Id).ToHashSet();
            var nests=Additions(layout,"base:factory-generated:creatures-v24");
            var vortex=source.actors.Where(actor=>actor.level==level && actor.actorType=="vortex").Select(actor=>actor.id).ToHashSet();
            if(vortex.Count>0 && !vortex.SetEquals(Additions(layout,"base:factory-generated:creatures-v26")))
                throw new InvalidOperationException("Не совпадают добавленные Вертушки "+level);
            if(ids.Count==0 || !ids.SetEquals(nests) || ids.Any(id=>source.Find(id)?.actorType!="ebloat"))
                throw new InvalidOperationException($"Гнёзда {level}: ожидалось {ids.Count}, версия {layout.patch}, добавлено {nests.Length}.");
            var world=StateJson.Copy(source);
            var plan=new TrialNestPlan(world);
            var visitor=new ActorState {level=level,player=true,connected=true};
            int before=world.actors.Count;
            if(!plan.StepFactories(new[]{visitor},_=>0,_=>true) || world.actors.Count!=before+ids.Count ||
                !ids.SetEquals(world.factoryNests[level].Keys))
                throw new InvalidOperationException("Не работают гнёзда "+level);
            Debug.Log($"Regional nests PASS {level}: {ids.Count}");
        }

        // Each earlier step includes all later additions. Isolate the delta for this version.
        static string[] Additions(NpcLayout layout,string version)
        {
            ContentExpansionStep step=layout.expansion;
            string current=layout.patch;
            var later=Array.Empty<string>();
            foreach(var prior in layout.expansion.earlierVersions)
            {
                if(current==layout.level+":"+version)break;
                later=step.additions;
                current=step.previousPatch;
                step=prior;
            }
            if(current!=layout.level+":"+version)throw new InvalidOperationException("Нет версии "+version+" для "+layout.level);
            return step.additions.Except(later).ToArray();
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            foreach(var source in CreatureCatalog.Load().Creatures.Select(c=>c.sourceId).Distinct())
            {
                // AllData 1.04 omits xp for these units. Unit starts at zero.
                bool noReward=source is "destr1" or "doctor" or "dront" or "scythe" or "thunderhead" or "vendor";
                if(!ProgressionCatalog.Original.TryDefeatExperience(source,out int xp) || xp<0 || (xp==0)!=noReward)
                    throw new InvalidOperationException($"Нет записи или неверный опыт за победу над {source}, значение {xp}, без награды {noReward}.");
            }
            MechanismOperationsChecks.Run(false);WaterChecks.Shore();WaterChecks.Breathing();
            var view=GameAssets.Load<Remains.Presentation.WorldMapView>("Presentation/WorldMap");
            view.Validate();
            if(view.Sewer==view.Stable || view.Sewer.gameObject.activeSelf || view.Stable.gameObject.activeSelf ||
                view.NumberLabel==view.Index.textComponent)
                throw new InvalidOperationException("Неверные кнопки регионов на карте хаба");
            for(int seed=104;seed<116;seed++)
            {
                var world=new WorldState {mechanismVersion=1,seed=seed,worldId="region-audit-"+seed};
                var factory=FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                foreach(string land in new[]{WorldFactories.Sewer,WorldFactories.Stable})
                {
                    var map=new TravelPoint {kind=TravelPointKind.Map,level="hub",destination="factory:0"};
                    var visitor=new ActorState {connected=true,level="hub"};
                    bool Allowed(WorldState state,TravelPoint point)=>TravelRules.Rejection(visitor,"hub",land,
                        visitor.generation,visitor.lifecycleSequence,false,point,state)==null;
                    if(Allowed(world,map))throw new InvalidOperationException("Регион открыт заранее "+land);
                    var stored=FactoryPreparation.CreateRegion(world,land);
                    var copy=StateJson.Copy(world);
                    if(!Allowed(copy,map) || Allowed(copy,null) ||
                       Allowed(copy,new TravelPoint{kind=TravelPointKind.Exit,level="hub",destination=land}) ||
                       TravelRules.Rejection(visitor,"hub",land,visitor.generation,visitor.lifecycleSequence,true,map,copy)==null)
                        throw new InvalidOperationException("Неверные правила карты "+land);
                    var catalog=FactoryCatalogAsset.ForLand(land);
                    var layout=WorldFactories.Require(copy,land,FactoryCatalogAsset.DefinitionId,catalog.ContentFingerprint);
                    var ids=layout.Cells.Where(c=>c.TrialId!=null).Select(c=>c.TrialId).ToArray();
                    var expected=RoomTrialCatalog.Load().Trials.Where(t=>t.land==land).Select(t=>t.id);
                    if(layout.Write()!=stored.layout || WorldFactories.RequiresCreation(copy,land) ||
                        !ids.OrderBy(x=>x).SequenceEqual(expected.OrderBy(x=>x)) ||
                        layout.Cells.Any(c=>c.Role==FactoryCellRole.Exit && (land=="sewer"?c.X!=layout.Width-1:c.Y!=layout.Depth-1)) ||
                        !layout.Cells.Any(c=>c.Role==FactoryCellRole.Exit) || layout.Issues.Count>0)
                        throw new InvalidOperationException($"Раскладка {land}/{seed}, испытаний {ids.Length}: {string.Join(", ",layout.Issues)}");
                    if(seed!=104)continue;
                    try
                    {
                        FactoryContentSources.Prepare(copy,land);
                        var room=FactoryContentSources.Require(copy,land);
                        var prepared=room.GetComponent<FactoryLevelRoot>().Prepared;
                        var physics=prepared.Physics;
                        var reason=FactoryArrival.Rejection(physics,Anatomy.Movement("pony"),new Vector2(physics.spawnX,physics.spawnY));
                        if(reason!=null)throw new InvalidOperationException(land+" "+reason);
                        var batch=RoomContentBatch.Read(room,land);
                        RoomContentInstaller.Apply(copy,batch);
                        if(RoomContentInstaller.Apply(copy,batch) || WorldFactories.Find(copy,"factory:0").layout!=factory.layout)
                            throw new InvalidOperationException("Повторная установка "+land);
                        CheckRegionalNests(copy,room.GetComponent<FactoryLevelRoot>(),batch.npcs);
                        var root=room.GetComponent<FactoryLevelRoot>();
                        foreach(var mount in root.Objects.Where(p=>p.Source.Type=="remains:obj:wturret"))
                        {
                            var turret=copy.Find(mount.Id)?.Copy();
                            if(turret==null || !turret.actorType.StartsWith("turret2-",StringComparison.Ordinal))
                                throw new InvalidOperationException($"Нет настенной турели {mount.Id}.");
                            if(!mount.Source.Params.TryGetValue("vis",out var side))continue;
                            var type=ActorTypes.Get(turret.actorType);
                            Remains.Gameplay.NpcTurret.Prepare(turret,type.turret,root.Prepared.Physics);
                            float angle=turret.weaponAngle*Mathf.Deg2Rad;
                            bool wrong=side is "left" or "right"?(Mathf.Cos(angle)<0)!=((side=="left")^mount.Room.Cell.Mirror):
                                (Mathf.Sin(angle)<0)!=(side=="down");
                            var track=root.Prepared.Physics.wallPatrol[mount.Id];
                            var random=new System.Random(5);
                            if(track.travel<=0 || Vector2.Distance(turret.Position,track.origin)>.001f)
                                throw new InvalidOperationException("Начало пути турели "+mount.Id);
                            void Advance(float dt)=>Remains.Gameplay.NpcTurret.Step(turret,type,null,false,null,root.Prepared.Physics,dt,random);
                            Advance((float)(track.wait+track.travel));
                            if(Vector2.Distance(turret.Position,track.origin+track.delta)>.001f)
                                throw new InvalidOperationException("Конец пути турели "+mount.Id);
                            turret=StateJson.Copy(turret);
                            Advance((float)(track.wait+track.travel));
                            if(Vector2.Distance(turret.Position,track.origin)>.001f)
                                throw new InvalidOperationException("Возврат турели "+mount.Id);
                            if(wrong || type.perception.weaponConeDegrees!=90)
                                throw new InvalidOperationException($"Направление турели {mount.Id}, vis={side}, угол {turret.weaponAngle}.");
                        }
                        if(land==WorldFactories.Sewer)
                        {
                            var controls=copy.mechanismButtons.Where(b=>b.level==land && b.trial?.action=="open").ToArray();
                            var authored=room.GetComponent<FactoryLevelRoot>().Objects.Where(p=>p.Source.Type=="remains:obj:knop3" &&
                                p.Source.Params.TryGetValue("allact",out string command) && command=="open").Select(p=>p.Id).ToArray();
                            if(controls.Length==0 || !authored.OrderBy(s=>s).SequenceEqual(controls.Select(b=>b.id).OrderBy(s=>s)))
                                throw new InvalidOperationException($"Кнопки канализации {controls.Length}/{authored.Length}");
                            foreach(var button in controls)
                            {
                                if(button.doors.Count==0 || button.doors.Any(id=>!copy.doors.Any(d=>d.id==id && d.level==land)))
                                    throw new InvalidOperationException("Отсутствует преграда "+button.id);
                                TrialSwitch.Press(copy,button,1);
                                if(button.doors.Any(id=>!copy.doors.Single(d=>d.id==id).open))
                                    throw new InvalidOperationException("Не открылась преграда "+button.id);
                            }
                            Debug.Log("Sewer controls PASS "+controls.Length);
                        }
                        if(land==WorldFactories.Stable)
                        {
                            CheckLifts(copy,room,land,2);
                            var directed=room.GetComponent<FactoryLevelRoot>().Objects
                                .Where(p=>p.Source.Type=="remains:obj:armturret" && p.Source.Params.ContainsKey("turn")).ToArray();
                            if(directed.Length!=6 || directed.Any(p=>copy.Find(p.Id)?.facing!=int.Parse(p.Source.Params["turn"])) ||
                                !directed.Select(p=>p.Id).OrderBy(id=>id).SequenceEqual(Additions(batch.npcs,"base:factory-generated:creatures-v20").OrderBy(id=>id)))
                                throw new InvalidOperationException("Стойло: неверное направление или состав обновления NPC, точек "+directed.Length);
                            Debug.Log("Regional facing PASS "+directed.Length);
                            var slavers=room.GetComponent<FactoryLevelRoot>().Objects.Where(p=>p.Source.Type=="remains:obj:slaver").ToArray();
                            if(slavers.Length!=2 || slavers.Any(p=>copy.Find(p.Id)?.actorType.StartsWith("slaver",StringComparison.Ordinal)!=true))
                                throw new InvalidOperationException("Стойло: не установлены оба работорговца у входа, точек "+slavers.Length);
                        }
                        WaterChecks.Check(room,land==WorldFactories.Sewer);
                        CheckExits(copy,room,land);
                        CheckRooms(copy,room,land,ids.Length);
                        Debug.Log($"Region {land}: rooms={layout.Cells.Count}, trials={ids.Length}, actors={copy.actors.Count}, containers={copy.containers.Count}");
                    }
                    finally {FactoryContentSources.Clear();}
                }
            }
            Debug.Log("RegionChecks PASS");
        }
    }
}
