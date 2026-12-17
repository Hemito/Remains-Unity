using System;
using System.IO;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Editor
{
    public static class MovementChecks
    {
        public static void Run()
        {
            Remains.Content.WeaponCatalog.Load();
            PlatformDropChecks.Run();
            LadderHoldChecks.Run();
            LadderEntryPoseChecks.Run();
            HorizontalMotionChecks.Run();
            VariableJumpChecks.Run();
            CheckSolidGeometry();
            CheckSmallGaps();
            CheckEdgeJump();
            SavedPlacementChecks.Run();
            var factory=RoomLayout.Load();var movement=new MovementController(factory);
            var actor=new ActorState {x=0,y=0};movement.Step(actor,Vector2.zero,true,.05f);
            Require(actor.y>0 && actor.vy>0,"Прыжок от пола");
            actor=new ActorState();movement.Step(actor,Vector2.right,false,.02f);
            Require(actor.vx>0 && actor.vx<4.2f,"Ходьба должна начинаться с разгона");
            for(int i=0;i<10;i++) movement.Step(actor,Vector2.right,false,.02f);
            Require(actor.pose=="walk" && Mathf.Abs(actor.vx-4.2f)<.001f,"Базовая ходьба по данным оригинала");
            for(int i=0;i<10;i++) movement.Step(actor,Vector2.right,false,.02f,true);
            Require(actor.pose=="run" && Mathf.Abs(actor.vx-8.4f)<.001f,"Базовый бег вдвое быстрее ходьбы");
            actor.x=3;actor.y=4;actor.vx=0;actor.vy=-10;movement.Step(actor,Vector2.zero,false,.1f);
            Require(Mathf.Abs(actor.y-3.25f)<.001f && actor.pose=="idle","Приземление на верхнюю платформу");

            foreach(float dt in new[]{1f/60,.1f,.33f,.9f})
            {
                actor=new ActorState {id="ladder-check",x=4};
                for(int i=0;i<300;i++) movement.Step(actor,Vector2.up,false,dt);
                Require(Mathf.Abs(actor.y-3.25f)<.001f,"Верхний предел лестницы");
                for(int i=0;i<300;i++)
                {
                    movement.Step(actor,Vector2.down,false,dt);
                    Require(actor.y>=0,"Спуск не проходит сквозь нижний пол");
                }
                Require(actor.y==0 && actor.vy==0 && RoomSupport.IsSupported(factory,actor.Position),"Нижний предел лестницы устойчив");
            }

            var hub=RoomLayout.Load("hub");var hubMovement=new MovementController(hub);
            Require(hub.artwork.Length>0 && hub.ladders.Length==5 && hub.right==76,"Геометрия хаба и оригинального стрельбища");
            actor=new ActorState {id="hub-ladder",level="hub",x=14.48f,y=4};
            for(int i=0;i<300;i++) hubMovement.Step(actor,Vector2.up,false,1f/60);
            Require(Mathf.Abs(actor.x-14.98f)<.001f && Mathf.Abs(actor.y-13.6f)<.001f,
                "Линия подъёма проходит рядом с бетоном без проникновения в потолок");
            for(int i=0;i<300;i++) hubMovement.Step(actor,Vector2.down,false,1f/60);
            Require(Mathf.Abs(actor.y-.8f)<.001f,"Спуск по линии хаба завершается на нижнем полу");
            for(int slot=0;slot<4;slot++)
            {
                actor=new ActorState {id="hub-spawn-"+slot};CharacterPlacement.SpawnInHub(actor,slot);
                float initialY=actor.y;
                Require(actor.level=="hub" && RoomSupport.IsSupported(hub,actor.Position),"Точка появления на опоре хаба");
                for(int i=0;i<1200;i++) hubMovement.Step(actor,Vector2.zero,false,1f/60);
                Require(Mathf.Abs(actor.y-initialY)<.001f && actor.pose=="idle","Стояние в хабе без проваливания");
                for(int i=0;i<1200;i++) hubMovement.Step(actor,Vector2.right,false,1f/60);
                Require(RoomSupport.TryLowestFloor(hub,actor.x,out float floor) && actor.y>=floor,"Движение по хабу остаётся над нижним полом");
            }
            actor=new ActorState {id="old-hub",level="hub",x=-1.04f,y=0,health=1};
            Require(ActorPositionRecovery.Repair(actor,hub,"регрессия старого хаба") && actor.health==1 &&
                Math.Abs(actor.x-hub.spawnX)<.001f && Math.Abs(actor.y-hub.spawnY)<.001f,"Восстановление старой точки появления");

            actor=new ActorState {id="fallen-body",x=3.650094f,y=-5116.46f,vy=-452.2f,health=16,down=true};
            actor.inventory.Add(SharedInventory.Create("heal",7));actor.injuries.Add(new InjuryState{id="fracture"});
            var world=new WorldState();world.actors.Add(actor);
            string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../..", ".reference/tests/movement-recovery",Guid.NewGuid().ToString("N")));
            var saves=new SaveStore(directory);saves.SaveWorld(world);string source=saves.PreserveRecoverySource();
            Require(ActorPositionRecovery.Repair(actor,factory,"регрессия провалившегося тела") && actor.y==0 &&
                actor.vy==0 && actor.health==16 && actor.down && actor.inventory[0].count==7 && actor.injuries.Count==1,
                "Восстановление позиции сохраняет последствия, ранения и предметы");
            saves.SaveWorld(world);
            var preserved=JsonUtility.FromJson<WorldState>(File.ReadAllText(source));
            Require(preserved.actors[0].y< -5000 && saves.LoadWorld().actors[0].y==0,"Исходный сейв остаётся в Recovery после исправления");
            Debug.Log("Проверки движения: PASS — появление в хабе, опоры, лестницы, восстановление старых позиций без потери состояния.");
        }

        public static void CheckEdgeJump()
        {
            Anatomy.Load();
            var settings=Remains.Content.MovementSettings.Load();
            var hull=Anatomy.Movement("pony");
            foreach(int rate in new[]{15,30,60,144}) foreach(int direction in new[]{-1,1})
            foreach(string scenario in new[]{"late","expired","damage","life","replacement","relocated","perk"})
            {
                var room=new RoomLayout {id="edge-jump",left=-6,right=6,bottom=-8,top=8,
                    platforms=new[]{new RoomSurface{x=direction>0?-6:0,y=-1,width=6,height=1}},ladders=Array.Empty<RoomLadder>()};
                var actor=new ActorState {id="edge",player=true,connected=true,health=100,actorType="pony",anatomy="pony",x=-direction*2};
                if(scenario=="perk")actor.progression=new CharacterProgression {skills={["tele"]=20},perks={["levitation"]=1}};
                var motion=new MovementController(room,settings);
                float dt=1f/rate;
                Vector2 input=Vector2.right*direction;
                for(int i=0;i<rate*3 && ActorTerrainMotion.Supported(room,hull,actor.Position);i++)motion.Step(actor,input,false,dt);
                Require(!ActorTerrainMotion.Supported(room,hull,actor.Position),"Не сошли с края");
                int ticks=scenario=="expired"?Mathf.CeilToInt(.14f*rate):Mathf.Max(1,Mathf.FloorToInt(.065f*rate));
                for(int i=0;i<ticks;i++)motion.Step(actor,input,false,dt);
                Require(actor.y<0 && actor.vy<0,"Окно прыжка задержало падение");
                if(scenario=="damage")actor.damageSequence++;
                if(scenario=="life")actor.lifecycleSequence++;
                if(scenario=="replacement")actor.id="other";
                if(scenario=="relocated")actor.x+=direction;
                motion.Step(actor,input,true,dt);
                Require((actor.vy>0)==(scenario is "late" or "perk") && !actor.airJumpUsed,$"Прыжок с края {scenario}, {rate} Гц, направление {direction}, vy={actor.vy}");
                if(scenario=="perk")
                {
                    motion.Step(actor,input,true,dt,jumpHeld:true);
                    Require(actor.airJumpUsed && actor.vy>0,"Левитация не сработала после запоздалого прыжка");
                    float impulse=actor.vy;
                    motion.Step(actor,input,true,dt);
                    Require(actor.airJumpUsed && actor.vy<impulse,"Повторная левитация с одного края");
                }
                if(scenario!="late")continue;
                float speed=actor.vy;
                motion.Step(actor,input,true,dt);
                Require(actor.vy<speed,"Повторный ввод обновил прыжок с края");
            }
            Debug.Log("Прыжок после схода PASS — 56 случаев, 15–144 Гц.");
        }
        public static void CheckSmallGaps()
        {
            Anatomy.Load();
            var hull=Anatomy.Movement("pony");var settings=Remains.Content.MovementSettings.Load();
            RoomLayout Gap(float width)=>new() {id="gap-check",left=-6,right=6,bottom=-6,top=8,
                platforms=new[]{new RoomSurface{x=-6,y=-1,width=6-width*.5f,height=1},new RoomSurface{x=width*.5f,y=-1,width=6-width*.5f,height=1}},
                ladders=Array.Empty<RoomLadder>()};
            foreach(int rate in new[]{30,60,144}) foreach(bool run in new[]{false,true}) foreach(float ratio in new[]{.2f,.5f,.8f})
            {
                var room=Gap(hull.width*ratio);var actor=new ActorState {id="gap-walker",player=true,connected=true,health=100,actorType="pony",anatomy="pony",x=-2,y=0};
                var movement=new MovementController(room,settings);float lowest=0;
                for(int frame=0;frame<rate*5 && actor.x<2;frame++)
                {movement.Step(actor,Vector2.right,false,1f/rate,sprint:run);lowest=Mathf.Min(lowest,actor.y);}
                Require(actor.x>=2 && lowest>=-.001f,$"Щель уже тела прервала опору: gap={hull.width*ratio}, width={hull.width}, rate={rate}, run={run}, y={lowest}");
            }
            foreach(int rate in new[]{15,30,60,144}) foreach(int direction in new[]{-1,1})
            {
                foreach(float width in new[]{1.6f,2.4f})
                {
                    var room=Gap(width);
                    var actor=new ActorState {id="stride",player=true,connected=true,x=-direction*3f};
                    var motion=new MovementController(room,settings);
                    bool crossedCenter=false;
                    for(int i=0;i<rate*2 && actor.x*direction<2 && actor.y>-.2f;i++)
                    {
                        motion.Step(actor,Vector2.right*direction,false,1f/rate,sprint:true);
                        if(width>1.6f) continue;
                        Require(Mathf.Abs(actor.y)<.001f,$"Бег через две клетки: {rate} Гц x={actor.x} y={actor.y} vx={actor.vx}");
                        if(crossedCenter || Mathf.Abs(actor.x)>.28f) continue;
                        crossedCenter=true;
                        var coast=actor.Copy();
                        new MovementController(room,settings).Step(coast,Vector2.zero,false,1f/rate);
                        Require(coast.y<0 || ActorTerrainMotion.Supported(room,hull,coast.Position),"После отпускания направления над ямой осталась опора");
                        var stopped=actor.Copy();stopped.vx=0;
                        new MovementController(room,settings).Step(stopped,Vector2.zero,false,1f/rate);
                        Require(stopped.y<0,"После остановки над ямой осталась опора");
                        var jumper=actor.Copy();
                        new MovementController(room,settings).Step(jumper,Vector2.right*direction,true,1f/rate,sprint:true);
                        Require(jumper.vy>0,"На беговом шаге потерян прыжок");
                    }
                    Require(width>1.6f?actor.y<-.2f:crossedCenter && actor.x*direction>=2,$"Разрыв {width}, {rate} Гц: {actor.Position}");
                }
            }
            var open=Gap(hull.width*1.5f);var falling=new ActorState {id="gap-fall",player=true,connected=true,health=100,actorType="pony",anatomy="pony",x=0,y=0};
            new MovementController(open,settings).Step(falling,Vector2.zero,false,.1f);
            Require(falling.y<-.01f,"Щель шире тела получила выдуманную физическую опору");
            Debug.Log("Малые щели: PASS — ходьба/бег при 30/60/144 Гц сохраняют опору по ширине тела; разбег в обе стороны через 1,6 м, остановка, прыжок и падение при 2,4 м на 15/30/60/144 Гц.");
        }
        private static void CheckSolidGeometry()
        {
            var hull=Anatomy.Movement("pony");
            var room=new RoomLayout {left=-20,right=20,platforms=new[]{
                new RoomSurface{x=-20,y=-1,width=40,height=1},
                new RoomSurface{x=2,y=0,width=.1f,height=5},
                new RoomSurface{x=-5,y=3,width=6,height=.1f}},ladders=Array.Empty<RoomLadder>()};
            var stop=ActorTerrainMotion.Move(room,hull,new Vector2(0,0),new Vector2(15,0),false);
            Require(Mathf.Abs(stop.x-1.5f)<.001f,"Быстрое движение не проходит сквозь тонкую стену");
            stop=ActorTerrainMotion.Move(room,hull,new Vector2(5,0),new Vector2(-15,0),false);
            Require(Mathf.Abs(stop.x-2.6f)<.001f,"Стена блокирует с обратной стороны");
            stop=ActorTerrainMotion.Move(room,hull,Vector2.zero,new Vector2(0,10),false);
            Require(Mathf.Abs(stop.y-1.6f)<.001f,"Потолок учитывает высоту тела");
            stop=ActorTerrainMotion.Move(room,hull,new Vector2(1.5f,1),new Vector2(10,-10),false);
            Require(Mathf.Abs(stop.x-1.5f)<.001f && stop.y==0,"Скольжение вдоль стены до пола");
            room.platforms[2].oneWay=true;
            stop=ActorTerrainMotion.Move(room,hull,Vector2.zero,new Vector2(0,5),false);
            Require(stop.y==5,"Односторонняя полка пропускает вверх");
            stop=ActorTerrainMotion.Move(room,hull,new Vector2(0,5),new Vector2(0,-10),false);
            Require(Mathf.Abs(stop.y-3.1f)<.001f,"Односторонняя полка удерживает сверху");
            stop=ActorTerrainMotion.Move(room,hull,new Vector2(0,5),new Vector2(0,-10),true);
            Require(stop.y==0,"Лестница пропускает полку, но не нижний твёрдый пол");
            Require(ActorTerrainMotion.Supported(room,hull,new Vector2(1.2f,3.1f)),"Край тела опирается на полку");
            var movement=new MovementController(room);
            var actor=new ActorState{x=1.5f,y=0};movement.Step(actor,Vector2.right,false,.1f);
            Require(actor.vx==0 && actor.pose=="idle","Стена останавливает скорость и анимацию ходьбы");
        }

        private static void Require(bool condition,string message)
        {
            if(!condition) throw new InvalidOperationException("Проверка движения: "+message);
        }
    }
}
