using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Remains.Serialization;

namespace Remains.Persistence
{
    [Serializable]
    public sealed class WorldCatalogEntry
    {
        public string file;
        public long length,ticks;
        public WorldSummary summary;
        public string error;
        public RecoverySnapshot Load(string directory)
        {
            string path=WorldCatalog.Resolve(directory,file);
            var copy=new RecoverySnapshot(File.ReadAllText(path));
            var actual=WorldSummary.From(copy);
            if(StateJson.ToJson(actual)!=StateJson.ToJson(summary))
                throw new InvalidDataException($"Снимок изменился после чтения списка: файл={path}, ожидаемый ID={summary.snapshot}, фактический={copy.Id}. Обновите список.");
            return copy;
        }
    }
    public sealed class WorldCatalogResult
    {
        public List<WorldCatalogEntry> entries=new();
        public List<WorldCatalogEntry> files=new();
        public WorldSummary selected;
        public List<string> warnings=new();
        public int inspectedFiles,readPayloads;
        public bool readIndex,wroteIndex,needsRebuild;
        public string rebuildReason;
        public double waitMs,indexMs,scanMs,filterMs,totalMs,prepareMs;
    }
    // Disposable index. Its contents never replace a save or authorize a grant.
    // File stamps only avoid repeated reads; selection verifies the payload hash.
    public sealed class WorldCatalog
    {
        [Serializable] private sealed class Cache {public int version=1;public string payload,hash;}
        [Serializable] private sealed class Records {public List<WorldCatalogEntry> entries=new();}
        [Serializable] private sealed class Override {public string file;public WorldCatalogEntry entry;public bool removed;}
        private sealed class CachedOverride {public long length,ticks;public Override value;}
        private readonly string directory,cachePath;
        private sealed class MemoryIndex
        {public readonly object gate=new();public Records records;public long length,ticks;public bool warnedIncomplete,invalid;public string invalidReason;public HashSet<string> baselineFiles;
         public readonly Dictionary<string,CachedOverride> overrides=new(StringComparer.OrdinalIgnoreCase);}
        private static readonly ConcurrentDictionary<string,MemoryIndex> Indexes=new(StringComparer.OrdinalIgnoreCase);
        private readonly MemoryIndex memory;
        private readonly object gate;
        private readonly Action<CancellationToken> prepare;
        private readonly Func<IEnumerable<string>> diagnostics;
        private readonly Func<bool> requiresPreparation;
        public WorldCatalog(string directory,string cachePath=null):this(directory,cachePath,null,null) {}
        public WorldCatalog(string directory,string cachePath,Action<CancellationToken> prepare,Func<IEnumerable<string>> diagnostics,Func<bool> requiresPreparation=null)
        {
            this.directory=SavePath.Absolute(directory);
            this.cachePath=SavePath.Absolute(cachePath??Path.Combine(this.directory,"Library","world-catalog.json"));
            memory=Indexes.GetOrAdd(this.cachePath,_=>new MemoryIndex());gate=memory.gate;
            this.prepare=prepare;
            this.diagnostics=diagnostics;
            this.requiresPreparation=requiresPreparation;
        }
        // Browsing never reads world payloads or performs legacy migration.
        public long MetadataWrites {get;private set;}
        public long MetadataBytes {get;private set;}
        private string OverrideDirectory=>Path.Combine(Path.GetDirectoryName(cachePath),Path.GetFileNameWithoutExtension(cachePath)+"-records");
        private string OverridePath(string file)=>Path.Combine(OverrideDirectory,RecoverySnapshot.Fingerprint(file)+".json");
        public WorldCatalogResult Read(CancellationToken cancellation=default)
        {
            var total=System.Diagnostics.Stopwatch.StartNew();
            using var access=SaveAccess.Enter(directory,cancellation);
            lock(gate)
            {
                var result=new WorldCatalogResult {waitMs=total.Elapsed.TotalMilliseconds};
                var watch=System.Diagnostics.Stopwatch.StartNew();
                if(diagnostics!=null) result.warnings.AddRange(diagnostics());
                if(requiresPreparation?.Invoke()==true) NeedRebuild(result,"Старые профили ещё не перенесены в общую библиотеку миров.");
                var known=ReadRecords(result,out bool validCache,cancellation);
                result.indexMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                foreach(var info in Files())
                {
                    cancellation.ThrowIfCancellationRequested();result.inspectedFiles++;
                    string path=info.FullName,relative=Path.GetRelativePath(directory,path);
                    if(validCache && known.Remove(relative,out var entry) && entry.length==info.Length && entry.ticks==info.LastWriteTimeUtc.Ticks)
                        result.files.Add(CopyEntry(entry));
                    else NeedRebuild(result,$"Нет актуального описания файла {relative}.");
                }
                if(validCache && known.Count>0) NeedRebuild(result,"Файлы из индекса удалены или перемещены вне игры.");
                if(!validCache && (result.inspectedFiles>0 || File.Exists(cachePath)))
                    NeedRebuild(result,"Индекс отсутствует или повреждён; требуется явное восстановление списка.");
                result.scanMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                Complete(result);result.filterMs=watch.Elapsed.TotalMilliseconds;
                result.totalMs=total.Elapsed.TotalMilliseconds;return result;
            }
        }
        public WorldCatalogResult Rebuild(CancellationToken cancellation=default)
        {
            var total=System.Diagnostics.Stopwatch.StartNew();
            // This potentially expensive import belongs only to the explicit rebuild action.
            cancellation.ThrowIfCancellationRequested();
            prepare?.Invoke(cancellation);
            double prepareMs=total.Elapsed.TotalMilliseconds;
            using var access=SaveAccess.Enter(directory,cancellation);
            lock(gate)
            {
                var result=new WorldCatalogResult {waitMs=total.Elapsed.TotalMilliseconds-prepareMs,prepareMs=prepareMs};
                var watch=System.Diagnostics.Stopwatch.StartNew();
                if(diagnostics!=null) result.warnings.AddRange(diagnostics());
                var known=ReadRecords(result,out bool validCache,cancellation);bool changed=!validCache || result.needsRebuild || Directory.Exists(OverrideDirectory) && Directory.EnumerateFiles(OverrideDirectory,"*.json").Any();
                result.indexMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                var records=new Records();
                foreach(var info in Files())
                {
                    cancellation.ThrowIfCancellationRequested();result.inspectedFiles++;
                    string path=info.FullName,relative=Path.GetRelativePath(directory,path);
                    WorldCatalogEntry entry;
                    if(known.TryGetValue(relative,out var cached) && cached.length==info.Length && cached.ticks==info.LastWriteTimeUtc.Ticks) entry=CopyEntry(cached);
                    else
                    {
                        changed=true;result.readPayloads++;entry=new WorldCatalogEntry {file=relative,length=info.Length,ticks=info.LastWriteTimeUtc.Ticks};
                        try {entry.summary=WorldFileSummary.Read(path);}
                        catch(Exception error) when(error is InvalidDataException || error is JsonException || error is IOException || error is UnauthorizedAccessException)
                        {entry.error=$"Снимок пропущен: файл={path}; {error.Message}";}
                    }
                    records.entries.Add(entry);
                }
                cancellation.ThrowIfCancellationRequested();
                result.scanMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                if(changed || records.entries.Count!=known.Count)
                {
                    Publish(records,cancellation);result.wroteIndex=true;
                    // Publishing first makes interruption safe: replaying the same overrides is idempotent.
                    if(Directory.Exists(OverrideDirectory)) foreach(string path in Directory.EnumerateFiles(OverrideDirectory,"*.json")) DeleteOverride(path);
                    memory.overrides.Clear();
                }
                result.needsRebuild=false;result.rebuildReason=null;
                result.files=records.entries.Select(CopyEntry).ToList();Complete(result);
                result.filterMs=watch.Elapsed.TotalMilliseconds;result.totalMs=total.Elapsed.TotalMilliseconds;return result;
            }
        }
        private static void NeedRebuild(WorldCatalogResult result,string reason)
        {result.needsRebuild=true;result.rebuildReason??=reason;}
        private static void Complete(WorldCatalogResult result)
        {
            foreach(var entry in result.files)
            {
                if(entry.error!=null) result.warnings.Add(entry.error);
                if(entry.file=="world.json") result.selected=entry.summary;
            }
            var copies=result.files.Where(entry=>entry.summary!=null).GroupBy(entry=>entry.summary.snapshot)
                .Select(group=>group.OrderByDescending(entry=>entry.file.Contains("Snapshots"+Path.DirectorySeparatorChar)).ThenBy(entry=>entry.file,StringComparer.Ordinal).First());
            var heads=copies.GroupBy(entry=>entry.summary.historyVersion==1?entry.summary.worldId+":"+entry.summary.branchId:entry.summary.snapshot)
                .SelectMany(group=>{long latest=group.Max(entry=>entry.summary.sequence);return group.Where(entry=>entry.summary.sequence==latest);}).ToList();
            // Compare only cross-branch fork points; same-branch heads with equal sequence remain distinct.
            var forkPoints=new Dictionary<(string World,string Branch),long>();
            foreach(var head in heads)
            {
                var summary=head.summary;
                if(summary.historyVersion!=1 || summary.ancestors==null)continue;
                foreach(var ancestor in summary.ancestors)
                {
                    if(ancestor.branchId==summary.branchId)continue;
                    var key=(summary.worldId,ancestor.branchId);
                    if(!forkPoints.TryGetValue(key,out long sequence) || ancestor.sequence>sequence)forkPoints[key]=ancestor.sequence;
                }
            }
            result.entries=heads.Where(entry=>entry.summary.historyVersion!=1 ||
                !forkPoints.TryGetValue((entry.summary.worldId,entry.summary.branchId),out long sequence) || entry.summary.sequence>sequence)
                .OrderBy(entry=>entry.summary.worldId,StringComparer.Ordinal).ThenBy(entry=>entry.summary.snapshot,StringComparer.Ordinal).ToList();
        }
        // Called before the first game's write. A missing index of an existing library is never declared complete.
        internal bool CanInitializeEmpty()=>!File.Exists(cachePath) && !Files().Any();
        internal void UpdateWritten(IReadOnlyList<(string File,RecoverySnapshot Snapshot)> written,IReadOnlyList<string> removed,bool initializeEmpty)
        {
            using var access=SaveAccess.Enter(directory);
            lock(gate)
            {
                var result=new WorldCatalogResult();ReadCache(result,out bool valid);
                if(!valid && initializeEmpty) {Publish(new Records(),default);valid=true;}
                if(!valid && !memory.warnedIncomplete)
                {UnityEngine.Debug.LogWarning($"Индекс миров неполон: cache={cachePath}. Новые описания записаны отдельно; существующую библиотеку нужно явно проиндексировать.");memory.warnedIncomplete=true;}
                foreach(string file in removed)
                {
                    Resolve(directory,file);
                    // A retired post-compaction snapshot has no base record: remove its override instead
                    // of accumulating one tombstone every three seconds forever.
                    if(valid && memory.baselineFiles.Contains(file)) WriteOverride(new Override {file=file,removed=true});
                    else {string path=OverridePath(file);DeleteOverride(path);memory.overrides.Remove(path);}
                }
                foreach(var write in written)
                {
                    string path=Resolve(directory,write.File);var info=new FileInfo(path);
                    var summary=WorldSummary.From(write.Snapshot);WorldFileSummary.Validate(summary,path);
                    WriteOverride(new Override {file=write.File,entry=new WorldCatalogEntry {file=write.File,length=info.Length,ticks=info.LastWriteTimeUtc.Ticks,summary=summary}});
                }
            }
        }
        private static void DeleteOverride(string path)
        {
            if(File.Exists(path)) File.Delete(path);
            if(File.Exists(path+".previous")) File.Delete(path+".previous");
        }
        private void WriteOverride(Override value)
        {
            string path=OverridePath(value.file),body=StateJson.ToJson(value);
            string text=StateJson.ToJson(new Cache {payload=body,hash=RecoverySnapshot.Fingerprint(body)});
            AtomicSaveFile.Write(path,text,uniqueTemporary:true);
            MetadataWrites++;MetadataBytes+=System.Text.Encoding.UTF8.GetByteCount(text);
            var info=new FileInfo(path);memory.overrides[path]=new CachedOverride {length=info.Length,ticks=info.LastWriteTimeUtc.Ticks,value=value};
        }
        internal void RemoveWritten(IReadOnlyList<string> removed)=>UpdateWritten(Array.Empty<(string,RecoverySnapshot)>(),removed,false);
        // В базовом индексе v1 при уплотнении мог потеряться режим сюжетного мира.
        // Отдельные записи WriteOverride всегда брали исходное описание снимка.
        private const int BaseIndexVersion=2;
        private void Publish(Records records,CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();string body=StateJson.ToJson(records);
            AtomicSaveFile.Write(cachePath,StateJson.ToJson(new Cache {version=BaseIndexVersion,payload=body,hash=RecoverySnapshot.Fingerprint(body)}),uniqueTemporary:true,cancellation:cancellation);
            Remember(records);memory.warnedIncomplete=false;
        }
        private Dictionary<string,WorldCatalogEntry> ReadRecords(WorldCatalogResult result,out bool valid,CancellationToken cancellation)
        {
            var baseline=ReadCache(result,out valid);
            var records=baseline.entries.ToDictionary(entry=>entry.file,StringComparer.OrdinalIgnoreCase);
            var retained=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var overrides=new DirectoryInfo(OverrideDirectory);
            if(overrides.Exists) foreach(var info in overrides.EnumerateFiles("*.json"))
            {
                cancellation.ThrowIfCancellationRequested();
                string path=info.FullName;
                retained.Add(path);
                try
                {
                    Override value;
                    if(memory.overrides.TryGetValue(path,out var cached) && cached.length==info.Length && cached.ticks==info.LastWriteTimeUtc.Ticks) value=cached.value;
                    else
                    {
                        var envelope=StateJson.FromJson<Cache>(File.ReadAllText(path));
                        if(envelope==null || envelope.version!=1 || envelope.payload==null || envelope.hash!=RecoverySnapshot.Fingerprint(envelope.payload))
                            throw new InvalidDataException("Неверная версия или SHA малого описания.");
                        value=StateJson.FromJson<Override>(envelope.payload);
                        if(value==null || string.IsNullOrWhiteSpace(value.file)) throw new InvalidDataException("Нет пути снимка в малом описании.");
                        Resolve(directory,value.file);
                        if(!string.Equals(SavePath.Absolute(path),SavePath.Absolute(OverridePath(value.file)),StringComparison.OrdinalIgnoreCase) ||
                            value.removed && value.entry!=null || !value.removed && (value.entry==null || value.entry.file!=value.file || value.entry.length<0 || value.entry.ticks<0))
                            throw new InvalidDataException("Путь или содержимое малого описания не совпали.");
                        if(value.entry!=null)
                        {
                            if(value.entry.summary==null && value.entry.error==null) throw new InvalidDataException("Пустое малое описание снимка.");
                            if(value.entry.summary!=null) WorldFileSummary.Validate(value.entry.summary,path);
                        }
                        memory.overrides[path]=new CachedOverride {length=info.Length,ticks=info.LastWriteTimeUtc.Ticks,value=value};
                    }
                    if(value.removed) records.Remove(value.file);else records[value.file]=value.entry;
                }
                catch(Exception error) when(error is InvalidDataException || error is IOException || error is ArgumentException || error is JsonException)
                {NeedRebuild(result,"Повреждено малое описание снимка.");result.warnings.Add($"Описание индекса требует восстановления: файл={path}; {error.Message}");}
            }
            foreach(string obsolete in memory.overrides.Keys.Where(path=>!retained.Contains(path)).ToArray()) memory.overrides.Remove(obsolete);
            return records;
        }
        private Records ReadCache(WorldCatalogResult result,out bool valid)
        {
            valid=false;var info=new FileInfo(cachePath);
            if(!info.Exists) {memory.records=null;memory.invalid=false;return new Records();}
            if(memory.invalid && memory.length==info.Length && memory.ticks==info.LastWriteTimeUtc.Ticks)
            {result.warnings.Add(memory.invalidReason);return new Records();}
            if(memory.records!=null && memory.length==info.Length && memory.ticks==info.LastWriteTimeUtc.Ticks)
            {valid=true;return memory.records;}
            try
            {
                result.readIndex=true;
                var cache=StateJson.FromJson<Cache>(File.ReadAllText(cachePath));
                if(cache==null || cache.version is not (1 or BaseIndexVersion) || cache.payload==null || cache.hash!=RecoverySnapshot.Fingerprint(cache.payload))
                    throw new InvalidDataException("Неверная версия или контрольная сумма индекса.");
                var records=StateJson.FromJson<Records>(cache.payload);
                if(records?.entries==null) throw new InvalidDataException("В индексе нет записей.");
                if(cache.version==1 && records.entries.Any(e=>e?.summary is {campaign:false}))
                    throw new InvalidDataException("Старый индекс мог потерять режим кампании. Обновите список миров.");
                var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in records.entries)
                {
                    if(entry==null) throw new InvalidDataException("Пустая запись индекса.");
                    Resolve(directory,entry.file);
                    if(!files.Add(entry.file) || entry.length<0 || entry.ticks<0 || entry.summary==null && entry.error==null)
                        throw new InvalidDataException("Неверная/повторная запись индекса.");
                    if(entry.summary!=null) WorldFileSummary.Validate(entry.summary,entry.file);
                }
                memory.invalid=false;memory.invalidReason=null;memory.records=records;memory.baselineFiles=new HashSet<string>(records.entries.Select(entry=>entry.file),StringComparer.OrdinalIgnoreCase);memory.length=info.Length;memory.ticks=info.LastWriteTimeUtc.Ticks;valid=true;
                return records;
            }
            catch(Exception error) when(error is InvalidDataException || error is IOException || error is ArgumentException || error is JsonException)
            {
                memory.records=null;memory.invalid=true;memory.length=info.Length;memory.ticks=info.LastWriteTimeUtc.Ticks;
                memory.invalidReason=$"Индекс миров требует восстановления: файл={cachePath}; {error.Message}";
                result.warnings.Add(memory.invalidReason);return new Records();
            }
        }
        private void Remember(Records records)
        {
            // Results are mutable mod-facing DTOs. Never expose the private cached index.
            memory.invalid=false;memory.invalidReason=null;memory.records=new Records {entries=records.entries.Select(CopyEntry).ToList()};
            memory.baselineFiles=new HashSet<string>(records.entries.Select(entry=>entry.file),StringComparer.OrdinalIgnoreCase);
            var info=new FileInfo(cachePath);memory.length=info.Length;memory.ticks=info.LastWriteTimeUtc.Ticks;
        }
        private static WorldCatalogEntry CopyEntry(WorldCatalogEntry entry)
        {
            var summary=entry.summary==null?null:WorldSummary.Copy(entry.summary);
            return new WorldCatalogEntry {file=entry.file,length=entry.length,ticks=entry.ticks,summary=summary,error=entry.error};
        }
        // Preserve the metadata supplied by directory enumeration for the current scan only.
        private IEnumerable<FileInfo> Files()
        {
            var active=new FileInfo(Path.Combine(directory,"world.json"));
            if(active.Exists) yield return active;
            var root=new DirectoryInfo(Path.Combine(directory,"Worlds"));
            if(root.Exists) foreach(var info in root.EnumerateFiles("*.json",SearchOption.AllDirectories)) yield return info;
        }
        public static string Resolve(string directory,string relative)
        {
            if(string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new InvalidDataException("Некорректный относительный путь снимка.");
            string full=Path.GetFullPath(Path.Combine(directory,relative));
            string checkedRelative=Path.GetRelativePath(directory,full);
            if(checkedRelative==".." || checkedRelative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal) || Path.IsPathRooted(checkedRelative) ||
                checkedRelative!="world.json" && !checkedRelative.StartsWith("Worlds"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Снимок вне каталога миров: "+relative);
            return SavePath.Absolute(full);
        }
    }
}
