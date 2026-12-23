using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ZombieLeapChecks
    {
        public static void Run(CreatureCatalog catalog)
        {
            foreach(int power in new[]{1,9})
            {
                string id="zombie"+power;
                void Check(bool ok,string detail)
                {
                    if(!ok)throw new InvalidOperationException($"Прыжок {id}, {detail}.");
                }
                var room=new RoomLayout {id="leap",left=-40,right=40,bottom=-5,top=10,ladders=Array.Empty<RoomLadder>(),
                    platforms=new[]{new RoomSurface {x=-40,y=-1,width=80,height=1},new RoomSurface {x=4,y=0,width=.1f,height=4}}};
                RoomSurfaces.Prepare(room);
                var actor=catalog.Require(id).spawn.Create(new TrainingPlacement {id="foe",type=id,facing=1},room.id);
                actor.Position=Vector2.zero;
                var settings=ActorTypes.Get(id).raider;
                int anger=power==1?90:75;
                float speed=power==1?18:24;
                Check(settings.zombieSuper==power && settings.angerFrames==anger && settings.prepareFrames==30 && settings.superFrames==20,"настройка");
                var aim=new Vector2(9,1);
                var mind=new RaiderMind {state=RaiderState.Pursue,timer=500,alert=20,point=aim};
                var random=new System.Random(104);
                void Tick(Vector2 goal)
                {
                    ZombieBrain.Tick(mind,settings,actor,room,new RaiderSenses(true,goal,true,goal),false,random);
                    actor.creature??=new NpcCreatureState();
                    actor.creature.mode=ZombieLeap.Record(mind,actor);
                }
                for(int i=0;i<anger;i++)Tick(aim);
                Check(mind.state==RaiderState.Pursue,"ранняя подготовка");
                Tick(aim);
                Check(actor.creature.mode==ZombieLeap.Ready,"нет подготовки");
                for(int i=0;i<30;i++)
                {
                    Tick(-aim);
                    Check(actor.creature.mode==ZombieLeap.Ready && actor.Velocity==Vector2.zero,"ранний старт");
                }
                Tick(-aim);
                Check(actor.creature.mode==ZombieLeap.Flying && (actor.Velocity-speed*aim.normalized).magnitude<.001f,"направление после ухода цели");
                Check(mind.timer==(power==1?15:11),"длительность "+mind.timer);
                ZombieLeap.Move(actor,room,1f/30);
                actor=StateJson.Copy(actor);
                mind=new RaiderMind();
                ZombieLeap.Resume(mind,actor.creature);
                Check(mind.leapPoint==aim && mind.state==RaiderState.Super,"загрузка полёта");
                int remaining=mind.timer;
                for(int i=0;i<remaining;i++)
                {
                    Tick(aim);
                    bool moving=ZombieLeap.Move(actor,room,1f/30);
                    Check(moving==(i+1<remaining),"таймер полёта "+i);
                }
                Check(actor.x<4 && actor.x>2 && actor.vx==0 && actor.y>0,"преграда или гравитация");
                actor.Position=Vector2.zero;actor.Velocity=Vector2.zero;
                mind.leapPoint=Vector2.left*30;
                ZombieLeap.Launch(mind,settings,actor,true);
                Check(mind.timer==20 && actor.vx<0,"предел полёта");
                actor.Velocity=Vector2.zero;
                ZombieLeap.Launch(mind,settings,actor,false);
                Check(mind.timer==0 && actor.Velocity==Vector2.zero,"старт без опоры");
                var high=ZombieLeap.Lock(actor,room,new Vector2(4.2f,4.2f));
                Check(high.HasValue && Mathf.Abs(high.Value.x-4)>0.5f,"выбор просвета у стены");
                foreach(int hz in new[]{30,60})
                {
                    var jumper=StateJson.Copy(actor);
                    jumper.creature=new NpcCreatureState {mode=ZombieLeap.Ready,directionX=-9,directionY=1,timer=0};
                    var runner=new NpcRaiderController(MovementSettings.Load(),new System.Random(104));
                    var player=new ActorState {id="visitor",actorType="pony",player=true,connected=true,level=room.id,
                        health=100,Position=Vector2.right*9};
                    for(int i=0;i<hz/5;i++)
                        runner.Step(jumper,ActorTypes.Get(id),player,true,room,1f/hz);
                    Check(jumper.x< -2 && jumper.y>0 && jumper.pose=="jump" && jumper.creature.mode==ZombieLeap.Flying,
                        $"контроллер {hz} Гц, {jumper.Position}, {jumper.pose}");
                }
                Debug.Log($"ZombieLeap PASS {id}, скорость {speed}, захват точки, стена, загрузка, предел 20 кадров.");
            }
        }
    }
}
