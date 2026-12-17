using System;
using System.Linq;
using System.IO;
using Remains.Persistence;
using Remains.Networking;
using Remains.Diagnostics;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Remains.Editor
{
    public static class StartupRoomChecks
    {
        public static void CheckSavedFactories()
        {
            string root=Path.Combine(Path.GetTempPath(),"remains-start-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Anatomy.Load();WeaponCatalog.Load();
                SessionStartupChecks.CheckIntentAt(Path.Combine(root,"intent"));
                CheckSelection(Path.Combine(root,"selection"));
                RecoveryCaptureChecks.RunAt(Path.Combine(root,"recovery"));
                var world=new WorldState{seed=104,mechanismVersion=1};
                var catalog=FactoryCatalogAsset.Load();
                for(int i=0;i<10;i++)
                {
                    var level=WorldFactories.Level(i);
                    FactoryPreparation.Create(world,catalog,i);
                    FactoryContentSources.Prepare(world,level);
                    RoomContentInstaller.Apply(world,RoomContentBatch.Read(RoomAuthoring.Load(level,world),level));
                    FactoryContentSources.Clear();
                    if(i==0 || i==9)Measure(world,Path.Combine(root,"save"+i),i+1);
                }
                Debug.Log("Startup selection PASS");
            }
            finally
            {
                FactoryContentSources.Clear();
                Directory.Delete(root,true);
            }
        }

        // This probe registers handlers in an isolated batch Editor only. It never opens a server socket.
        private static void MeasureHost(SaveStore store,WorldState saved,int count)
        {
            if(!Application.isBatchMode || Mirror.NetworkServer.active || Mirror.NetworkClient.active)
                throw new InvalidOperationException("Проверка загрузки хоста требует отдельного фонового Editor.");
            var root=new GameObject("Проверка запуска хоста");
            try
            {
                var session=root.AddComponent<CoopSession>();
                session.ConfigureRules(GameplayRuleSet.CreateDefault());
                session.Saves=store;
                session.PropImpacts.RegisterServer();
                var start=typeof(CoopSession).GetMethod("StartSelectedWorld",BindingFlags.Instance|BindingFlags.NonPublic)
                    ??throw new MissingMethodException(nameof(CoopSession),"StartSelectedWorld");
                var selected=new SaveStore.Selection(store.SelectedSnapshot());
                FrameHitchLog.MeasureOnly();
                FrameHitchLog.TakeSections();
                var timer=Stopwatch.StartNew();
                start.Invoke(session,new object[]{selected,false,false});
                timer.Stop();
                var sections=FrameHitchLog.TakeSections();
                var live=session.ServerWorld;
                if(live.worldId!=saved.worldId || live.actors.Count(a=>a.level!="hub")!=saved.actors.Count ||
                    live.containers.Count(c=>c.level!="hub")!=saved.containers.Count ||
                    !live.actors.Any(a=>a.level=="hub") || !sections.Any(s=>s.Name=="Запуск мира: всего"))
                    throw new InvalidOperationException("Неверное состояние после запуска хоста.");
                MeasureDoor(live,count);
                Debug.Log($"Host startup PASS: заводов {count}, всего {timer.Elapsed.TotalMilliseconds:F1} мс. "+
                    string.Join(", ",sections.OrderByDescending(s=>s.Milliseconds).Take(12).Select(s=>$"{s.Name}={s.Milliseconds:F1}")));
            }
            finally
            {
                Mirror.NetworkServer.UnregisterHandler<PropImpactRequest>();
                Mirror.NetworkServer.UnregisterHandler<PropImpactSampleMessage>();
                UnityEngine.Object.DestroyImmediate(root);
                FactoryContentSources.Clear();
            }
        }

        private static void MeasureDoor(WorldState world,int count)
        {
            var composer=new WorldTickComposer();
            int slot=world.doors.FindIndex(d=>d.level=="factory:0" && d.CanInteract && !d.Locked && d.alarmLevel==0);
            if(slot<0)throw new InvalidOperationException("Не найдена дверь для замера.");
            var door=world.doors[slot];
            composer.Next(world,_=>true);
            WorldChanges.Clear(world);
            var timer=new Stopwatch();
            double Measure(bool isolated)
            {
                timer.Restart();
                for(int i=0;i<20;i++)
                {
                    door.open=!door.open;door.revision++;world.revision++;
                    WorldChanges.Mark(world,door);
                    if(isolated)
                    {
                        if(!composer.TryDoor(world,slot,out var tick) || tick.lists.Count!=1 || composer.LastChangedParts!=1)
                            throw new InvalidOperationException("Не отправлено изменение одной двери.");
                    }
                    else if(composer.Next(world,p=>WorldChanges.IsMarked(world,p),false,false,p=>WorldChanges.IsMotionMarked(world,p))==null)
                        throw new InvalidOperationException("Обычный тик потерял дверь.");
                    WorldChanges.Unmark(world,door);
                }
                timer.Stop();
                return timer.Elapsed.TotalMilliseconds/20;
            }
            double regular=Measure(false),single=Measure(true);
            if(composer.Next(world,_=>true)!=null)throw new InvalidOperationException("Повторное изменение после отправки двери.");
            Debug.Log($"Door sample: заводов {count}, сборка общего тика {regular:F3} мс, одной двери {single:F3} мс.");
        }

        private static void Measure(WorldState world,string path,int count)
        {
            var saved=new SaveStore(path).SaveWorld(world);
            var store=new SaveStore(path);
            var timer=Stopwatch.StartNew();
            var snapshot=store.SelectedSnapshot();
            double read=timer.Elapsed.TotalMilliseconds;
            var selection=new SaveStore.Selection(snapshot);
            if(selection.Content.fingerprint!=world.weaponContent.fingerprint || store.SelectedSnapshot(snapshot)!=snapshot)
                throw new InvalidOperationException("Состав мира или выбор копии изменился.");
            store.SelectContinuation(snapshot);
            var live=store.LoadSelection(selection);
            double load=timer.Elapsed.TotalMilliseconds-read;
            timer.Restart();
            var plan=new StartupRoomPlan(live,new HubPartyDefeatRule());
            FactoryContentSources.Prepare(live,plan.InitialLevels);
            timer.Stop();
            if(snapshot.Id!=saved.Id || live.actors.Count!=world.actors.Count || live.containers.Count!=world.containers.Count ||
                !plan.InitialLevels.SequenceEqual(new[]{"hub"}) || plan.SavedLevels.Length!=count+1)
                throw new InvalidOperationException("Потери при чтении мира с заводами: "+count);
            Debug.Log($"Startup sample: заводов {count}, NPC {live.actors.Count}, контейнеров {live.containers.Count}, символов {saved.JsonLength}, чтение и проверка {read:F1} мс, выбор, запись и миграции {load:F1} мс, план и источники {timer.Elapsed.TotalMilliseconds:F2} мс.");
            MeasureHost(store,world,count);
        }

        private static void CheckSelection(string path)
        {
            var store=new SaveStore(path);
            var world=new WorldState{seed=104};
            var first=store.SaveWorld(world);
            var selected=new SaveStore.Selection(store.SelectedSnapshot());
            var content=selected.Content;
            content.fingerprint="changed";
            if(selected.Content.fingerprint!=first.CreateLiveWorld().weaponContent.fingerprint)
                throw new InvalidOperationException("Проверка состава изменила исходный снимок.");
            world.seed=105;
            var other=store.SaveWorld(world);
            if(store.SelectedSnapshot(first).Id!=other.Id)throw new InvalidOperationException("Потеря внешней замены.");
            try {store.LoadSelection(selected);throw new Exception("Принята подмена перед запуском.");}
            catch(InvalidDataException) {}
            store.SelectContinuation(first);
            string active=Path.Combine(path,"world.json"),flat=Path.Combine(path,"Worlds",first.WorldId+".json");
            var stamp=new DateTime(2020,1,1,0,0,0,DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(active,stamp);File.SetLastWriteTimeUtc(flat,stamp);
            store.SelectContinuation(first);
            if(File.GetLastWriteTimeUtc(active)!=stamp || File.GetLastWriteTimeUtc(flat)!=stamp)
                throw new InvalidOperationException("Одинаковые копии перезаписаны при повторном выборе.");
            var live=store.LoadSelection(selected);
            if(live.seed!=104)throw new InvalidOperationException("Подмена выбранной ветви.");
            live.seed=0;
            try {store.LoadSelection(selected);throw new Exception("Повторная передача изменяемого мира.");}
            catch(InvalidOperationException) {}
            if(selected.Snapshot.CreateLiveWorld().seed!=104)throw new InvalidOperationException("Копия изменилась после запуска.");
        }

        public static void Run()
        {
            try
            {
                Anatomy.Load();WeaponCatalog.Load();
                var world=new WorldState{seed=104,mechanismVersion=1};
                var catalog=FactoryCatalogAsset.Load();
                const string level="factory:0";
                for(int i=0;i<10;i++)
                {
                    FactoryPreparation.Create(world,catalog,i);
                    if(i!=0)world.props.Add(new PropState{id="body:"+i,level=WorldFactories.Level(i)});
                }
                FactoryContentSources.Prepare(world,level);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(RoomAuthoring.Load(level,world),level));
                var actor=world.actors.First(a=>a.level==level && !a.player);
                var layout=RoomLayout.Load(level,world);
                actor.x=layout.spawnX;actor.y=layout.bottom-10;
                FactoryContentSources.Clear();
                var timer=Stopwatch.StartNew();
                var plan=new StartupRoomPlan(world,new HubPartyDefeatRule());
                FactoryContentSources.Prepare(world,plan.InitialLevels);
                timer.Stop();
                if(plan.SavedLevels.Length!=11 || !plan.InitialLevels.SequenceEqual(new[]{"hub"}) || !plan.Deferred(level))
                    throw new InvalidOperationException("Пустующие заводы загружаются вместе с хабом.");
                var player=new ActorState{id="saved",player=true,connected=false,level="factory:1"};
                world.actors.Add(player);
                var other=new StartupRoomPlan(world,new HubPartyDefeatRule());
                if(other.Deferred(player.level) || other.InitialLevels.Length!=2)
                    throw new InvalidOperationException("Потерян уровень отключённого игрока.");
                world.actors.Remove(player);
                int count=world.actors.Count,boxes=world.containers.Count,backups=0;
                FactoryContentSources.Prepare(world,level);
                var content=RoomContentBatch.Read(RoomAuthoring.Load(level,world),level);
                RoomContentInstaller.Apply(world,content);
                var room=RoomLayout.Load(level,world);
                WorldChanges.Clear(world);
                plan.Restore(world,level,room,12,content,()=>backups++);
                if(plan.Deferred(level) || !plan.Deferred("factory:1") || actor.y<room.bottom || !WorldChanges.IsMarked(world,actor) ||
                    backups==0 || world.actors.Count!=count || world.containers.Count!=boxes)
                    throw new InvalidOperationException($"Вход на завод: позиция {actor.y}, копий {backups}, жителей {count}/{world.actors.Count}, контейнеров {boxes}/{world.containers.Count}.");
                long revision=world.revision;
                if(RoomContentInstaller.Apply(world,content) || world.actors.Count!=count || world.containers.Count!=boxes)
                    throw new InvalidOperationException("Повторная установка содержимого.");
                plan.Restore(world,level,room,13,content,()=>throw new InvalidOperationException("Повтор восстановления."));
                if(world.revision!=revision)throw new InvalidOperationException("Повторная миграция.");
                Debug.Log($"Startup rooms PASS: 10 раскладок, выбор и подготовка источников хаба {timer.Elapsed.TotalMilliseconds:F2} мс, первый вход {count} NPC, {boxes} контейнеров.");
            }
            finally {FactoryContentSources.Clear();}
        }
    }
}
