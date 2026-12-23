using System;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    internal static class ShieldChecks
    {
        public static void Run()
        {
            foreach(string type in new[]{"bossultra","alicorn1","alicorn2","alicorn3","bossalicorn"})
            {
                bool boss=type=="bossalicorn",ultra=type=="bossultra";
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Remains/Prefabs/Actors/Creatures/"+type+".prefab");
                var instance=Object.Instantiate(prefab);
                try
                {
                    var field=instance.GetComponentInChildren<ActorShield>(true);
                    var link=new SerializedObject(instance.GetComponent<AtlasActorVisual>()).FindProperty("shield");
                    if(!field || link.objectReferenceValue!=field || !field.Surface || !field.Surface.sharedMaterial ||
                        field.Clip.name!=(boss?"QueenShield":type=="alicorn3"?"GreenShield":"Shield") ||
                        Mathf.Abs(field.transform.localPosition.y-(ultra?1.4f:1))>.001f ||
                        Mathf.Abs(field.transform.localScale.x-(ultra?1.7f:1.5f))>.001f)
                        throw new InvalidOperationException("Поле не подключено "+type);
                    field.Clip.Validate(boss?12:20);
                    var state=new NpcCreatureState();
                    var actor=new ActorState {id=type,actorType=type,creature=state,health=100};
                    void Frame(double t,int number,bool visible=true)
                    {
                        field.Draw(actor,visible,t);
                        if(field.Surface.enabled!=(number>0) || number>0 && field.Surface.sprite!=field.Clip[number-1])
                            throw new InvalidOperationException($"Щит {type} в {t}, ожидался кадр {number}.");
                    }
                    if(boss)
                    {
                        Frame(0,1);Frame(3,1);state.secondPhase=true;
                        Frame(4,2);Frame(4.31,11);Frame(4.35,0);
                        actor.id+=":load";Frame(5,0);
                    }
                    else
                    {
                        Frame(0,0);
                        if(ultra)state.ultra=new UltraCombat {shield=500};
                        else state.alicorn=new AlicornCombat {shield=300};
                        Frame(1,1);Frame(1.31,10);Frame(2,20);Frame(3,0,false);Frame(4,20);
                        if(ultra)state.ultra.shield=0;
                        else state.alicorn.shield=0;
                        Frame(5,0);
                    }
                    actor.down=true;
                    Frame(6,0);
                }
                finally {Object.DestroyImmediate(instance);}
            }
            Debug.Log("ShieldChecks PASS, пять префабов, три поля, раскрытие и разрушение.");
        }
    }
}
