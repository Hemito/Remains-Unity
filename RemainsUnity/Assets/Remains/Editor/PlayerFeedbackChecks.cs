using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class PlayerFeedbackChecks
    {
        public static void RunBatch()
        {
            try
            {
                Anatomy.Load();FootSupportCatalog.Load();WeaponCatalog.Load();ActorTypes.Load();PropCatalog.Load();
                CheckAudio();
                CheckFlight();
                HorizontalMotionChecks.Run();
                var settings=MovementSettings.Load();
                foreach(int hz in new[]{30,60,144})
                {
                    Measure(settings,hz,null,false,false,4.2f,"walk");
                    Measure(settings,hz,null,true,false,8.4f,"run");
                    foreach(int grade in new[]{0,1})
                    {
                        string id=OriginalWeaponIds.Runtime("mlau",grade);
                        Measure(settings,hz,id,false,false,4.2f,"walk");
                        Measure(settings,hz,id,true,false,5.04f,"walk");
                        Measure(settings,hz,id,true,true,8.4f,"run");
                    }
                }
                RemoteActorMotionChecks.Run();
                Debug.Log("PlayerFeedbackChecks PASS");
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        private static void Measure(MovementSettings settings,int hz,string weapon,bool sprint,bool perk,float expected,string pose)
        {
            var room=new RoomLayout {id="factory:0",left=-40,right=40,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-40,y=-1,width=80,height=1}}};
            var actor=new ActorState {id="gait",owner="local",player=true,connected=true,weapon=weapon,progression=new CharacterProgression()};
            if(perk) actor.progression.perks["bigsize"]=1;
            var movement=new MovementController(room,settings);
            float dt=1f/hz;
            void Second()
            {
                for(int i=0;i<hz;i++)
                {
                    movement.Step(actor,Vector2.right,false,dt,sprint,lookAtX:35);
                    PlayerGait.Advance(actor,dt,settings);
                }
            }
            Second();
            float start=actor.x,phase=actor.poseTime;
            Second();
            // The run clip has two intro frames and seven repeated hoof cycles with varying mane and tail.
            var rhythm=JsonUtility.FromJson<MovementAudio.Settings>(GameAssets.Load<TextAsset>("Presentation/movement-audio").text)
                .rhythms.Single(r=>r.pose==pose);
            var clip=PonyAnimationData.Library.clips.Single(c=>c.id==pose);
            int period=Mathf.RoundToInt(rhythm.period*clip.fps);
            if((clip.frames.Length-clip.loopStartFrame)%period!=0) throw new InvalidOperationException("Ритм не делит цикл "+pose);
            float distance=actor.x-start,cycles=(actor.poseTime-phase)/rhythm.period;
            string result=$"Шаг {hz} Гц, предмет={weapon}, бег={sprint}, перк={perk}, поза={actor.pose}, путь={distance:F4}, циклов={cycles:F4}, м/цикл={distance/cycles:F4}";
            if(actor.pose!=pose || Mathf.Abs(distance-expected)>.002f || !(Mathf.Abs(distance/cycles-2.24f)<.002f))
                throw new InvalidOperationException(result);
            Debug.Log(result);
        }

        private static void CheckFlight()
        {
            ShotArtwork.Prepare();
            foreach(int grade in new[]{0,1})
            {
                string id=OriginalWeaponIds.Runtime("mlau",grade);
                if(!ShotArtwork.TryGet(id,out var art) || !art.animatedFlight || art.impact.Length!=22)
                    throw new InvalidOperationException("Не найдена анимация полёта "+id);
                CheckFlightTiming(id);
                for(int i=0;i<=23;i++)
                {
                    var frame=art.FlightFrame((i+.1f)/30);
                    if(frame!=(i%23==0?art.trace:art.impact[i-1]) || Mathf.Abs(frame.bounds.size.x-2.48f)>.001f ||
                        Vector2.Distance(frame.pivot,new Vector2(78.1f,13.45f))>.01f)
                        throw new InvalidOperationException($"Кадр полёта {id} #{i}, габариты={frame.bounds}, опора={frame.pivot}");
                }
            }
            Debug.Log("Анимация полёта PASS");
        }

        private static void CheckFlightTiming(string id)
        {
            var profile=WeaponCatalog.Get(id);
            foreach(int hz in new[]{30,60,144})
            {
                var state=new ProjectileState{
                    launch=new AttackEvent{id="timing",level="factory:0",attacker="player",weapon=id,endX=profile.range},
                    flightSpeed=profile.projectileSpeed};
                var path=state.Path();
                for(int i=0;i<hz;i++)
                {
                    if(i==hz/2){state.traveled=path.Traveled;path=state.Path();}
                    path.Advance(1f/hz,(_,_)=>null);
                }
                // 30 updates with a one-pixel increment per tick, 50 px per metre.
                float expected=profile.projectileSpeed+465f/50;
                if(Mathf.Abs(path.Traveled-expected)>.0001f || Mathf.Abs(path.Elapsed-1)>.0001f)
                    throw new InvalidOperationException($"Время полёта {id} при {hz} Гц, путь={path.Traveled}, ожидалось={expected}, время={path.Elapsed}");
                var step=path.Advance(.1f,(_,_)=>.5f);
                if(!step.contact || Mathf.Abs(path.Elapsed-1-step.duration)>.0001f || step.duration<=.05f || step.duration>=.1f)
                    throw new InvalidOperationException($"Момент контакта {id} при {hz} Гц, время={path.Elapsed}, шаг={step.duration}");
            }
        }

        private static void CheckAudio()
        {
            var manifest=FactoryOfficeOpeningsAuthoring.ReadResources();
            FactoryOfficeOpeningsChecks.RunPure(Path.GetFullPath(Path.Combine(Application.dataPath,"../../Tools/Research/OfficeOpeningsResources")));
            FactoryOfficeOpeningsAuthoring.CheckAssets();
            foreach(string id in new[]{"break_metal","break_wood","break_glass"})
            {
                string path=FactoryOfficeOpeningsAuthoring.SoundAssetPath(manifest,id);
                var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                var importer=(AudioImporter)AssetImporter.GetAtPath(path);
                if(importer.defaultSampleSettings.compressionFormat!=AudioCompressionFormat.PCM ||
                    (importer.ContainsSampleSettingsOverride("Standalone") && importer.GetOverrideSampleSettings("Standalone").compressionFormat!=AudioCompressionFormat.PCM))
                    throw new InvalidOperationException($"Повторное сжатие звука разрушения {id} в {path}, нужен PCM.");
                if(clip==null || clip.samples<=0 || (id=="break_metal" && (clip.samples!=37893 || clip.channels!=1 || clip.frequency!=22050)))
                    throw new InvalidOperationException($"Неверный импорт {path}, отсчётов={clip?.samples}, частота={clip?.frequency}");
                Debug.Log($"Разрушение {id} PASS, отсчётов={clip.samples}, частота={clip.frequency}, длительность={clip.length:F4}");
            }
        }
    }
}
