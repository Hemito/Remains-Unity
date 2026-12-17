using System;
using System.Collections;
using Remains.Runtime;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class RoomAssetCleanupChecks
    {
        private static void Require(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Очистка локации: "+detail);
        }

        public static void Run()
        {
            var queue=new RoomAssetCleanup();
            int issued=0,finished=0;
            bool playing=false;
            IEnumerator Start(bool urgent=false)
            {
                Require(queue.Request(urgent) && queue.Running,"не запущено ожидание");
                return queue.Drain(()=>playing,pressure=>
                {
                    Require(!playing || pressure,"фоновый обход во время игры");
                    issued++;
                    return null;
                },(pressure,elapsed)=>finished++);
            }

            var batch=Start();
            Require(batch.MoveNext() && !queue.Request(false),"два запуска на одном завершении");
            Require(batch.MoveNext() && batch.MoveNext() && batch.MoveNext() && issued==0,"не дождались последнего Destroy");
            Require(batch.MoveNext() && issued==1 && !queue.Request(true),"дубль при нехватке памяти");
            Require(!batch.MoveNext() && !queue.Running && finished==1,"не завершилась первая очистка");

            batch=Start();
            Require(batch.MoveNext() && batch.MoveNext(),"нет задержки перед очисткой");
            playing=true;
            Require(!batch.MoveNext() && issued==1 && !queue.Running,"очистка совпала с переподключением");
            batch=Start(true);
            Require(batch.MoveNext() && batch.MoveNext() && batch.MoveNext() && issued==2,"не отработал сигнал памяти");
            playing=false;
            Require(!queue.Request(false),"второй параллельный обход");
            while(batch.MoveNext())Require(issued<=3,"очередь не завершается");
            Require(!queue.Running && issued==3 && finished==3,"потеря запроса при завершении сессии");

            batch=Start();
            Require(batch.MoveNext() && !queue.Request(true),"не объединены сигнал памяти и выход");
            playing=true;
            while(batch.MoveNext())Require(issued<=4,"повтор сигнала памяти");
            Require(issued==4 && finished==4 && !queue.Running,"сигнал памяти отменён при быстром входе");
            Debug.Log("Очередь очистки: PASS — объединение, повторный вход, нехватка памяти и завершение во время обхода.");
        }

        public static void RunBatch()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Проверка выгрузки требует отдельного фонового Editor.");
            try
            {
                Run();
                var queue=new RoomAssetCleanup();
                int issued=0,finished=0;
                Require(queue.Request(false),"нет запроса после выхода");
                var routine=queue.Drain(()=>false,urgent=>
                {
                    issued++;
                    return Resources.UnloadUnusedAssets();
                },(urgent,elapsed)=>finished++);
                double deadline=EditorApplication.timeSinceStartup+60;
                AsyncOperation pending=null;
                void Tick()
                {
                    try
                    {
                        Require(EditorApplication.timeSinceStartup<deadline,"превышено время ожидания");
                        if(pending!=null && !pending.isDone)return;
                        if(routine.MoveNext())
                        {
                            pending=routine.Current as AsyncOperation;
                            return;
                        }
                        Require(issued==1 && finished==1 && !queue.Running && pending!=null && pending.isDone,
                            "глобальная выгрузка не завершилась");
                        Debug.Log("RoomAssetCleanupChecks PASS — одна штатная выгрузка завершена в Editor.");
                        EditorApplication.update-=Tick;
                        EditorApplication.Exit(0);
                    }
                    catch(Exception error)
                    {
                        EditorApplication.update-=Tick;
                        Debug.LogException(error);
                        EditorApplication.Exit(1);
                    }
                }
                EditorApplication.update+=Tick;
            }
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }
    }
}
