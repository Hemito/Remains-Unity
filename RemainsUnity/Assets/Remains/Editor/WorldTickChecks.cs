using System;
using Remains.Domain;
using Remains.Content;
using Remains.Persistence;
using Remains.Networking;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Transport v2, step 1: a receiver that starts from the host's full world and applies only ticks ends with exactly
    // the host's world text, through random changes, replacements, additions, removals and reorders.
    public static class WorldTickChecks
    {
        public static void CheckFactoryTicks()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PropCatalog.Load();
            const string level="factory:0";
            var host=new WorldState {seed=104,mechanismVersion=1,worldId="factory-ticks"};
            var composer=new WorldTickComposer();
            var client=StateJson.FromJson<WorldState>(StateJson.ToJson(host));
            var recovery=new WorldTickTexts(client);
            WorldTick Next()=>composer.Next(host,_=>true);
            Require(Next()==null,"Ожидалась начальная копия.");
            int Send(bool sparse=false,int doorSlot=-1)
            {
                WorldTick tick;
                if(doorSlot>=0)Require(composer.TryDoor(host,doorSlot,out tick),"Изолированное переключение не прошло.");
                else tick=Next();
                Require(tick!=null,"Потеряны изменения завода.");
                if(doorSlot>=0) Require(tick.lists.Count==1 && tick.lists[0].name=="doors" && composer.LastChangedParts==1,
                    "При изменении двери ожидалась только одна дверь.");
                string json=StateJson.ToJson(tick);
                var wire=StateJson.FromJson<WorldTick>(json);
                if(doorSlot>=0)
                {
                    Require(wire.skeleton==null && wire.doorWorldRevision==host.revision,"Вся шапка мира в тике двери.");
                    var receiver=new WorldTickReceiver();
                    receiver.Reset(WorldTickLists.ShallowCopy(client),wire.seq-1);
                    var result=WorldTickReceiver.Result.Pending;
                    void Deliver()=>WorldTickSender.Send(WorldTickSender.Encode(wire),wire,256,
                        message=>result=receiver.Receive(message,out _));
                    wire.doorWorldRevision++;
                    try {Deliver();throw new InvalidOperationException("Принята неверная ревизия двери.");}
                    catch(System.IO.InvalidDataException) {}
                    Require(receiver.Seq==wire.seq-1 && receiver.Canonical.revision==client.revision,"Отказ изменил мир.");
                    wire.doorWorldRevision--;
                    Deliver();
                    Require(result==WorldTickReceiver.Result.Applied && StateJson.ToJson(receiver.Canonical)==StateJson.ToJson(host),
                        "Получатель не восстановил тик двери из частей.");
                    var live=WorldTickLists.ShallowCopy(client);
                    WorldTickApplier.Apply(live,receiver.LastParsed,ValidatedStateCopy.Copy);
                    Require(StateJson.ToJson(live)==StateJson.ToJson(host),"Потеря ревизии в рабочем мире гостя.");
                }
                var parsed=WorldTickApplier.Parse(client,wire,recovery);
                if(sparse)
                {
                    var live=WorldTickLists.ShallowCopy(client);
                    live.containers.Reverse();
                    WorldTickApplier.Apply(live,parsed,ValidatedStateCopy.Copy);
                    live.containers.Reverse();
                    Require(parsed.IndexedWrites==0 && StateJson.ToJson(live)==StateJson.ToJson(host),"Ошибка сопоставления при перестановке у гостя.");
                    live=WorldTickLists.ShallowCopy(client);
                    WorldTickApplier.Apply(live,parsed,ValidatedStateCopy.Copy);
                    Require(parsed.IndexedWrites==1 && StateJson.ToJson(live)==StateJson.ToJson(host),"Не обновлена позиция гостя.");
                }
                var pending=recovery.Composition(WorldTickLists.Template(client));
                string pendingJson=pending.Json;
                WorldTickApplier.Apply(client,parsed,null);
                if(sparse) Require(parsed.IndexedWrites==2,"Пропущено точечное обновление копии хоста.");
                recovery.Apply(wire);
                var latest=recovery.Composition(WorldTickLists.Template(host));
                Require(latest.Json==StateJson.ToJson(host),"Разошлась копия восстановления.");
                Require(pending.Json==pendingJson,"Обновление изменило уже переданные в запись части.");
                if(doorSlot>=0 || sparse)
                {
                    string changed=doorSlot>=0?"doors":"containers";
                    foreach(var set in latest.Lists)
                    {
                        var prior=Array.Find(pending.Lists,p=>p.Name==set.Name);
                        Require(ReferenceEquals(prior.Keys,set.Keys) && (set.Name==changed?
                            !ReferenceEquals(prior.Texts,set.Texts):ReferenceEquals(prior,set)),
                            $"Точечное обновление {changed}: неверное повторное использование списка {set.Name}.");
                    }
                }
                Require(StateJson.ToJson(client)==StateJson.ToJson(host),"Мир клиента разошёлся на тике "+tick.seq);
                return System.Text.Encoding.UTF8.GetByteCount(json);
            }
            try
            {
                FactoryPreparation.Create(host,FactoryCatalogAsset.Load(),0);
                FactoryContentSources.Prepare(host,level);
                var room=FactoryContentSources.Require(host,level);
                PhysicalContentInstaller.Apply(host,RoomPhysicalContent.Read(room,level));
                Require(host.containers.Count>900 && host.props.Count>300,"Не загружен полный завод.");
                int bytes=Send();
                Require(Next()==null,"Повторная отправка неизменённого завода.");
                host.containers[0].x+=.25f;
                host.containers.Add(new ContainerState {id="extra",level=level});
                int appendBytes=Send();
                Require(appendBytes<10000,"Повторно отправлен порядок всех контейнеров.");
                Require(composer.LastChangedParts==2 && Next()==null,"Ожидались только изменённый и добавленный контейнеры.");
                host.containers[host.containers.Count-1].x+=1;
                Send(true);
                host.containers.Reverse();
                host.containers.RemoveAt(2);
                Send();
                host.containers[0].x+=1;
                Send(true);
                DoorContentInstaller.Apply(host,RoomDoorContent.Read(room,level));
                var door=host.doors.Find(d=>d.CanInteract && !d.Locked && d.alarmLevel==0);
                Require(door!=null,"Нет доступной двери завода.");
                Send();
                WorldChanges.Clear(host);
                int slot=host.doors.IndexOf(door);
                for(int i=0;i<2;i++)
                {
                    var prior=composer.Composition(WorldTickLists.Template(host));
                    string priorJson=prior.Json;
                    door.open=!door.open;
                    door.revision++;
                    host.revision++;
                    WorldChanges.Mark(host,door);
                    WorldChanges.Mark(host,host.containers[0]);
                    Require(!composer.TryDoor(host,slot,out _),"Затёрто совместное изменение.");
                    WorldChanges.Unmark(host,host.containers[0]);
                    host.doors.Reverse();
                    if(host.doors[slot]!=door)Require(!composer.TryDoor(host,slot,out _),"Отправлена чужая дверь.");
                    host.doors.Reverse();
                    int size=Send(doorSlot:slot);
                    Require(prior.Json==priorJson,"Изменён предыдущий снимок при переключении двери.");
                    WorldChanges.Unmark(host,door);
                    if(i==1)Require(Next()==null,"Повторная отправка двери на медленном тике.");
                    Debug.Log($"Дверь {door.id}, открыта={door.open}, быстрый тик {size} байт.");
                }
                door.open=!door.open;door.revision++;host.revision++;
                WorldChanges.Mark(host,door);
                Send(doorSlot:slot);
                WorldChanges.Unmark(host,door);
                host.checkpointSequence++;
                Send();
                Require(Next()==null,"Повтор общей части после изменения счётчика.");
                Debug.Log($"Factory ticks PASS: контейнеров {host.containers.Count}, тел {host.props.Count}, первый тик {bytes} байт JSON, повтор пустой, добавление и изменение {appendBytes} байт.");
            }
            finally {FactoryContentSources.Clear();}
            Run();
        }

        public static void RunBatch()
        {
            try {Run();ContentEntityIdentityChecks.Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        private static void CheckRecoveryTemplate()
        {
            var world=new WorldState {worldId=new string('x',65536)+SnapshotPartCache.Marker("actors")+"мир"};
            world.actors.Add(new ActorState {id="template-actor"});
            world.containers.Add(new ContainerState {id="template-container"});
            string json=StateJson.ToJson(world),template=WorldTickLists.Template(world);
            var texts=new WorldTickTexts(world);
            Require(SnapshotPartCache.Skeleton(template)==WorldTickLists.Skeleton(world) &&
                SnapshotPartCache.Compose(world).Json==json && texts.Composition(template).Json==json,
                "Экранированные символы повлияли на сборку мира.");
            string actors=SnapshotPartCache.Marker("actors"),doors=SnapshotPartCache.Marker("doors");
            string swapped=template.Replace(actors,"#swap#").Replace(doors,actors).Replace("#swap#",doors);
            var reordered=texts.Composition(swapped);
            Require(Array.FindIndex(reordered.Lists,s=>s.Name=="actors")<Array.FindIndex(reordered.Lists,s=>s.Name=="doors")
                == (swapped.IndexOf(actors,StringComparison.Ordinal)<swapped.IndexOf(doors,StringComparison.Ordinal)),
                "Списки не следуют порядку меток.");
            foreach(string invalid in new[]{template.Replace(actors,"[]"),template.Replace(actors,doors),
                template.Replace(actors,SnapshotPartCache.Marker("unknown")),template+doors,template.Replace(actors,actors.TrimEnd((char)1))})
            {
                try {texts.Composition(invalid);throw new InvalidOperationException("Принята неверная разметка снимка.");}
                catch(System.IO.InvalidDataException) {}
            }
            Require(texts.Composition(template).Json==json,"Отклонённый шаблон изменил копию восстановления.");
            Debug.Log("Шаблон восстановления PASS: порядок, экранирование, пять повреждённых шаблонов.");
        }

        static void CheckReceivedTickParts()
        {
            var world=new WorldState();
            world.actors.Add(new ActorState {id="npc:1",motionSentAt=18.744953302154194,character="a] \"actors\": [{ ⚙"});
            world.actors.Add(new ActorState {id="npc:2",motionSentAt=.25});
            string json=StateJson.ToJson(world);
            var baseline=new RecoverySnapshot(json);
            var receiver=new WorldTickReceiver();
            receiver.ResetFromSnapshot(baseline,4);
            var template=WorldTickLists.Template(world);
            Require(receiver.Texts.Composition(template).Json==json,"Округление времени движения после полного снимка.");
            var frozen=receiver.Texts.Composition(template);
            world.actors[1].motionSentAt=8;
            receiver.Texts.Apply(new WorldTick {lists={new WorldTickList {name="actors",
                keys=new[]{"actors:npc:2"},texts=new[]{StateJson.ToJson(world.actors[1])}}}});
            Require(frozen.Json==json && receiver.Texts.Composition(template).Json==StateJson.ToJson(world),
                "При изменении соседа затронуты данные неподвижного NPC.");
            Debug.Log("HandoffBaseline PASS, точный JSON неподвижных NPC при входе и после тика.");
        }

        public static void Run()
        {
            ActorJournalTickChecks.Run();
            MechanismTickChecks.Run();
            CheckReceivedTickParts();
            CheckRecoveryTemplate();
            CheckWallBlockRecovery();
            CheckWallBlockAuthoring();
            CheckHubPartition();
            var random=new System.Random(104);
            var host=new WorldState {worldId="tick-check"};
            for(int i=0;i<40;i++) host.containers.Add(new ContainerState {id="c"+i,x=i});
            for(int i=0;i<20;i++) host.props.Add(new PropState {id="p"+i,x=i});
            for(int i=0;i<10;i++) host.actors.Add(new ActorState {id="a"+i,health=100,x=i});
            for(int i=0;i<10;i++) host.doors.Add(new DoorState {id="d"+i});
            for(int i=0;i<6;i++) host.projectiles.Add(new ProjectileState {launch=new AttackEvent {id="f"+i},flightSpeed=10});
            host.wallBlocks.Add(new WallBlockState {id="test:block",level="factory:0",health=100,maxHealth=100});
            WorldChanges.Track(host);
            var client=StateJson.FromJson<WorldState>(StateJson.ToJson(host));
            var composer=new WorldTickComposer();
            var clientTexts=new WorldTickTexts(client);
            var delayed=new WorldTickTexts(client);
            var pendingSave=delayed.Composition(WorldTickLists.Template(client));
            string pendingText=pendingSave.Json;
            var live=StateJson.FromJson<WorldState>(StateJson.ToJson(host));   // the client's live world (detached copies)
            Require(composer.Next(host,part=>WorldChanges.IsMarked(host,part))==null,"Первый вызов должен только запомнить мир.");
            Require(composer.Next(host,part=>WorldChanges.IsMarked(host,part))==null,"Тик без изменений не пуст.");
            int ticks=0,next=1000;
            const int rounds=300;
            for(int round=0;round<rounds;round++)
            {
                switch(random.Next(10))
                {
                    case 9:
                        var block=host.wallBlocks[0];
                        if(block.ApplyContact("attack:"+round,5) is WallBlockDamageResult.Damaged or WallBlockDamageResult.Destroyed)
                            WorldChanges.Mark(host,block);
                        break;
                    case 8: {var f=host.projectiles[random.Next(host.projectiles.Count)];if(!f.finished) {f.traveled+=1;if(f.traveled>=3) f.finished=true;}break;}   // flight progress and landing, no mark
                    case 7: {var a=host.actors[random.Next(host.actors.Count)];a.owner="o"+round;a.revision++;break;}   // revision only, no mark
                    case 0: {var c=host.containers[random.Next(host.containers.Count)];c.x+=1;WorldChanges.Mark(host,c);break;}
                    case 1: {int i=random.Next(host.actors.Count);var a=host.actors[i].Copy();a.health-=1;host.actors[i]=a;break;}   // replaced object, no mark
                    case 2: host.props.Add(new PropState {id="p"+(next++),x=round});break;
                    case 3: if(host.props.Count>1) host.props.RemoveAt(random.Next(host.props.Count));break;
                    case 4: {int i=random.Next(host.doors.Count),j=random.Next(host.doors.Count);(host.doors[i],host.doors[j])=(host.doors[j],host.doors[i]);break;}
                    case 5: host.revision++;break;
                    case 6: {var p=host.props[random.Next(host.props.Count)];p.y+=2;WorldChanges.Mark(host,p);break;}
                }
                if(random.Next(3)!=0 && round+1<rounds) continue;   // always flush the final changes
                var tick=composer.Next(host,part=>WorldChanges.IsMarked(host,part));
                WorldChanges.Clear(host);
                if(tick==null) continue;
                Require(tick.seq==ticks+1,$"Номер тика {tick.seq}, ожидается {ticks+1}.");
                ticks++;
                // Through the wire format, as the transport will send it.
                var wire=StateJson.FromJson<WorldTick>(StateJson.ToJson(tick));
                var parsed=WorldTickApplier.Parse(client,wire,clientTexts);
                WorldTickApplier.Apply(client,parsed,null);clientTexts.Apply(wire);
                delayed.Apply(wire);
                if(ticks%7==0)
                {
                    Require(pendingSave.Json==pendingText,"Отложенная запись изменилась в ходе серии обновлений.");
                    pendingSave=delayed.Composition(WorldTickLists.Template(client));
                    pendingText=StateJson.ToJson(host);
                    Require(pendingSave.Json==pendingText,"Пропущено изменение между двумя точками восстановления.");
                }
                var nextLive=WorldTickLists.ShallowCopy(live);WorldTickApplier.Apply(nextLive,parsed,Remains.Serialization.ValidatedStateCopy.Copy);live=nextLive;
                string expected=StateJson.ToJson(host),actual=StateJson.ToJson(client);
                Require(expected==actual,$"Мир по тикам разошёлся с миром хоста после тика {tick.seq}.");
                Require(StateJson.ToJson(live)==expected,$"Живой мир по тикам разошёлся с миром хоста после тика {tick.seq}.");
                foreach(var actor in live.actors) Require(!client.actors.Exists(a=>ReferenceEquals(a,actor)),"Живой мир делит объект актёра с каноническим.");
                // A snapshot composed from the composer's texts is exactly the world's text (after a slow tick).
                Require(composer.Composition(WorldTickLists.Template(host)).Json==expected,$"Снимок из тиков разошёлся с миром хоста после тика {tick.seq}.");
                // The receiver's copy from its tick texts is byte-identical (its SHA acknowledges the host's recovery copy).
                Require(clientTexts.Composition(WorldTickLists.Template(host)).Json==expected,$"Копия получателя из текстов тиков разошлась с хостом после тика {tick.seq}.");
            }
            Require(pendingSave.Json==pendingText && delayed.Composition(WorldTickLists.Template(client)).Json==StateJson.ToJson(host),
                "Последняя неполная серия не совпадает с миром хоста.");
            Require(ticks>40,"Слишком мало тиков для проверки: "+ticks);

            // A malformed tick leaves the world untouched.
            string before=StateJson.ToJson(client);
            var broken=new WorldTick {world=client.worldId,seq=ticks+1};
            broken.lists.Add(new WorldTickList {name="containers",keys=new[]{"containers:c0","containers:c1"},texts=new[]{StateJson.ToJson(client.containers[0]),"{не json"}});
            bool rejected=false;
            try {WorldTickApplier.Apply(client,broken);} catch(Exception) {rejected=true;}
            Require(rejected && StateJson.ToJson(client)==before,"Повреждённый тик изменил мир.");
            int spread=MotionSpread();
            int packed=PackingChecks();
            Debug.Log($"Тики мира: PASS — {ticks} тиков, мир получателя совпадает с миром хоста побайтно; повреждённый тик отклонён без изменений; "+
                $"движение 40 актёров разложено по тикам (не более {spread} в тике) и доходит целиком за {WorldTickComposer.MotionSlots} тиков; "+
                $"сжатие пакетов: мир {packed}% исходного, короткий пакет без сжатия, ложная длина и повреждение отклонены.");
        }
        public static void CheckHubPartition()
        {
            var source=Remains.Content.RoomAuthoring.Load("hub");
            var normal=source.CreateLayout(false);
            Require(normal.wallBlocks.Length==0 && Remains.Content.WallBlockLayout.Read(source,"hub")==null,
                "Тестовая стена установлена в игровом хабе.");
            WorldState previous;
            Remains.Content.RoomAuthoring.PartitionProbeEnabled=true;
            try {previous=CheckDiagnosticPartition();}
            finally {Remains.Content.RoomAuthoring.PartitionProbeEnabled=false;}
            using var geometry=new Remains.Gameplay.SimulationGeometry(_=>source.CreateLayout(false));
            var restored=geometry.PrepareEntry(StateJson.Copy(previous),"hub");
            var hull=new MovementHull {width=.8f,height=1.35f};
            var start=new Vector2(44,7.2f);
            Require(restored.wallBlocks.Length==0 && ActorTerrainMotion.Move(restored,hull,start,Vector2.right*3.2f,false).x>=47.19f,
                "Старые данные перегородки закрыли проход в хабе.");
            Debug.Log("Hub partition isolation PASS");
        }
        private static WorldState CheckDiagnosticPartition()
        {
            var source = Remains.Content.RoomAuthoring.Load("hub");
            var room = source.CreateLayout(false);
            var lower = System.Linq.Enumerable.Single(room.wallBlocks, block => block.id == "range-lower-block");
            var upper = System.Linq.Enumerable.Single(room.wallBlocks, block => block.id == "range-upper-block");
            var start = new Vector2(lower.x-1.6f,lower.y);
            var end = new Vector2(lower.x+1.6f,lower.y);
            var hull = new MovementHull { width=.8f,height=1.35f };
            Require(ActorTerrainMotion.SupportedByStaticSurface(room,hull,start) &&
                ActorTerrainMotion.SupportedByStaticSurface(room,hull,end) &&
                ActorTerrainMotion.Move(room,hull,start,end-start,false).x >= end.x-.001f,
                "Авторская перегородка стоит на уже перекрытом проходе или не опирается на пол.");
            var world = new WorldState();
            world.actors.Add(new ActorState { id="observer", level="hub", player=true, connected=true });
            Remains.Content.RoomContentInstaller.Apply(world,new Remains.Content.RoomContentBatch
            {
                wallBlocks=Remains.Content.WallBlockLayout.Read(source,"hub")
            });
            using var geometry = new Remains.Gameplay.SimulationGeometry(_=>room);
            geometry.Reconcile(world);
            var shotStart=start+Vector2.up*.8f;
            var shotEnd=end+Vector2.up*.8f;
            Require(ShotObstacles.FirstContact(room,shotStart,shotEnd,out var obstacle).HasValue &&
                obstacle.sourceWallBlockId==lower.WorldId("hub") &&
                ActorTerrainMotion.Move(room,hull,start,end-start,false).x<lower.x,
                "Нижний блок тира не перекрывает выстрел и проход.");
            Remains.Content.WeaponCatalog.Load();
            var pistol=Remains.Content.WeaponCatalog.Get("pistol");
            var intact=StateJson.Copy(world);
            var lowerState=world.wallBlocks.Find(block=>block.id==lower.WorldId("hub"));
            var upperState=world.wallBlocks.Find(block=>block.id==upper.WorldId("hub"));
            Require(upperState.ApplyContact("weak-shot",pistol.wallBlockDamage)==WallBlockDamageResult.BelowThreshold &&
                lowerState.ApplyContact("first-shot",pistol.wallBlockDamage)==WallBlockDamageResult.Damaged &&
                lowerState.ApplyContact("second-shot",pistol.wallBlockDamage)==WallBlockDamageResult.Destroyed,
                "Прочность блоков тира расходится с данными пистолета.");
            geometry.Reconcile(world,WorldChangeKind.WallBlocks);
            Require(!ShotObstacles.FirstContact(room,shotStart,shotEnd).HasValue &&
                ActorTerrainMotion.Move(room,hull,start,end-start,false).x >= end.x-.001f &&
                ShotObstacles.FirstContact(room,shotStart+Vector2.up*1.1f,shotEnd+Vector2.up*1.1f,out var remaining).HasValue &&
                remaining.sourceWallBlockId==upperState.id && upperState.health==upperState.maxHealth,
                "После разрушения нижнего блока проход не открылся или изменился сосед.");
            Debug.Log("Перегородка тира: PASS — пол, ближайшее препятствие, порог, два попадания, выстрел и проход через проём.");
            return intact;
        }

        private static void CheckWallBlockAuthoring()
        {
            var layout = new RoomLayout { id="partition-check", left=0, right=8, bottom=0, top=5 };
            layout.wallBlocks = new[]
            {
                new RoomWallBlock { id="weak", x=4, y=0, width=.4f, height=1, texture="wall", maxHealth=8 },
                new RoomWallBlock { id="reinforced", x=4, y=1, width=.4f, height=1, texture="wall", maxHealth=24, damageThreshold=6 }
            };
            var restored = StateJson.Copy(layout);
            RoomWallBlock.ValidateLayout(restored);
            Require(restored.wallBlocks.Length==2 && restored.wallBlocks[1].damageThreshold==6,
                "Копия комнаты потеряла параметры перегородки.");
            var root = new GameObject("Проверка перегородки");
            try
            {
                var room = root.AddComponent<Remains.Content.RoomAuthoring>();
                room.Configure(layout);
                var batch = new Remains.Content.RoomContentBatch { wallBlocks=Remains.Content.WallBlockLayout.Read(room,"hub") };
                var world = new WorldState();
                Require(Remains.Content.RoomContentInstaller.Apply(world,batch) && world.wallBlocks.Count==2,
                    "Загрузка комнаты не установила перегородку.");
                layout.platforms = new[] { new RoomSurface { x=0, y=0, width=8, height=.1f } };
                world.actors.Add(new ActorState { id="observer", level="hub", player=true, connected=true });
                using var geometry = new Remains.Gameplay.SimulationGeometry(_=>layout);
                geometry.Reconcile(world);
                var roomGeometry = geometry.Get("hub");
                var origin = new Vector2(3,.5f);
                var end = new Vector2(5,.5f);
                Require(ShotObstacles.FirstContact(roomGeometry,origin,end,out var surface).HasValue &&
                    surface.sourceWallBlockId=="hub:wall-block:weak","Выстрел не видит авторский блок.");
                long revision=geometry.OcclusionRevision("hub");
                var authoredFloor=roomGeometry.platforms[0];
                var neighbor=roomGeometry.platforms[2];
                var weak = world.wallBlocks[0];
                weak.ApplyContact("scratch",1);
                geometry.Reconcile(world,WorldChangeKind.WallBlocks);
                Require(geometry.OcclusionRevision("hub")==revision && ReferenceEquals(surface,roomGeometry.platforms[1]),
                    "Частичное повреждение перепубликовало поверхность.");
                weak.ApplyContact("test-shot",8);
                geometry.Reconcile(world,WorldChangeKind.WallBlocks);
                Require(!ShotObstacles.FirstContact(roomGeometry,origin,end).HasValue &&
                    geometry.OcclusionRevision("hub")==revision+1 &&
                    ReferenceEquals(authoredFloor,roomGeometry.platforms[0]) &&
                    ReferenceEquals(neighbor,roomGeometry.platforms[1]),
                    "Разрушение не открыло проход или заменило соседние поверхности.");
                var loaded = RecoverySnapshot.FromReceived(RecoverySnapshot.FromWorld(world).Json).CreateLiveWorld();
                Require(!Remains.Content.RoomContentInstaller.Apply(loaded,batch) &&
                    loaded.wallBlocks[0].id=="hub:wall-block:weak" && loaded.wallBlocks[0].Destroyed &&
                    loaded.wallBlocks[1].health==24,
                    "Повторная загрузка изменила разрушенный блок или соседа.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            restored.wallBlocks[1].id = restored.wallBlocks[0].id;
            try { RoomWallBlock.ValidateLayout(restored); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Комната приняла два блока с одинаковым ID.");
        }

        private static void CheckWallBlockRecovery()
        {
            var world = new WorldState { worldId = Guid.NewGuid().ToString("N") };
            string legacy = StateJson.ToJson(world).Replace(",\"wallBlocks\":[]", "");
            Require(!legacy.Contains("\"wallBlocks\""), "Проверка старого мира сохранила поле блоков.");
            Require(RecoverySnapshot.FromReceived(legacy).CreateLiveWorld().wallBlocks.Count == 0,
                "Старый снимок получил разрушаемые блоки без авторских данных.");

            var block = new WallBlockState { id="front", level="hub", maxHealth=10, health=10, damageThreshold=3 };
            world.wallBlocks.Add(block);
            block.ApplyContact("first", 3);
            var restored = RecoverySnapshot.FromReceived(RecoverySnapshot.FromWorld(world).Json).CreateLiveWorld();
            var saved = restored.wallBlocks[0];
            Require(saved.health == 7 && saved.revision == 1 &&
                saved.ApplyContact("first", 3) == WallBlockDamageResult.Duplicate,
                "Снимок потерял остаток прочности или ранее применённое попадание.");
            saved.ApplyContact("second", 7);
            var destroyed = RecoverySnapshot.FromReceived(RecoverySnapshot.FromWorld(restored).Json).CreateLiveWorld();
            Require(destroyed.wallBlocks[0].Destroyed, "Разрушенный блок восстановился после чтения снимка.");

            var tick = new WorldTick { world = restored.worldId };
            tick.lists.Add(new WorldTickList
            {
                name = "wallBlocks", keys = new[] { "wallBlocks:wrong" },
                texts = new[] { StateJson.ToJson(saved) }
            });
            try { WorldTickApplier.Apply(restored, tick); }
            catch (System.IO.InvalidDataException) { return; }
            throw new InvalidOperationException("Тик принял разрушаемый блок с чужим ключом.");
        }

        // PayloadCodec (protocol 81): round trips, the raw form of short payloads, bounded and checked lengths.
        private static int PackingChecks()
        {
            var small=System.Text.Encoding.UTF8.GetBytes("{\"seq\":1}");
            var smallPacked=PayloadCodec.Pack(small);
            Require(smallPacked[0]==0 && smallPacked.Length==small.Length+1,"Короткий пакет сжат или изменён.");
            Require(System.Linq.Enumerable.SequenceEqual(PayloadCodec.Unpack(smallPacked,1024),small),"Короткий пакет не восстановлен.");
            var world=new WorldState {worldId="pack-check"};
            for(int i=0;i<400;i++) world.containers.Add(new ContainerState {id="c"+i,x=i});
            var raw=System.Text.Encoding.UTF8.GetBytes(StateJson.ToJson(world));
            var packed=PayloadCodec.Pack(raw);
            Require(packed[0]==1 && packed.Length<raw.Length/3,$"Мир не сжат: {raw.Length} → {packed.Length} байт.");
            Require(System.Linq.Enumerable.SequenceEqual(PayloadCodec.Unpack(packed,raw.Length),raw),"Сжатый мир не восстановлен побайтно.");
            void Rejects(Action action,string what)
            {
                bool rejected=false;
                try {action();} catch(System.IO.InvalidDataException) {rejected=true;}
                Require(rejected,"Не отклонено: "+what);
            }
            Rejects(()=>PayloadCodec.Unpack(packed,raw.Length-1),"длина больше предела");
            var lying=(byte[])packed.Clone();lying[1]^=0x10;
            Rejects(()=>PayloadCodec.Unpack(lying,raw.Length*2),"ложная длина");
            var truncated=new byte[packed.Length-8];Buffer.BlockCopy(packed,0,truncated,0,truncated.Length);
            Rejects(()=>PayloadCodec.Unpack(truncated,raw.Length),"обрезанный поток");
            Rejects(()=>PayloadCodec.Unpack(new byte[]{7,1,2},16),"неизвестное сжатие");
            return packed.Length*100/raw.Length;
        }
        // Motion-only changes (poses) are refreshed spread over MotionSlots ticks, fast or slow, with the marks handled as
        // CoopSession.FlushTick does; a state mark still travels whole on the next slow tick.
        private static int MotionSpread()
        {
            var host=new WorldState {worldId="motion-check"};
            for(int i=0;i<40;i++) host.actors.Add(new ActorState {id="m"+i,health=100,x=i});
            WorldChanges.Track(host);
            var client=StateJson.FromJson<WorldState>(StateJson.ToJson(host));
            var composer=new WorldTickComposer();
            int passes=0,most=0;
            WorldTick Flush(bool slow,bool recovery=false)
            {
                passes++;
                var tick=composer.Next(host,part=>WorldChanges.IsMarked(host,part),slow,recovery,part=>WorldChanges.IsMotionMarked(host,part));
                if(slow) WorldChanges.ClearState(host); else foreach(var part in composer.Consumed) WorldChanges.Unmark(host,part);
                foreach(var part in composer.MotionConsumed) WorldChanges.UnmarkMotion(host,part);
                if(slow) WorldChanges.RetainMotion(host,host.actors);
                Require(composer.LastUnmarked==0,"Ожидающее обновление позы принято аудитом за непомеченное изменение.");
                if(tick!=null) WorldTickApplier.Apply(client,StateJson.FromJson<WorldTick>(StateJson.ToJson(tick)));
                return tick;
            }
            Require(Flush(true)==null,"Первый вызов должен только запомнить мир.");
            for(int round=0;round<3;round++)
            {
                foreach(var actor in host.actors) {actor.x+=.5f;actor.poseTime+=.05f;WorldChanges.MarkMotion(host,actor);}
                for(int i=0;i<WorldTickComposer.MotionSlots;i++)
                {
                    var tick=Flush(passes%WorldTickComposer.MotionSlots==0);
                    int actors=0;if(tick!=null) foreach(var list in tick.lists) if(list.name=="actors") actors+=list.keys.Length;
                    most=Math.Max(most,actors);
                }
                Require(StateJson.ToJson(client)==StateJson.ToJson(host),$"Движение не дошло целиком за {WorldTickComposer.MotionSlots} тиков (круг {round}).");
                foreach(var actor in host.actors) Require(!WorldChanges.IsMotionMarked(host,actor),"Пометка движения осталась после обновления: "+actor.id);
            }
            Require(most<=10,$"Движение не разложено: {most} из 40 актёров в одном тике.");
            // A state change of a moving actor: a fast tick leaves it to the slow tick, which sends the whole actor.
            var hit=host.actors[3];hit.x+=1;WorldChanges.MarkMotion(host,hit);hit.health=50;WorldChanges.Mark(host,hit);
            for(int i=0;i<WorldTickComposer.MotionSlots;i++)
            {
                var tick=Flush(false);
                Require(tick==null || !tick.lists.Exists(l=>l.name=="actors" && Array.IndexOf(l.keys,"actors:m3")>=0),"Быстрый тик отправил актёра с изменением состояния.");
            }
            var slowTick=Flush(true);
            Require(slowTick!=null && slowTick.lists.Exists(l=>l.name=="actors" && Array.IndexOf(l.keys,"actors:m3")>=0),"Медленный тик не отправил изменённое состояние актёра.");
            Require(StateJson.ToJson(client)==StateJson.ToJson(host) && !WorldChanges.IsMotionMarked(host,hit),"Состояние и поза актёра не дошли медленным тиком.");
            // A forced recovery must not reuse a moving player's previous text, including
            // when the actor list changes order or the next pose publication isn't due yet.
            var player=host.actors[2];player.player=player.connected=true;
            WorldChanges.Mark(host,player);Flush(true);
            for(int i=0;i<4;i++)
            {
                player.x+=2;player.vx=-3;player.poseTime+=.02f;
                if(i%2==0)WorldChanges.MarkMotion(host,player);
                if(i>=2)host.actors.Reverse();
                Flush(true,true);
                Require(StateJson.ToJson(client)==StateJson.ToJson(host) && !WorldChanges.IsMotionMarked(host,player),
                    $"В копии устарела поза подключённого игрока, шаг {i}.");
            }
            for(int round=0;round<2;round++)
            {
                foreach(var actor in host.actors)
                {
                    if(actor.player)continue;
                    actor.x+=4;
                    actor.motionSequence++;
                    WorldChanges.MarkMotion(host,actor);
                }
                if(round==1)host.actors.Reverse();
                WorldChanges.PrepareHandoff(host);
                Flush(true,true);
                Require(StateJson.ToJson(client)==StateJson.ToJson(host),"В финальной копии потеряны перемещения NPC.");
                foreach(var actor in host.actors)Require(!WorldChanges.IsMotionMarked(host,actor),"Осталось движение при передаче "+actor.id);
            }
            UnityEngine.Debug.Log("HandoffMotion PASS, 39 NPC, финальный такт до очереди и с перестановкой списка.");
            return most;
        }
        // Cost on the seed104 factory world: a tick with a typical change set versus a snapshot composition.
        public static void BenchBatch()
        {
            try
            {
                // -tickBenchWorld <world.json>: another world (a playtest snapshot) instead of the seed104 fixture.
                var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-tickBenchWorld");
                bool heavy=Array.IndexOf(args,"-tickBenchHeavy")>=0;
                string path=at>=0 && at+1<args.Length?args[at+1]:System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../../.reference/cpu104-baseline3/fixture/world.json"));
                var world=StateJson.FromTrustedJson<WorldState>(System.IO.File.ReadAllText(path));
                WorldChanges.Track(world);
                var composer=new WorldTickComposer();var watch=new System.Diagnostics.Stopwatch();
                composer.Next(world,part=>WorldChanges.IsMarked(world,part));
                var client=StateJson.FromTrustedJson<WorldState>(StateJson.ToJson(world));
                var clientTexts=new WorldTickTexts(client);
                double tickMs=0,applyMs=0,composeMs=0,idleMs=0;int rounds=20,bytes=0;
                var applySamples=new double[rounds];int applyCollections=0;
                int actorChanges=Math.Min(world.actors.Count,heavy?227:30);
                int propChanges=Math.Min(world.props.Count,heavy?359:5);
                int propStride=heavy?1:13;
                int containerChanges=heavy?Math.Min(world.containers.Count,850):0;
                SnapshotPartCache.Compose(world);   // warm its memory as the game does
                for(int round=0;round<rounds;round++)
                {
                    // A busy moment: 30 actors updated by their owners, 5 bodies moved, the world revision.
                    for(int i=0;i<actorChanges;i++) {var a=world.actors[(i*7+round)%world.actors.Count];a.x+=.01f;WorldChanges.Mark(world,a);}
                    for(int i=0;i<propChanges;i++) {var p=world.props[(i*propStride+round)%world.props.Count];p.x+=.01f;WorldChanges.Mark(world,p);}
                    for(int i=0;i<containerChanges;i++)
                    {
                        var body=world.containers[(i+round)%world.containers.Count];
                        body.owner=(round&1)==0?"tick-host":"tick-peer";body.generation++;WorldChanges.Mark(world,body);
                    }
                    world.revision++;
                    watch.Restart();var tick=composer.Next(world,part=>WorldChanges.IsMarked(world,part));watch.Stop();tickMs+=watch.Elapsed.TotalMilliseconds;
                    string wire=StateJson.ToJson(tick);bytes+=wire.Length;
                    int gcBefore=GC.CollectionCount(0);
                    watch.Restart();var received=StateJson.FromJson<WorldTick>(wire);WorldTickApplier.Apply(client,received);watch.Stop();
                    applySamples[round]=watch.Elapsed.TotalMilliseconds;applyMs+=applySamples[round];applyCollections+=GC.CollectionCount(0)-gcBefore;
                    clientTexts.Apply(received);
                    watch.Restart();SnapshotPartCache.Compose(world);watch.Stop();composeMs+=watch.Elapsed.TotalMilliseconds;   // also clears the marks
                    watch.Restart();composer.Next(world,part=>WorldChanges.IsMarked(world,part));watch.Stop();idleMs+=watch.Elapsed.TotalMilliseconds;
                }
                {
                    // The receiver's copy from its tick texts, as the game composes it (re-serializing parsed objects is not
                    // byte-stable: Mono's round-trip double format can change the last digits of a playtest's clock values).
                    string template=WorldTickLists.Template(world);
                    string expected=composer.Composition(template).Json,actual=clientTexts.Composition(template).Json;
                    int diff=0;while(diff<expected.Length && diff<actual.Length && expected[diff]==actual[diff]) diff++;
                    Require(expected==actual,$"Мир по тикам разошёлся с миром завода с символа {diff}: хост «{expected.Substring(Math.Max(0,diff-300),Math.Min(500,expected.Length-Math.Max(0,diff-300)))}», получатель «{actual.Substring(Math.Max(0,diff-300),Math.Min(500,actual.Length-Math.Max(0,diff-300)))}».");
                }
                // Parts of a tick without changes: the skeletons it compares and the slow (audit) and fast passes.
                double skeletonMs=0,stableMs=0,slowMs=0,fastMs=0;int skeletonChars=0;
                for(int round=0;round<rounds;round++)
                {
                    watch.Restart();skeletonChars=WorldTickLists.Skeleton(world).Length;watch.Stop();skeletonMs+=watch.Elapsed.TotalMilliseconds;
                    watch.Restart();WorldTickLists.StableSkeleton(world);watch.Stop();stableMs+=watch.Elapsed.TotalMilliseconds;
                    watch.Restart();composer.Next(world,part=>WorldChanges.IsMarked(world,part),true);watch.Stop();slowMs+=watch.Elapsed.TotalMilliseconds;
                    watch.Restart();composer.Next(world,part=>WorldChanges.IsMarked(world,part),false);watch.Stop();fastMs+=watch.Elapsed.TotalMilliseconds;
                }
                Debug.Log($"Тик без изменений по частям: скелет {skeletonMs/rounds:F2} мс ({skeletonChars} символов), устойчивый скелет {stableMs/rounds:F2} мс, "+
                    $"медленный тик {slowMs/rounds:F2} мс, быстрый тик {fastMs/rounds:F2} мс.");
                Debug.Log($"Тики на заводе seed104 ({world.containers.Count} контейнеров, {world.actors.Count} актёров, {world.props.Count} тел): "+
                    $"тик {tickMs/rounds:F2} мс, применение {applyMs/rounds:F2} мс, тик без изменений {idleMs/rounds:F2} мс, {bytes/rounds} символов; "+
                    $"для сравнения снимок (Compose) {composeMs/rounds:F2} мс. Editor batch, не Player.");
                Array.Sort(applySamples);
                Debug.Log($"Tick receive benchmark: heavy={heavy}, actors={actorChanges}, props={propChanges}, containers={containerChanges}, "+
                    $"mean={applyMs/rounds:F2}ms, p95={applySamples[(int)Math.Ceiling(rounds*.95)-1]:F2}ms, max={applySamples[rounds-1]:F2}ms, collections={applyCollections}.");
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        private static void Require(bool condition,string message) {if(!condition) throw new InvalidOperationException(message);}
    }
}
