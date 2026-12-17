using System;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class PropImpactPlausibilityChecks
    {
        public static void Run()
        {
            int loads=0;var room=new RoomLayout {left=-20,right=20,bottom=-5,top=100};
            var check=new PropImpactPlausibility(12,14,_=>{loads++;return room;});
            var prop=new PropState {id="admission-box",level="l",mass=50,width=1,height=1,x=0,y=4,vx=6};
            var sample=new PropImpactSample {id="sample",level="l",x=.2f,y=4,vx=6,vy=0};
            string clean=StateJson.ToJson(prop);
            Require(check.Sample(prop,sample,out _),"Допустимый движущийся источник отклонён");
            sample.vx=1e6f;Require(!check.Sample(prop,sample,out var reason)&&!string.IsNullOrEmpty(reason),"Миллион м/с принят");
            sample.vx=6;sample.x=15;Require(!check.Sample(prop,sample,out _),"Телепорт образца относительно канонической позы принят");
            sample.x=100;Require(!check.Sample(prop,sample,out _),"Образец за границами уровня принят");
            sample.x=0;sample.vx=80;Require(!check.Sample(prop,sample,out _),"Мгновенный разгон от последней позы принят");
            prop.vx=80;Require(check.Sample(prop,sample,out _),"Принятый быстрый выпуск телекинеза отклонён");
            sample.vx=0;sample.vy=-Mathf.Sqrt(2*WorldPhysics.Gravity*100);prop.vx=0;prop.vy=sample.vy;
            Require(check.Sample(prop,sample,out _),"Допустимое падение полного уровня отклонено");
            prop.vx=6;prop.vy=0;sample.vx=6;sample.vy=0;
            Require(StateJson.ToJson(prop)==clean,"Проверка admission изменила физическое тело");
            var target=new ActorState {id="victim",level="l",vx=2,vy=-1};
            Require(check.Target(target,new Vector2(2.2f,-1),1,out var canonical,out _)&&canonical==target.Velocity,
                "Импульс использует сообщение вместо канонической скорости жертвы");
            Require(!check.Target(target,new Vector2(1e6f,0),1,out _,out _),"Поддельная скорость жертвы принята");
            Require(!check.Target(target,new Vector2(100,0),1,out _,out _),"Скорость жертвы не сверена с принятой позой");
            Require(!check.Target(target,new Vector2(float.NaN,0),1,out _,out _),"NaN жертвы принят");
            Require(loads==1,"Admission повторно загружает геометрию на каждый образец");
            var withThrow=new PropImpactPlausibility(12,14,_=>room,maximumThrowImpulse:12f);
            float aidedSpeed=TelekinesisFollow.ResponseRate*(12+14)+Mathf.Sqrt(2*WorldPhysics.Gravity*105)+6f;
            sample.vx=aidedSpeed;
            Require(!withThrow.Sample(prop,sample,out _),"Лимит броска не заменяет доверенную позу.");
            prop.vx=aidedSpeed;
            Require(!check.Sample(prop,sample,out _) && withThrow.Sample(prop,sample,out _),
                "Канонический силовой бросок должен проходить расширенный физический предел.");
            HistoricalStop();
            Debug.Log("Правдоподобие Box: PASS — предел из физики/TK, принятая поза, target velocity, NaN/teleport/миллион м/с без мутаций; кеш уровня.");
        }
        private static void HistoricalStop()
        {
            var room=new RoomLayout {left=-20,right=20,bottom=-5,top=100,platforms=Array.Empty<RoomSurface>()};
            var check=new PropImpactPlausibility(12,14,_=>room);
            var prop=new PropState {id="stopped-box",definition="woodbox",owner="thrower",level="l",generation=3,
                mass=50,width=.5f,height=.5f,x=0,y=4,vx=90};
            const string world="history-world";
            check.ObserveCanonical(world,prop,10); // Trusted launch/pose, recorded before physics replaces its velocity.
            var early=new PropImpactSample {world=world,prop=prop.id,owner=prop.owner,level=prop.level,generation=prop.generation,
                sequence=1,x=1,y=4,vx=90,path=new PropImpactPath {startX=0,startY=4,cornerY=4,seconds=1f/90}};
            prop.x=2;prop.vx=0;prop.sequence++;
            check.ObserveCanonical(world,prop,10.05); // A newer canonical wall-stop arrived before the batch.
            Require(!check.Sample(prop,early,out _),"Проверочный ранний шаг должен не соответствовать одной остановленной позе");
            Require(check.Sample(prop,early,10.06,out _),"Доверенный недавний импульс потерян после торможения Box");
            var wallRoom=new RoomLayout {left=-20,right=20,bottom=-5,top=100,
                platforms=new[]{new RoomSurface {x=1.8f,y=0,width=.2f,height=8}}};
            var wallCheck=new PropImpactPlausibility(12,14,_=>wallRoom);var wallBox=StateJson.Copy(prop);
            wallBox.x=0;wallBox.y=4;wallBox.vx=90;wallBox.vy=0;wallCheck.ObserveCanonical(world,wallBox,10);
            PropMotion.Step(wallBox,wallRoom,1f/30,null);
            Require(wallBox.x<1.8f && wallBox.vx<80,"Проверочное физическое движение не затормозилось о стену");
            wallCheck.ObserveCanonical(world,wallBox,10.04);
            Require(!wallCheck.Sample(wallBox,early,out _) && wallCheck.Sample(wallBox,early,10.05,out _),
                "Ранний шаг перед настоящим wall clip не принят по доверенному импульсу");
            var changed=StateJson.Copy(early);changed.owner="other-owner";
            Require(!check.Sample(prop,changed,10.06,out _),"История другого владельца разрешила урон");
            changed=StateJson.Copy(early);changed.generation++;
            Require(!check.Sample(prop,changed,10.06,out _),"История другого поколения разрешила урон");
            changed=StateJson.Copy(early);changed.world="another-world";
            Require(!check.Sample(prop,changed,10.06,out _),"История другого мира разрешила урон");
            changed=StateJson.Copy(early);changed.at=10.4;
            Require(!check.Sample(prop,changed,10.4,out _),"Клиентское время воскресило истёкший доверенный импульс");
            changed=StateJson.Copy(early);changed.vx=1e6f;
            Require(!check.Sample(prop,changed,10.06,out _),"История отменила физический потолок скорости");
            // A high historical speed cannot be borrowed from a remote part of the level.
            check.ResetWorld("far-world");prop.x=-15;prop.vx=90;check.ObserveCanonical("far-world",prop,20);
            prop.x=15;prop.vx=0;check.ObserveCanonical("far-world",prop,20.02);
            changed=StateJson.Copy(early);changed.world="far-world";changed.x=15;changed.path.startX=14;
            Require(!check.Sample(prop,changed,20.03,out _),"Историческая скорость принята без близости к той же исторической позе");
            // Owner/generation changes invalidate the source history, even with a reused stable ID.
            prop.x=2;prop.owner="new-owner";prop.generation++;check.ObserveCanonical("far-world",prop,20.04);
            changed=StateJson.Copy(early);changed.world="far-world";changed.owner=prop.owner;changed.generation=prop.generation;
            Require(!check.Sample(prop,changed,20.05,out _),"Новая эпоха тела унаследовала старый импульс");
            check.ResetWorld("replacement-world");changed.world="replacement-world";
            Require(!check.Sample(prop,changed,20.05,out _),"Смена мира сохранила старую историю Box");
            Debug.Log("История Box: PASS — торможение перед пачкой, ограниченное серверное окно, близость одной доверенной позы, owner/generation/world и физический потолок.");
        }
        private static void Require(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
    }
}
