using System;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ThunderFlightChecks
    {
        public static void Run(ActorState actor,RoomLayout room)
        {
            void Check(bool ok,string s)
            {
                if(!ok)throw new InvalidOperationException($"Тандерхед {actor.Position}: {s}");
            }
            var flight=(actor.creature??=new NpcCreatureState()).thunder=new ThunderFlight();
            flight.Step(actor,room,0);
            var sky=flight.Sky;
            var player=new ActorState{level=actor.level,player=true,connected=true,Position=sky.center-Vector2.right*15};
            Check(NpcActivity.Awake(new[]{player},actor) && flight.VisibleHull(actor).width<0,"Заход справа");
            var incoming=StateJson.Copy(actor);
            Check(!SavedActorPlacement.Repair(incoming,room,"подлёт") && incoming.Position==actor.Position,
                "Подлетающий корабль переставлен на пол");
            flight.Step(actor,room,5);
            Check(flight.phase==0 && flight.distance==3210 && flight.angle==90,"Подлёт");
            var rect=flight.VisibleHull(actor);
            Check(Mathf.Abs(rect.width-11.8f*flight.Scale)<.001f && Mathf.Abs(rect.height-11.6f*flight.Scale)<.001f,"Габариты "+rect);
            var far=rect.center+Vector2.right*150;
            Check(Anatomy.Contact(actor,rect.center,rect.center,0,out _)=="torso" &&
                Anatomy.Contact(actor,far,far,0,out _)==null &&
                Anatomy.Contact(actor,sky.center,far,0,out var t)=="torso" &&
                Mathf.Abs(Vector2.Lerp(sky.center,far,t).x-rect.xMin)<.001f,"Край корпуса");
            Check(Anatomy.BlastDistance(actor,rect.center)==0 &&
                float.IsPositiveInfinity(Anatomy.BlastDistance(actor,far)),"Взрыв из соседней комнаты");
            var loaded=StateJson.Copy(actor);
            var restored=ThunderFlight.Of(loaded);
            int exposed=0;
            float maximum=actor.factoryEnemy?.maxHealth??actor.health;
            Check(flight.pullTimer==650 && ThunderFlight.Pull(actor,player,maximum)==Vector2.zero,"Притяжение при подлёте");
            float hp=actor.health;
            actor.health=maximum/2;
            Check(ThunderFlight.Pull(actor,player,maximum)==Vector2.zero,"Ровно половина прочности");
            actor.health=maximum/5;
            Check(Mathf.Approximately(ThunderFlight.Pull(actor,player,maximum).magnitude,.1f*flight.Scale),"Слабое притяжение");
            actor.health=maximum/5-1;
            Check(Mathf.Approximately(ThunderFlight.Pull(actor,player,maximum).magnitude,.2f*flight.Scale),"Повреждённый корабль");
            actor.health=hp;
            for(int i=1;i<=1252;i++)
            {
                flight.Step(actor,room,1f/30);
                restored.Step(loaded,room,1f/60);restored.Step(loaded,room,1f/60);
                Check((loaded.Position-actor.Position).sqrMagnitude<.000001f,"Загрузка или частота шага "+i);
                Check(restored.pullTimer==flight.pullTimer,"Таймер после загрузки "+i);
                bool strong=i>=531 && i<=651 || i>=982 && i<=1102;
                var impulse=ThunderFlight.Pull(actor,player,maximum);
                Check(Mathf.Approximately(impulse.magnitude,strong?.6f*flight.Scale:0),"Период притяжения "+i);
                if(i==531)
                {
                    Check(Vector2.Dot(impulse,ThunderFlight.Center(actor)-player.Position)>0,"Направление к центру");
                    player.Position-=Vector2.up*70;
                    Check(ThunderFlight.Pull(actor,player,maximum)==Vector2.zero,"Захват на палубе");
                    player.Position+=Vector2.up*70;
                    Vector2 Step(float dt)=>Gameplay.CampaignFlight.Velocity(player,default,false,true,4,8,50,dt,impulse);
                    var full=Step(1f/30);
                    player.Velocity=Step(1f/60);
                    Check((full-Step(1f/60)).sqrMagnitude<.000001f && (full-impulse).magnitude<.0001f,"Импульс при 60 Гц");
                    player.Velocity=Vector2.zero;
                }
                if(i==181)Check(flight.phase==1 && flight.angle==180.5f,"Поворот");
                if(i==182)Check(flight.phase==2 && flight.remaining==30,"Остановка");
                if(i==213)Check(flight.phase==3 && flight.remaining==100,"Удержание позиции");
                if(i==313)Check(flight.phase==3 && flight.angle==180.5f,"Длительность остановки");
                var visible=flight.VisibleHull(actor);
                if(visible.width>0 && visible.height>0)
                {
                    Check(sky.Contains(visible.center),"Корпус вне неба");
                    exposed++;
                }
            }
            Check(exposed>1200 && flight.angle==92,"Полный круг "+exposed+" / "+flight.angle);
            loaded.health=0;loaded.down=true;
            var impact=loaded.Position;
            loaded.y-=2000;loaded.vy=-12;
            var wreck=StateJson.Copy(loaded);
            Check(SavedActorPlacement.Repair(loaded,room,"старое падение") &&
                (impact-loaded.Position).sqrMagnitude<.000001f && !SavedActorPlacement.Repair(loaded,room,"повтор"),
                "Потеря орбиты при загрузке");
            for(int i=0;i<120;i++)Remains.Gameplay.PassiveActorMotion.Step(wreck,room,1f/60,default);
            Check((impact-wreck.Position).sqrMagnitude<.000001f && wreck.vy==0 && wreck.vx==0 &&
                ThunderFlight.Pull(wreck,player,maximum)==Vector2.zero,"Падение подбитого корабля после загрузки");
            Debug.Log($"ThunderFlight PASS {sky}, видимый корпус {exposed}/1252, восстановление 30/60 Гц.");
        }
    }
}
