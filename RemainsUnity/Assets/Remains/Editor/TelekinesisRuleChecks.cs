using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    public static class TelekinesisRuleChecks
    {
        public static void CheckFlightThrowBatch()
        {
            WeaponCatalog.Load();
            ActorTypes.Load();
            Anatomy.Load();
            var rule=new MassLimitedTelekinesisRule(TelekinesisSettings.Load());
            foreach(string item in new[]{LightTestItems.Ball,LightTestItems.Stick})
            {
                var actor=new ActorState {id="holder",player=true,connected=true,owner="one",level="room",mana=100,
                    progression=new CharacterProgression {skills={["tele"]=20}}};
                var flight=new GrenadeState {id="held",level=actor.level,weapon=item,remaining=12,x=2,attacker="other"};
                GrenadeRules.Hold(flight,actor);
                flight.sequence=4;
                flight.Velocity=Vector2.right;
                int generation=flight.generation;
                bool Throw()=>GrenadeRules.TryPowerThrow(flight,actor,generation,rule);
                Require(!Throw() && actor.mana==100 && flight.holder==actor.id,"Бросок без перка.");
                actor.progression.perks["telethrow"]=1;
                var profile=ProgressionCatalog.Original.TelekineticThrow(actor.progression);
                float cost=GrenadeRules.TelekinesisBody(flight).mass*profile.manaPerKg;
                Require(cost>0 && cost<100 && profile.impulseSpeed>0,"Неверный профиль броска.");
                flight.owner="two";
                Require(!Throw() && actor.mana==100,"Принят чужой бросок.");
                flight.owner=actor.owner;
                Require(!GrenadeRules.TryPowerThrow(flight,actor,generation-1,rule) && actor.mana==100,"Принят старый захват.");
                actor.mana=item==LightTestItems.Ball?cost*.5f:100;
                float spent=Mathf.Min(actor.mana,cost),before=actor.mana;
                Require(Throw() && flight.holder==null && flight.generation==generation+1 && flight.sequence==0 &&
                    flight.owner==actor.owner && flight.attacker=="other" && flight.remaining==12 &&
                    Mathf.Approximately((flight.Velocity-Vector2.right).magnitude,profile.impulseSpeed*spent/cost) &&
                    Mathf.Approximately(actor.mana,before-spent) && actor.telekineticThrowManaSpent==spent,
                    $"Неверное состояние после броска {item}.");
                Require(!Throw() && actor.telekineticThrowManaSpent==spent,"Повторное списание.");
            }
            Debug.Log("FlightThrow PASS");
        }

        public static void CheckBodyThrowBatch()
        {
            WeaponCatalog.Load();
            ActorTypes.Load();
            Anatomy.Load();
            CheckThrowProgression();
            var rule=new MassLimitedTelekinesisRule(TelekinesisSettings.Load());
            var holder=new ActorState {id="holder",player=true,connected=true,owner="one",
                progression=new CharacterProgression {skills={["tele"]=20},perks={["telethrow"]=1}}};
            var body=new ActorState {id="body",actorType="rat",owner="two",x=2f,vx=1f,attackBusy=true};
            ActorHoldRules.Begin(holder,body,"hold");
            Require(!ActorHoldRules.TryPowerThrow(holder,body,"hold",rule,10),"Бросок до завершения атаки.");
            body.attackBusy=false;
            body.hold.pendingAttack=false;
            Require(!ActorHoldRules.TryPowerThrow(holder,body,"old",rule,10),"Принят устаревший токен.");
            holder.progression.perks["trauma_mana"]=4;
            Require(!ActorHoldRules.TryPowerThrow(holder,body,"hold",rule,10) && holder.mana==100 && body.hold!=null,
                "Заблокированная магия изменила захват или ману.");
            holder.progression.perks.Remove("trauma_mana");
            var stale=body.Copy();
            var profile=ProgressionCatalog.Original.TelekineticThrow(holder.progression);
            float cost=new TelekinesisTarget(body).Mass*profile.manaPerKg;
            holder.mana=cost*.5f;
            Require(cost>0 && ActorHoldRules.TryPowerThrow(holder,body,"hold",rule,10),"Не принят бросок живой цели.");
            Require(body.hold==null && body.vx>1 && Mathf.Approximately((body.Velocity-stale.Velocity).magnitude,profile.impulseSpeed*.5f)
                && holder.mana==0 && Mathf.Approximately((float)holder.telekineticThrowManaSpent,cost*.5f),
                "Не совпали импульс или расход маны.");
            holder.mana=100;
            Require(!ActorHoldRules.TryPowerThrow(holder,body,"hold",rule,10) && holder.mana==100,"Повторный расход маны.");
            var received=body.Copy();
            stale.motionSequence=99;
            ActorHoldRules.PreserveNewerTarget(stale,received);
            ActorMotionReplication.PreserveNewerMotion(stale,received);
            Require(received.throwEpoch!=0 && received.Velocity==body.Velocity && stale.hold==null,
                "Поза владельца до броска погасила импульс.");
            stale.Velocity=Vector2.zero;
            ActorHoldRules.PreserveNewerTarget(stale,body);
            Require(stale.Velocity==Vector2.zero,"Повторный снимок вернул отработанный импульс.");
            CheckThrownContacts(received);
            Debug.Log("BodyThrow PASS");
        }

        private static void CheckThrownContacts(ActorState thrown)
        {
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            Require(thrown.throwImpact is {damage:2.5f,until:11.5},"Не перенесены damwall крысы или срок контакта.");
            var room=new RoomLayout {left=-10,right=10,bottom=0,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=3,y=0,width=1,height=10},
                    new RoomSurface {x=-10,y=9,width=20,height=1},new RoomSurface {x=-10,y=0,width=20,height=1}}};
            var body=thrown.Copy();
            body.Position=new Vector2(3-Anatomy.Movement(body).width*.5f-.01f,4);
            new Remains.Gameplay.MovementController(room).Step(body,Vector2.zero,false,1f/60);
            Require(body.vx==0 && body.throwImpact.speed>7.2f,"Контакт со стеной потерял скорость до остановки.");
            float hp=body.health;
            Require(ThrownBodyImpact.Resolve(body,10.1,receiver) && body.health<hp &&
                !ThrownBodyImpact.Resolve(body,10.2,receiver),"Урон стены пропущен или повторён.");
            var ceiling=thrown.Copy();
            ceiling.Position=new Vector2(0,9-Anatomy.Movement(ceiling).height-.01f);
            ceiling.Velocity=new Vector2(6,8);
            FlyerMotion.Step(ceiling,room,ceiling.Velocity,0f,1f/60);
            Require(Mathf.Approximately(ceiling.throwImpact.speed,10f) && ceiling.vy==0,
                "При контакте с потолком нужна полная скорость.");
            Require(!ThrownBodyImpact.Resolve(ceiling,11.5,receiver),"Урон после истечения окна.");
            var weak=thrown.Copy();
            weak.throwImpact.Observe(new Vector2(7.2f,20),true,false);
            Require(!ThrownBodyImpact.Resolve(weak,10.1,receiver),"Касательный удар превысил порог.");
            weak.Position=new Vector2(0,1.01f);
            weak.Velocity=new Vector2(0,-12);
            FlyerMotion.Step(weak,room,weak.Velocity,0f,1f/60);
            Require(ThrownBodyImpact.Resolve(weak,10.3,receiver),"Слабое касание закрыло окно удара о пол.");
            Require(ThrownBodyImpact.Start(new ActorState {player=true},"pony",10)==null,
                "У персонажа без damwall возник урон от броска.");
        }

        public static void CheckThrowProgression()
        {
            var catalog=ProgressionCatalog.Original;
            var progress=new CharacterProgression {perks={["telethrow"]=1}};
            var normal=catalog.TelekineticThrow(progress);
            var full=TelekineticThrowRules.Resolve(20f,100f,normal.impulseSpeed,normal.manaPerKg);
            var partial=TelekineticThrowRules.Resolve(20f,full.manaSpent*.25f,normal.impulseSpeed,normal.manaPerKg);
            Require(Mathf.Approximately(full.speed,15f) && Mathf.Approximately(partial.speed,full.speed*.25f) &&
                Mathf.Approximately(partial.manaSpent,full.manaSpent*.25f),"Недостаток маны должен пропорционально ослаблять импульс.");
            progress.perks["trauma_head"]=3;
            var trauma=catalog.TelekineticThrow(progress);
            Require(trauma.impulseSpeed==normal.impulseSpeed && Mathf.Approximately(trauma.manaPerKg,normal.manaPerKg*2f),
                "Травма головы должна удваивать цену без изменения полного импульса.");
            progress.perks["trauma_mana"]=3;
            Require(catalog.TelekineticThrow(progress).impulseSpeed==normal.impulseSpeed,
                "Третий ранг травмы маны не должен блокировать силовой бросок.");
            progress.perks["trauma_mana"]=4;
            Require(catalog.TelekineticThrow(progress)==default,
                "Четвёртый ранг травмы маны должен исключать импульс и расход маны.");
            Debug.Log("Проверка силового броска пройдена: импульс, нехватка маны и травма.");
        }

        public static void Run()
        {
            CheckThrowProgression();
            var settings=TelekinesisSettings.Load();var rule=new MassLimitedTelekinesisRule(settings);
            var actor=new ActorState();var prop=new PropState {id="mass-check",mass=30,x=12,y=0};
            Require(rule.Rejection(actor,prop,false)==null,"Граница 30 кг / 12 м должна разрешать захват");
            prop.mass=30.01f;Require(rule.Rejection(actor,prop,false)?.Contains("тяжело")==true,"Масса выше предела должна объяснять отказ");
            prop.mass=25;prop.x=12.01f;
            Require(rule.Rejection(actor,prop,false)!=null && rule.Rejection(actor,prop,true)==null,"Удержание должно иметь запас дальности");
            prop.x=13.15f;Require(rule.Rejection(actor,prop,true)!=null,"Выход за дальность удержания отпускает предмет");
            prop.x=0;prop.movable=false;Require(rule.Rejection(actor,prop,false)?.Contains("закреплён")==true,"Закреплённый контейнер не переносится");
            prop.movable=true;actor.mana=0;Require(rule.Rejection(actor,prop,true)!=null,"Исчерпание маны прекращает удержание");
            foreach(float mass in new[]{1f,25f})
            {
                prop.mass=mass;actor.mana=19.99f;
                Require(rule.Rejection(actor,prop,false)?.Contains("20")==true,"Новый захват ниже порога разрешён");
                Require(rule.Rejection(actor,prop,true)==null,"Порог нового захвата оборвал уже начатое удержание");
                actor.mana=20;Require(rule.Rejection(actor,prop,false)==null,"На границе запаса маны захват запрещён");
            }
            settings.minimumGrabMana=0;actor.mana=1;
            Require(rule.Rejection(actor,prop,false)==null,"Явное отключение порога не действует");
            settings.minimumGrabMana=float.NaN;bool invalidMana=false;
            try {settings.Validate();} catch(InvalidOperationException) {invalidMana=true;}
            Require(invalidMana,"Неконечный порог маны принят");settings.minimumGrabMana=20;
            actor.mana=100;actor.down=true;Require(rule.Rejection(actor,prop,true)!=null,"Потеря сознания прекращает удержание");actor.down=false;
            prop.mass=5;Require(rule.ManaPerSecond(actor,prop)==0,"До 5 кг включительно удержание бесплатно");
            prop.mass=25;Require(Mathf.Abs(rule.ManaPerSecond(actor,prop)-2.1213203f)<.0001f,"Расход 25 кг должен быть 2,12132 единицы шкалы 0–100 в секунду");
            foreach(int fps in new[]{30,60,144})
            {
                float mana=100;
                for(int i=0;i<fps*2;i++) mana=Mathf.Max(0,mana-rule.ManaPerSecond(actor,prop)/fps);
                Require(Mathf.Abs(mana-95.75736f)<.002f,"Расход маны не должен зависеть от частоты кадров");
            }
            Require(Mathf.Abs(Vector2.Distance(rule.Target(actor,new Vector2(30,40)),actor.Position)-12)<.0001f,"Цель ограничена радиусом");
            var room=new RoomLayout {platforms=new[]{new RoomSurface {x=1,y=0,width=.25f,height=3}}};
            actor.Position=Vector2.zero;prop.Position=new Vector2(2,.6f);prop.mass=25;
            Require(rule.SightRejection(actor,prop,room)!=null,"Захват сквозь стену разрешён");
            room.platforms[0].shotsPassThrough=true;
            Require(rule.SightRejection(actor,prop,room)==null,"Проходимый для линии участок закрывает видимость");
            room.platforms=Array.Empty<RoomSurface>();
            var container=new ContainerState {x=2,y=0};
            Require(container.Center==prop.Center,"Разная точка привязки меняет центр одинакового ящика");
            Require(rule.SightRejection(actor,container,room)==null,"Свободный доступ к контейнеру отклонён");
            bool rejected=false;settings.freeMass=31;
            try {settings.Validate();} catch(InvalidOperationException) {rejected=true;}
            Require(rejected,"Некорректный профиль не должен загружаться");
            Debug.Log("Правила телекинеза: PASS — массы, радиусы, отпускание, бесплатный порог и независимый от частоты кадров расход.");
        }
        private static void Require(bool valid,string message)
        {if(!valid) throw new InvalidOperationException("Правила телекинеза: "+message);}
    }
}
