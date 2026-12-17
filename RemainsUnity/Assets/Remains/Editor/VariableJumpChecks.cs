using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    public static class VariableJumpChecks
    {
        public static void CheckStaminaBatch()
        {
            WeaponCatalog.Load();ActorTypes.Load();Anatomy.Load();FootSupportCatalog.Load();
            var room=new RoomLayout {left=-30,right=30,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-30,y=-1,width=60,height=1}}};
            var actor=new ActorState {id="stamina",player=true,connected=true};
            var movement=new MovementController(room);
            const float dt=1f/60f;
            for(int i=0;i<60;i++) movement.Step(actor,Vector2.right,false,dt,sprint:true,inCombat:true);
            Require(actor.stamina is >.84f and <.89f,"Наземный бег не расходует выносливость по времени.");
            float before=actor.stamina;
            movement.Step(actor,Vector2.right,true,dt,inCombat:true);
            Require(Math.Abs(actor.stamina-(before-.10f+.06f*dt))<.0001f,"Прыжок в бою не списал разовую цену.");
            actor.stamina=.01f;
            PlayerStamina.Step(actor,true,false,true,1);
            Require(actor.stamina==0 && !PlayerStamina.CanRun(actor),"Исчерпание не заблокировало бег.");
            PlayerStamina.Step(actor,false,false,false,3);
            Require(!PlayerStamina.CanRun(actor),"Бег разблокировался до 20%.");
            PlayerStamina.Step(actor,false,false,false,1);
            var copied=actor.Copy();
            Require(PlayerStamina.CanRun(copied) && Math.Abs(copied.stamina-.24f)<.0001f,
                "Восстановление либо сохранение ресурса не соответствует формуле.");
            var progress=new CharacterProgression {perks={["stamina"]=1,["potion_speed"]=2,["trauma_tors"]=2}};
            var (cost,recovery)=ProgressionCatalog.Original.StaminaMultipliers(progress);
            Require(Math.Abs(cost-1.08f)<.0001f && recovery==.5f,"Не применены множители оригинала.");
            actor.staminaCombatLevel=actor.level;actor.staminaCombatUntil=10;
            Require(PlayerStamina.InCombat(actor,9.99) && !PlayerStamina.InCombat(actor,10),"Граница таймера боя неверна.");
            actor.level="hub";
            Require(!PlayerStamina.InCombat(actor,0),"Таймер боя перенёсся в другую локацию.");
            CheckDash(room,dt);
            CheckDashEvasion();
            ControlSettingsChecks.Run();
            Debug.Log("PlayerStamina PASS");
        }

        private static void CheckDashEvasion()
        {
            var actor=new ActorState {id="dash-target",player=true,connected=true,health=100,dashCooldown=1};
            AttackEvent Attack(string id,string weapon)=>new() {id=id,weapon=weapon,attacker="dash-attacker",level=actor.level};
            var damage=new DamageReceiver(new PrototypeDamageRule());
            var melee=Attack("dash-spear","spear");
            Require(damage.Apply(actor,melee,true) && actor.health==100,"Рывок не уклонился от ближнего оружия.");
            actor.dashCooldown=2f/3f;
            Require(!damage.Apply(actor,melee,true) && actor.health==100,"Принятый промах повторно нанёс урон.");
            Require(damage.Apply(actor,Attack("late-spear","spear"),true) && actor.health<100,
                "Ближний урон пропал после окончания окна уклонения.");
            actor.dashCooldown=1;
            float before=actor.health;
            Require(damage.Apply(actor,Attack("dash-bullet","pistol"),true) && actor.health<before,
                "Рывок ошибочно блокирует обычную пулю.");
        }

        private static void CheckDash(RoomLayout room,float dt)
        {
            ActorState Dash(bool combat,float stamina,bool sprint)
            {
                var actor=new ActorState {id="dash",player=true,connected=true,stamina=stamina};
                var movement=new MovementController(room);
                movement.Step(actor,Vector2.right,false,dt,sprint,inCombat:combat);
                movement.Step(actor,Vector2.zero,false,dt,sprint,inCombat:combat);
                movement.Step(actor,Vector2.right,false,dt,sprint,inCombat:combat);
                return actor;
            }
            var successful=Dash(true,1,true);
            Require(successful.vx>=13.19f && successful.y>0 &&
                Math.Abs(successful.stamina-.8f)<.0001f && successful.dashCooldown==1,
                "Быстрый повтор с бегом не запустил рывок или неверно списал запас сил.");
            var restored=successful.Copy();
            Require(restored.dashCooldown==1 && Math.Abs(restored.stamina-.8f)<.0001f,"Снимок потерял состояние рывка.");
            Require(Dash(false,1,true).stamina==1 && Dash(false,1,false).dashCooldown==0 &&
                Dash(true,.15f,true).dashCooldown==0,"Неверное условие запуска или расход вне боя.");
            var dedicated=new ActorState {id="dedicated-dash",player=true,connected=true,facing=-1};
            new MovementController(room).Step(dedicated,Vector2.zero,false,dt,dash:true,inCombat:true);
            Require(dedicated.vx<=-13.19f && Math.Abs(dedicated.stamina-.8f)<.0001f,
                "Отдельная команда рывка должна работать без бега в сторону взгляда.");
        }

        public static void CheckAirJumpProgression()
        {
            WeaponCatalog.Load();ActorTypes.Load();Anatomy.Load();FootSupportCatalog.Load();
            var room=new RoomLayout {left=-10,right=10,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-10,y=-1,width=20,height=1}}};
            const float dt=1f/60f;
            var actor=new ActorState {id="air-jump",player=true,connected=true,y=3,
                progression=new CharacterProgression {skills={["tele"]=20}}};
            var movement=new MovementController(room);
            movement.Step(actor,Vector2.zero,true,dt,false,true);
            Require(!actor.airJumpUsed && actor.vy<0,"Воздушный прыжок доступен без перка.");
            actor.progression.perks["levitation"]=1;
            room.levitationDisabled=true;
            movement.Step(actor,Vector2.right,true,dt,false,true);
            Require(!actor.airJumpUsed && actor.vy<0,"Запрет комнаты не действует.");
            room.levitationDisabled=false;
            actor.vx=0;
            movement.Step(actor,Vector2.right,true,dt,false,true);
            Require(actor.airJumpUsed && Mathf.Abs(actor.vy-6.6f)<.001f && actor.vx>3.3f,
                $"Воздушный прыжок не применил импульсы: used={actor.airJumpUsed}, vx={actor.vx}, vy={actor.vy}.");
            var restored=actor.Copy();
            restored.vy=-1;
            new MovementController(room).Step(restored,Vector2.zero,true,dt,false,true);
            Require(restored.airJumpUsed && restored.vy<-1,"Новый контроллер вернул потраченный прыжок.");
            restored.y=0;restored.vy=0;
            new MovementController(room).Step(restored,Vector2.zero,false,dt);
            Require(!restored.airJumpUsed,"Опора не восстановила воздушный прыжок.");
            room.templateOptionAt=(position,option)=>position.x<0f && option is "levitoff" or "portoff";
            actor.x=-1f;actor.y=3f;actor.vx=0f;actor.vy=-1f;actor.airJumpUsed=false;
            movement.Step(actor,Vector2.zero,true,dt,false,true);
            Require(!actor.airJumpUsed && actor.vy<-1f,"Запрет комнаты завода не остановил воздушный прыжок.");
            actor.x=1f;
            movement.Step(actor,Vector2.zero,true,dt,false,true);
            Require(actor.airJumpUsed && actor.vy>0f,"Запрет соседней комнаты завода лишил игрока прыжка.");

            var sightRoom=new RoomLayout {templateOptionAt=room.templateOptionAt,
                platforms=new[]{new RoomSurface {x=0f,y=0f,width=.25f,height=5f}}};
            var rule=new MassLimitedTelekinesisRule(TelekinesisSettings.Load());
            actor.progression.perks["telemaster"]=1;
            actor.Position=new Vector2(-1f,0f);
            var prop=new PropState {id="room-cover",x=1f,y=.5f};
            Require(rule.SightRejection(actor,prop,sightRoom)!=null,"Запрет комнаты завода разрешил захват через стену.");
            actor.Position=new Vector2(1f,0f);
            prop.x=-1f;
            Require(rule.SightRejection(actor,prop,sightRoom)==null,"Запрет соседней комнаты заблокировал мастера телекинеза.");
            Debug.Log("Проверка воздушного прыжка пройдена: перк, запрет комнаты, импульс, сохранение и приземление.");
        }
        public static void Run()
        {
            var room=new RoomLayout {left=-10,right=10,bottom=-1,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-10,y=-1,width=20,height=1}}};
            foreach(int rate in new[]{30,60,144})
            {
                float dt=1f/rate;float[] peaks=new float[2];
                for(int mode=0;mode<2;mode++)
                {
                    var actor=new ActorState();var movement=new MovementController(room);
                    for(int i=0;i<rate*3;i++)
                    {
                        movement.Step(actor,Vector2.zero,i==0,dt,false,mode==1);
                        peaks[mode]=Mathf.Max(peaks[mode],actor.y);
                        if(i>rate*2) Require(Mathf.Abs(actor.y)<.001f && actor.jumpSupportRemaining==0,"Удержание повторило прыжок после приземления");
                    }
                }
                Require(Mathf.Abs(peaks[0]-1.44f)<.02f && Mathf.Abs(peaks[1]-3.36f)<.02f,
                    $"Высота прыжка зависит от частоты: rate={rate}, short={peaks[0]}, long={peaks[1]}");
            }
            var source=new ActorState();var control=new MovementController(room);
            control.Step(source,Vector2.zero,true,.05f,false,true);
            var saved=source.Copy();var motionCopy=new ActorState();ActorPose.CopyMotion(source,motionCopy);
            Require(saved.jumpSupportRemaining==source.jumpSupportRemaining && motionCopy.jumpSupportRemaining==source.jumpSupportRemaining,"Копия потеряла остаток поддержки прыжка");
            control.Step(source,Vector2.zero,false,.05f,false,true);
            new MovementController(room).Step(saved,Vector2.zero,false,.05f,false,true);
            Require(source.Position==saved.Position && source.vy==saved.vy,"Продолжение сохранённого прыжка изменило траекторию");
            control.Step(source,Vector2.zero,false,.01f,false,false);float releasedVelocity=source.vy;
            control.Step(source,Vector2.zero,true,.01f,false,true);
            Require(source.jumpSupportRemaining==0 && source.vy<releasedVelocity,"Повторное нажатие в воздухе возобновило поддержку");
            room.platforms=new[]{room.platforms[0],new RoomSurface {x=-2,y=2,width=4,height=.2f}};
            source=new ActorState();control=new MovementController(room);
            for(int i=0;i<15;i++) control.Step(source,Vector2.zero,i==0,1f/60,false,true);
            Require(source.jumpSupportRemaining==0 && source.vy<=0,"Потолок не прекратил поддержку прыжка");
            Debug.Log("Прыжок: PASS — короткий/длинный, 30/60/144 Гц, отпускание, потолок, сохранение и отсутствие автоповтора.");
        }
        private static void Require(bool valid,string reason) {if(!valid) throw new InvalidOperationException(reason);}
    }
}
