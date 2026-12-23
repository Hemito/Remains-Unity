using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Remains.Editor
{
    public static class WorldCatalogChecks
    {
        public static void RunStandalone()
        {
            Anatomy.Load();
            Remains.Content.WeaponCatalog.Load();
            Run();
            WorldCatalogContentionChecks.Run();
        }
        public static void Run()
        {
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests/world-catalog",Guid.NewGuid().ToString("N")));
            var store=new SaveStore(root);
            var empty=store.Catalog.Read();
            Require(!empty.needsRebuild && empty.entries.Count==0 && empty.readPayloads==0 && !empty.wroteIndex,"Пустая библиотека принята за повреждённую или пишет индекс при просмотре");
            CheckSummaryIsolation();CheckBrowseDoesNotPrepare(root+"-prepare");
            var world=new WorldState();WorldHistory.BeginContinuation(world);
            world.extensions=new Dictionary<string,Newtonsoft.Json.Linq.JToken> {{"catalog-check-data",new string('x',8192)}};
            for(int i=0;i<80;i++)
            {
                world.checkpointSequence=i;world.revision=i;
                var copy=new RecoverySnapshot(StateJson.ToJson(world));
                string path=Path.Combine(store.DirectoryPath,"Worlds",world.worldId,"Snapshots",copy.Id+".json");
                Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,copy.Json);
            }
            var current=store.SaveWorld(world);var branch=world.Copy();WorldHistory.BeginContinuation(branch);branch.revision=1;
            var alternative=store.SaveWorld(branch);store.SelectContinuation(current);
            var absent=store.Catalog.Read();
            Require(absent.needsRebuild && absent.readPayloads==0 && !absent.wroteIndex,"Открытие существующего архива без индекса читает payload или скрывает восстановление");
            var cold=store.Catalog.Rebuild();
            string index=Path.Combine(store.DirectoryPath,"Library","world-catalog.json");
            byte[] indexBytes=File.ReadAllBytes(index);long indexTicks=File.GetLastWriteTimeUtc(index).Ticks;
            var warm=store.Catalog.Read();
            Require(!warm.readIndex && !warm.wroteIndex && File.GetLastWriteTimeUtc(index).Ticks==indexTicks && File.ReadAllBytes(index).SequenceEqual(indexBytes),
                "Неизменный список перечитывает/переписывает JSON индекс");
            // Returned DTOs cannot corrupt the private memory index.
            warm.files[0].summary.worldId="modified-by-caller";
            var detached=store.Catalog.Read();
            Require(detached.files.All(entry=>entry.summary?.worldId!= "modified-by-caller") && !detached.readIndex && !detached.wroteIndex,
                "Mod-facing DTO заменил внутренний индекс");
            warm=detached;
            // Saving rotates the archive (SaveStore.ArchiveKept): the 80 written copies are pruned to the newest ones.
            var archived=Directory.GetFiles(Path.Combine(store.DirectoryPath,"Worlds",world.worldId,"Snapshots"),"*.json");
            Require(archived.Length<=SaveStore.ArchiveKept && archived.Any(file=>Path.GetFileNameWithoutExtension(file)==current.Id) &&
                archived.Any(file=>Path.GetFileNameWithoutExtension(file)==alternative.Id),$"Ротация архива: копий {archived.Length}, текущая и ветка должны остаться.");
            Require(cold.readPayloads>0 && cold.readPayloads<=cold.inspectedFiles && cold.inspectedFiles>=archived.Length,"Явная индексация не прочитала неизвестные архивные файлы");
            Require(warm.readPayloads==0,"Повторный список перечитывает полные снимки");
            Require(warm.entries.Count==1 && warm.entries[0].summary.snapshot==alternative.Id,"Предок не скрыт по ancestry");
            Require(warm.selected.snapshot==current.Id,"Описание выбранного мира заменено более поздним архивом");
            using(File.Open(Path.Combine(store.DirectoryPath,"world.json"),FileMode.Open,FileAccess.Read,FileShare.None))
            using(File.Open(archived[0],FileMode.Open,FileAccess.Read,FileShare.None))
            {
                var locked=store.Catalog.Read();
                Require(!locked.needsRebuild && locked.readPayloads==0 && locked.selected?.snapshot==current.Id &&
                    locked.files.Count==warm.files.Count && locked.entries.Single().summary.snapshot==alternative.Id,
                    "Просмотр зависит от доступа к содержимому выбранного мира или архива.");
            }
            Require(warm.entries[0].Load(store.DirectoryPath).Json==alternative.Json,"Полный выбранный пакет изменился");
            var baseBeforeSave=File.ReadAllBytes(index);long baseBeforeTicks=File.GetLastWriteTimeUtc(index).Ticks;
            long writeCount=store.Catalog.MetadataWrites,writeBytes=store.Catalog.MetadataBytes;
            var fork=world.Copy();WorldHistory.BeginContinuation(fork);fork.revision=900;
            var divergent=store.SaveWorld(fork);var changed=store.Catalog.Read();
            Require(File.ReadAllBytes(index).SequenceEqual(baseBeforeSave) && File.GetLastWriteTimeUtc(index).Ticks==baseBeforeTicks &&
                store.Catalog.MetadataWrites-writeCount<=4 && store.Catalog.MetadataBytes-writeBytes<16384,
                "Локальное сохранение переписало базовый каталог или записало больше своих малых описаний");
            Require(!changed.needsRebuild && !changed.wroteIndex && changed.readPayloads==0 && changed.entries.Count==2 &&
                changed.entries.Any(e=>e.summary.snapshot==divergent.Id) && changed.entries.Any(e=>e.summary.snapshot==alternative.Id),
                "Штатная запись не обновила индекс готовыми описаниями или потеряла независимые ветви");
            string archive=Path.Combine(store.DirectoryPath,"Worlds",fork.worldId,"Snapshots",divergent.Id+".json");
            var held=changed.entries.Single(e=>e.summary.snapshot==divergent.Id);
            string preserved=File.ReadAllText(archive);File.WriteAllText(archive,preserved+" ");
            bool rejected=false;try {held.Load(store.DirectoryPath);} catch(InvalidDataException) {rejected=true;}
            Require(rejected,"Изменённый после открытия пакет не отклонён по хешу");File.WriteAllText(archive,preserved);
            string cache=Path.Combine(store.DirectoryPath,"Library","world-catalog.json");File.WriteAllText(cache,"broken-index");
            var damaged=store.Catalog.Read();
            Require(damaged.needsRebuild && damaged.readPayloads==0 && !damaged.wroteIndex && File.ReadAllText(cache)=="broken-index",
                "Чтение повреждённого индекса само запустило восстановление");
            bool deletionRefused=false;try {new WorldLibrary(store).Delete(world.worldId);} catch(InvalidOperationException) {deletionRefused=true;}
            Require(deletionRefused && File.Exists(archive),"Удаление при неполном индексе переместило часть мира");
            var rebuilt=store.Catalog.Rebuild();
            Require(damaged.readIndex && rebuilt.wroteIndex && rebuilt.warnings.Any(w=>w.Contains("Индекс миров требует восстановления")) && rebuilt.readPayloads<=rebuilt.inspectedFiles &&
                rebuilt.entries.Count==2,"Повреждённый индекс не восстановлен явно из исходников");
            Require(File.ReadAllText(archive)==preserved,"Восстановление индекса изменило снимок");
            string oversized=Path.Combine(store.DirectoryPath,"Worlds","invalid-number.json");
            File.WriteAllText(oversized,"{\"schema\":1,\"worldId\":\""+world.worldId+"\",\"revision\":999999999999999999999999999999999999999}");
            var external=store.Catalog.Read();
            Require(external.needsRebuild && external.readPayloads==0 && !external.wroteIndex,"Внешний новый файл прочитан в обычном списке");
            var beforeCancel=File.ReadAllBytes(cache);var canceled=new System.Threading.CancellationTokenSource();canceled.Cancel();
            bool stopped=false;try {store.Catalog.Rebuild(canceled.Token);} catch(OperationCanceledException) {stopped=true;}
            Require(stopped && File.ReadAllBytes(cache).SequenceEqual(beforeCancel),"Отмена rebuild опубликовала частичный индекс");
            var invalid=store.Catalog.Rebuild();
            Require(invalid.entries.Count==2 && invalid.warnings.Any(w=>w.Contains("invalid-number.json")),
                "Число вне диапазона остановило весь список или не показало диагностику");
            CheckCompactionReplay(store);
            CheckCampaignIndex(Path.Combine(root,"modes"));
            new WorldLibrary(store).Delete(world.worldId);
            Require(store.Catalog.Read().entries.Count==0 && store.SelectedSnapshot()==null &&
                File.Exists(oversized) &&
                Directory.EnumerateFiles(Path.Combine(store.DirectoryPath,"DeletedWorlds"),"*.json",SearchOption.AllDirectories).Count()>=archived.Length,
                "Удаление потеряло архивные снимки/ветви или оставило мир в списке");
            Debug.Log($"Индекс миров: PASS — {cold.inspectedFiles} файлов, повторное чтение payload=0, ancestry/ветви, штатная запись без payload-read, строгий выбор, отдельная пересборка и обратимое удаление.");
        }
        private static void CheckCampaignIndex(string root)
        {
            var store=new SaveStore(root);
            var free=store.SaveWorld(new WorldState());
            var story=store.SaveWorld(new WorldState {campaign=new CampaignState {training=true}});
            void CheckModes()
            {
                var catalog=store.Catalog.Read();
                Require(!catalog.needsRebuild && catalog.readPayloads==0 && catalog.selected?.campaign==true &&
                    catalog.entries.Single(e=>e.summary.snapshot==story.Id).summary.campaign &&
                    !catalog.entries.Single(e=>e.summary.snapshot==free.Id).summary.campaign,
                    "Каталог изменил режим сюжетного или свободного мира.");
                var copies=store.Continuations();
                Require(copies.Count==2 && copies.Single(s=>s.Id==story.Id).CreateLiveWorld().campaign?.training==true &&
                    copies.Single(s=>s.Id==free.Id).CreateLiveWorld().campaign==null,"Потеря режима при загрузке из списка.");
            }
            CheckModes();
            store.Catalog.Rebuild();
            CheckModes();
            // Воспроизводим старый индекс с неверным признаком и корректной суммой.
            string path=Path.Combine(root,"Library","world-catalog.json");
            var cache=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
            var body=Newtonsoft.Json.Linq.JObject.Parse((string)cache["payload"]);
            foreach(var entry in body["entries"])entry["summary"]["campaign"]=false;
            string payload=body.ToString(Newtonsoft.Json.Formatting.None);
            cache["version"]=1;cache["payload"]=payload;cache["hash"]=RecoverySnapshot.Fingerprint(payload);
            File.WriteAllText(path,cache.ToString());
            var old=store.Catalog.Read();
            Require(old.needsRebuild && old.readPayloads==0 && !old.wroteIndex,"Старый индекс принят или молча перестроен.");
            Require(store.Catalog.Rebuild().readPayloads>0,"Не восстановлены режимы из полных файлов.");
            CheckModes();
            Debug.Log("Режимы миров PASS, раздельные записи, уплотнение и восстановление старого индекса.");
        }
        private static void CheckCompactionReplay(SaveStore store)
        {
            // Simulate a crash after atomic base publication and before removal of its incorporated overrides.
            var world=store.SelectedSnapshot().CreateLiveWorld();world.revision++;
            store.SaveWorld(world);
            string directory=Path.Combine(store.WorldDirectoryPath,"Library","world-catalog-records");
            var previous=Directory.GetFiles(directory,"*.json").ToDictionary(path=>path,File.ReadAllBytes);
            var expected=store.Catalog.Rebuild().entries.Select(entry=>entry.summary.snapshot).ToArray();
            foreach(var item in previous) File.WriteAllBytes(item.Key,item.Value);
            var replay=store.Catalog.Read();
            Require(!replay.needsRebuild && replay.readPayloads==0 && replay.entries.Select(entry=>entry.summary.snapshot).SequenceEqual(expected),
                "Повтор metadata после compaction откатил или скрыл опубликованную базу");
            store.Catalog.Rebuild();
        }
        private static void CheckSummaryIsolation()
        {
            var state=new WorldState();WorldHistory.BeginContinuation(state);WorldHistory.BeginContinuation(state);
            var snapshot=RecoverySnapshot.FromWorld(state);var summary=WorldSummary.From(snapshot);long sequence=summary.ancestors[0].sequence;
            state.ancestors[0].sequence=999;summary.ancestors[0].sequence=888;
            Require(WorldSummary.From(snapshot).ancestors[0].sequence==sequence,"Малое описание снимка меняется через исходный мир или выданный DTO");
        }
        private static void CheckBrowseDoesNotPrepare(string root)
        {
            int prepare=0;var catalog=new WorldCatalog(root,null,_=>prepare++,null,()=>prepare==0);
            Require(catalog.Read().needsRebuild && prepare==0,"Просмотр незаметно запускает перенос библиотеки");
            Require(!catalog.Rebuild().needsRebuild && prepare==1,"Явное восстановление не подготовило библиотеку");
        }
        public static void BenchmarkReadOnly()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"--catalog-source");
            if(option<0 || option+1>=args.Length) throw new InvalidOperationException("Нужен явный --catalog-source для чтения проверяемого профиля.");
            string source=args[option+1];
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests/library-real-profile-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")));Directory.CreateDirectory(output);
            var watch=Stopwatch.StartNew();var catalog=new WorldCatalog(source,Path.Combine(output,"world-catalog.json"));
            var before=catalog.Read();
            if(before.readPayloads!=0 || !before.needsRebuild && before.inspectedFiles>0) throw new InvalidOperationException("Холодный browse нарушил контракт индекса.");
            var rebuilt=catalog.Rebuild();double rebuilding=watch.Elapsed.TotalMilliseconds;watch.Restart();
            var cold=catalog.Read();double initial=watch.Elapsed.TotalMilliseconds;watch.Restart();
            var warm=catalog.Read();double cached=watch.Elapsed.TotalMilliseconds;
            File.WriteAllText(Path.Combine(output,"report.json"),StateJson.ToJson(new Benchmark {source=source,
                inspectedFiles=cold.inspectedFiles,readPayloads=cold.readPayloads,cachedReads=warm.readPayloads,rebuildMs=rebuilding,rebuildPayloads=rebuilt.readPayloads,
                initialMs=initial,cachedMs=cached,heads=warm.entries.Count,warnings=warm.warnings,first=Phase.From(cold),repeated=Phase.From(warm),rebuilding=Phase.From(rebuilt)},true));
            if(warm.readPayloads!=0) throw new InvalidOperationException("Повторный список прочитал тела снимков профиля.");
            Debug.Log($"Профиль прочитан без изменения исходников: файлов={cold.inspectedFiles}, продолжений={warm.entries.Count}, первое чтение={initial:F1} мс, повтор={cached:F1} мс, payload повтор={warm.readPayloads}.");
        }
        public static void BuildAndBenchmark() {BenchmarkReadOnly();PrototypeBuild.Build();}
        [Serializable] private sealed class Benchmark {public string source;public int inspectedFiles,readPayloads,cachedReads,rebuildPayloads,heads;public double initialMs,cachedMs,rebuildMs;public List<string> warnings;public Phase first,repeated,rebuilding;}
        [Serializable] private sealed class Phase
        {
            public double totalMs,waitMs,indexMs,scanMs,filterMs,prepareMs;
            public static Phase From(WorldCatalogResult result)=>new() {totalMs=result.totalMs,waitMs=result.waitMs,indexMs=result.indexMs,
                scanMs=result.scanMs,filterMs=result.filterMs,prepareMs=result.prepareMs};
        }
        private static void Require(bool valid,string reason) {if(!valid) throw new InvalidOperationException("Индекс миров: "+reason);}
    }
}
