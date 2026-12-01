using System;
using System.Collections.Generic;
using System.Reflection;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class EditorActorShadowPendingChecks
    {
        public static void RunBatch()
        {
            try{Run();EditorApplication.Exit(0);}
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            var root=new GameObject("Проверка версии ожидающего выбора тени");
            ActorShadowPresentation presentation=null;
            try
            {
                var view=root.AddComponent<FactoryLevelView>();
                presentation=new ActorShadowPresentation(view,root.transform);
                const BindingFlags fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
                var type=typeof(ActorShadowPresentation);
                var entryType=type.GetNestedType("Entry",BindingFlags.NonPublic);
                var entry=Activator.CreateInstance(entryType,true);
                type.GetField("level",fields).SetValue(presentation,view);
                var adopt=type.GetMethod("AdoptPending",fields);
                var pending=(List<ActorShadowSource>)entryType.GetField("PendingLamps",fields).GetValue(entry);
                var lamps=(List<ActorShadowSource>)entryType.GetField("Lamps",fields).GetValue(entry);
                var display=(List<ActorShadowSource>)entryType.GetField("DisplayLamps",fields).GetValue(entry);
                lamps.Add(new ActorShadowSource("old-target",Vector2.zero,.1f,.7f));
                display.Add(new ActorShadowSource("old-displayed",Vector2.one,.1f,.4f));
                void Set(string name,object value)=>entryType.GetField(name,fields).SetValue(entry,value);
                bool Flag(string name)=>(bool)entryType.GetField(name,fields).GetValue(entry);
                void ExistingDisplay()
                {
                    Require(lamps.Count==1 && lamps[0].Id=="old-target" && lamps[0].Strength==.7f,"Изменён текущий target выбора тени.");
                    Require(display.Count==1 && display[0].Id=="old-displayed" && display[0].Strength==.4f,"Сброшен текущий display/crossfade тени.");
                }
                Set("Revision",view.ShadowSourceRevision);Set("HasPending",true);Set("PendingSince",Time.unscaledTime);
                pending.Add(new ActorShadowSource("waiting-before-door",Vector2.right,.2f,1));
                // The unprepared view intentionally has no GPU fields: a current selection waits.
                adopt.Invoke(presentation,new[]{entry});
                Require(Flag("HasPending") && pending.Count==1,"Текущий выбор сброшен до готовности полей.");ExistingDisplay();
                typeof(FactoryLevelView).GetProperty("ShadowSourceRevision",fields).SetValue(view,view.ShadowSourceRevision+1);
                foreach(float since in new[]{Time.unscaledTime,Time.unscaledTime-2})
                {
                    pending.Clear();pending.Add(new ActorShadowSource("stale-after-door",Vector2.right,.2f,1));
                    Set("HasPending",true);Set("Queued",false);Set("PendingSince",since);
                    adopt.Invoke(presentation,new[]{entry});
                    Require(!Flag("HasPending") && pending.Count==0 && Flag("Queued"),"Устаревший выбор принят/не поставлен в новую очередь.");ExistingDisplay();
                }
                Set("Revision",view.ShadowSourceRevision);Set("HasPending",true);Set("Queued",false);Set("PendingSince",Time.unscaledTime);
                pending.Add(new ActorShadowSource("fresh-after-door",Vector2.left,.2f,1));
                adopt.Invoke(presentation,new[]{entry});
                Require(Flag("HasPending") && pending.Count==1 && !Flag("Queued"),"Новый выбор ошибочно отвергнут как устаревший.");ExistingDisplay();
                Debug.Log("Ожидающий выбор теней: PASS — смена door/lamp revision отбрасывает stale pending до/после deadline, сохраняет display/crossfade и запрашивает новый выбор.");
            }
            finally{presentation?.Dispose();UnityEngine.Object.DestroyImmediate(root);}
        }
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
