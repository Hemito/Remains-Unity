using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Remains.Domain;
using Remains.Persistence;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Remains.Editor
{
    // Controlled contention in an isolated library. The writer owns the actual named
    // SaveAccess mutex on its own thread, then performs a real SaveRecovery before release.
    // This measures lock waiting, not cold Windows file-cache performance or disk throughput.
    public static class WorldCatalogContentionChecks
    {
        private const int TimeoutMs=10000,HoldMs=300;
        [Serializable] public sealed class Phase
        {
            public double waitMs,indexMs,scanMs,filterMs,totalMs;
            public int inspectedFiles,readPayloads,entries;
            public bool needsRebuild,wroteIndex;
        }
        [Serializable] public sealed class Report
        {
            public bool success,writerAcquiredProductionMutex,readerObservedWaiting,readerCompletedWhileHeld,cancellationWhileHeld;
            public string detail,utc,root,firstSnapshot,publishedSnapshot;
            public double holdObservationMs,writerLeaseMs,writerPublicationMs,readerWallMs,canceledReadMs;
            public Phase initial,contended,repeated;
        }
        public static void RunBatch()
        {try{Run();EditorApplication.Exit(0);}catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}}
        public static Report Run()
        {
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/catalog-contention-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")));
            Directory.CreateDirectory(output);
            var report=new Report {utc=DateTime.UtcNow.ToString("O"),root=Path.Combine(output,"profile")};
            using var writerHeld=new ManualResetEventSlim();using var publish=new ManualResetEventSlim();
            using var readerStarted=new ManualResetEventSlim();using var readerDone=new ManualResetEventSlim();
            using var cancel=new CancellationTokenSource(TimeoutMs);
            Thread writer=null,reader=null;Exception writerError=null,readerError=null;WorldCatalogResult result=null;
            try
            {
                var store=new SaveStore(report.root);
                var state=new WorldState();WorldHistory.BeginContinuation(state);
                var first=RecoverySnapshot.FromWorld(state);store.SaveRecovery(first);store.Catalog.Rebuild();
                report.firstSnapshot=first.Id;report.initial=Describe(store.Catalog.Read());
                state.revision++;state.checkpointSequence++;
                var next=RecoverySnapshot.FromWorld(state);report.publishedSnapshot=next.Id;
                Require(next.Id!=first.Id,"Фикстура не создала новый снимок.");
                writer=new Thread(()=>
                {
                    var lease=Stopwatch.StartNew();
                    try
                    {
                        using(SaveAccess.Enter(store.WorldDirectoryPath,cancel.Token))
                        {
                            lease.Restart();report.writerAcquiredProductionMutex=true;writerHeld.Set();
                            if(!publish.Wait(TimeoutMs,cancel.Token))throw new TimeoutException("Writer не получил команду публикации.");
                            var publication=Stopwatch.StartNew();store.SaveRecovery(next);
                            report.writerPublicationMs=publication.Elapsed.TotalMilliseconds;
                        }
                        report.writerLeaseMs=lease.Elapsed.TotalMilliseconds;
                    }
                    catch(Exception error){writerError=error;writerHeld.Set();}
                }) {IsBackground=true,Name="Catalog contention writer"};
                writer.Start();Require(writerHeld.Wait(TimeoutMs),"Writer не подтвердил захват mutex.");
                if(writerError!=null)throw new InvalidOperationException("Writer не захватил SaveAccess.",writerError);
                // Independent proof that the live production lock blocks another thread:
                // a cancelable Read must cancel inside SaveAccess instead of reading early.
                using(var blockedCancellation=new CancellationTokenSource(150))
                {
                    var clock=Stopwatch.StartNew();
                    try{store.Catalog.Read(blockedCancellation.Token);}
                    catch(OperationCanceledException){report.cancellationWhileHeld=true;}
                    report.canceledReadMs=clock.Elapsed.TotalMilliseconds;
                }
                Require(report.cancellationWhileHeld,"Read прошёл удерживаемый production mutex без ожидания/отмены.");
                reader=new Thread(()=>
                {
                    var clock=Stopwatch.StartNew();
                    try {readerStarted.Set();result=store.Catalog.Read(cancel.Token);}
                    catch(Exception error){readerError=error;}
                    finally {report.readerWallMs=clock.Elapsed.TotalMilliseconds;readerDone.Set();}
                }) {IsBackground=true,Name="Catalog contention reader"};
                reader.Start();Require(readerStarted.Wait(TimeoutMs),"Reader не запущен.");
                var observing=Stopwatch.StartNew();
                while(!readerDone.IsSet && observing.ElapsedMilliseconds<1000)
                {
                    if((reader.ThreadState & System.Threading.ThreadState.WaitSleepJoin)!=0){report.readerObservedWaiting=true;break;}
                    Thread.Yield();
                }
                Require(report.readerObservedWaiting,"Reader не наблюдался в ожидании mutex.");
                var hold=Stopwatch.StartNew();report.readerCompletedWhileHeld=readerDone.Wait(HoldMs);
                report.holdObservationMs=hold.Elapsed.TotalMilliseconds;
                Require(!report.readerCompletedWhileHeld,"Reader завершился до публикации writer и снятия mutex.");
                publish.Set();Require(writer.Join(TimeoutMs),"Writer не завершился после разрешения публикации.");
                Require(reader.Join(TimeoutMs),"Reader не завершился после освобождения mutex.");
                if(writerError!=null)throw new InvalidOperationException("Ошибка конкурирующего writer.",writerError);
                if(readerError!=null)throw new InvalidOperationException("Ошибка ожидающего reader.",readerError);
                report.contended=Describe(result);report.repeated=Describe(store.Catalog.Read());
                Require(result.waitMs>=HoldMs-25,"Диагностика waitMs не учла подтверждённое удержание mutex.");
                Require(result.totalMs>=result.waitMs && result.waitMs+result.indexMs+result.scanMs+result.filterMs<=result.totalMs+1,
                    "Фазы каталога не отделяют ожидание от работы после mutex.");
                Require(!result.needsRebuild && !result.wroteIndex && result.readPayloads==0 && result.selected?.snapshot==next.Id &&
                    result.entries.Any(entry=>entry.summary.snapshot==next.Id),"Ожидающий browse прочитал payload/переписал индекс или не увидел завершённую запись.");
                Require(!report.repeated.needsRebuild && !report.repeated.wroteIndex && report.repeated.readPayloads==0,
                    "Повторный browse нарушил metadata-only контракт.");
                Require(result.entries.Single(entry=>entry.summary.snapshot==next.Id).Load(store.WorldDirectoryPath).Id==next.Id,
                    "Выбранный после browse полный снимок не совпал с опубликованным.");
                report.success=true;report.detail="PASS — writer owns production SaveAccess, Read blocks/cancels, wait phase separated, atomic SaveRecovery visible, browse payload0, selected full load exact.";
                Debug.Log($"Каталог при записи: PASS — wait={result.waitMs:F1}мс, index={result.indexMs:F1}, scan={result.scanMs:F1}, filter={result.filterMs:F1}, total={result.totalMs:F1}, payload={result.readPayloads}; отчёт={output}.");
                return report;
            }
            catch(Exception error){report.detail=error.ToString();throw;}
            finally
            {
                publish.Set();cancel.Cancel();
                bool stopped=(writer==null || !writer.IsAlive || writer.Join(TimeoutMs)) & (reader==null || !reader.IsAlive || reader.Join(TimeoutMs));
                if(!stopped){report.success=false;report.detail+="\nПотоки не завершились за ограниченный срок.";}
                File.WriteAllText(Path.Combine(output,"report.json"),JsonUtility.ToJson(report,true));
                if(!stopped)throw new InvalidOperationException(report.detail);
            }
        }
        private static Phase Describe(WorldCatalogResult r)=>new() {waitMs=r.waitMs,indexMs=r.indexMs,scanMs=r.scanMs,filterMs=r.filterMs,totalMs=r.totalMs,
            inspectedFiles=r.inspectedFiles,readPayloads=r.readPayloads,entries=r.entries.Count,needsRebuild=r.needsRebuild,wroteIndex=r.wroteIndex};
        private static void Require(bool valid,string reason)
        {if(!valid)throw new InvalidOperationException("Каталог при конкурирующей записи: "+reason);}
    }
}
