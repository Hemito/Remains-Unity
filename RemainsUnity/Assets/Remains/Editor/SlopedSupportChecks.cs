using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    public static class SlopedSupportChecks
    {
        public static void Run()
        {
            foreach(int direction in new[]{-1,1})
            foreach(float dt in new[]{1f/30,1f/60,1f/144})
            {
                var room=Fixture(direction);var hull=new MovementHull {width=.2f,height=1};
                float Expected(float x)=>Mathf.Clamp(direction>0?x+hull.width/2:2.4f-x+hull.width/2,0,2.4f);
                var position=new Vector2(-1,Expected(-1));
                foreach(int travel in new[]{1,-1})
                    for(int i=0;i<Mathf.RoundToInt(5/dt);i++)
                    {
                        position=ActorTerrainMotion.Move(room,hull,position,new Vector2(travel*dt,-dt),false);
                        Require(Mathf.Abs(position.y-Expected(position.x))<.001f,"Потеря опоры при проходе стыка",direction,dt,position);
                        Require(ActorTerrainMotion.Supported(room,hull,position),"Нет контакта после движения",direction,dt,position);
                    }
                position=ActorTerrainMotion.Move(room,hull,new Vector2(1.2f,5),new Vector2(0,-10),false);
                Require(Mathf.Abs(position.y-Expected(1.2f))<.001f,"Падение пропустило наклон",direction,dt,position);
                float drop=position.y;
                position=ActorTerrainMotion.Move(room,hull,position,new Vector2(.1f,-.3f),false,drop);
                Require(position.y<drop-.25f,"Спуск повторно схватил ту же наклонную опору",direction,dt,position);
                position=ActorTerrainMotion.Move(room,hull,new Vector2(1.2f,-.2f),new Vector2(0,3),false);
                Require(position.y>2,"Подъём снизу заблокирован односторонней опорой",direction,dt,position);
                var prop=new ContainerState {movable=true,width=.6f,height=.6f,x=1.2f,y=5};
                for(int i=0;i<Mathf.CeilToInt(2/dt);i++) PropMotion.Step(prop,room,dt,null);
                Require(Mathf.Abs(prop.y-1.5f)<.001f,"Контейнер не остановился на своей опоре",direction,dt,prop.Position);
                for(int i=0;i<Mathf.CeilToInt(1/dt);i++) PropMotion.Step(prop,room,dt,new Vector2(1.2f,-1));
                Require(prop.y<0,"Телекинез не спустил контейнер сквозь наклон",direction,dt,prop.Position);
                var actor=new ActorState {x=-1,y=direction>0?0:2.4f};var motion=new MovementController(room);
                for(int i=0;i<Mathf.CeilToInt(2/dt);i++) motion.Step(actor,Vector2.right,false,dt);
                Require(ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor),actor.Position) &&
                    ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position),"Контроллер персонажа потерял наклон или стык",direction,dt,actor.Position);
                PassUnderStairs(direction,dt,false);
                PassUnderStairs(direction,dt,true);
                PlayerRoute(direction,dt,true,false);
                PlayerRoute(direction,dt,true,true);
                PlayerRoute(direction,dt,false,false);
                DescentRoutes(direction,dt);
                Switchback(direction,dt);
            }
            Ceiling();Authoring();
            Debug.Log("Наклонные опоры: PASS — оба направления, выбор прямого пути, подъёма и спуска, стыки, падение, спуск, контейнер и контроллер при 30/60/144 FPS, потолок и авторинг.");
        }
        // An unbound actor returns its physics anchor for BodyPosition and hides false hoof contacts.
        // Compare every animation frame to the same pose on an unobstructed floor.
        private static void PassUnderStairs(int direction,float dt,bool sprint)
        {
            var floor=new RoomSurface {x=-8,y=-.4f,width=16,height=.4f};
            var ramp=new RoomSurface {x=direction>0?0:-2.4f,y=0,width=2.4f,height=2.4f,
                slopeDirection=direction,oneWay=true};
            RoomLayout Room(params RoomSurface[] surfaces)=>new() {id="under-stairs",left=-8,right=8,bottom=-2,top=6,
                platforms=surfaces,ladders=Array.Empty<RoomLadder>()};
            var room=direction>0?Room(floor,ramp):Room(ramp,floor);
            VerifyLowerRoute(room,ramp,dt,sprint);
        }
        internal static void VerifyLowerRoute(RoomLayout room,RoomSurface ramp,float dt,bool sprint)
        {
            int direction=ramp.slopeDirection;
            float toe=direction>0?ramp.x:ramp.x+ramp.width;
            var flat=new RoomLayout {id=room.id,left=room.left,right=room.right,bottom=room.bottom,top=room.top,
                ladders=Array.Empty<RoomLadder>(),platforms=new[]{new RoomSurface {x=toe-6,y=ramp.y-.5f,width=12,height=.5f}}};
            ActorState Player()=>new() {id="walk",level=room.id,anatomy="pony",actorType="pony",health=100,
                player=true,connected=true,x=toe+direction*1.6f,y=ramp.y};
            var actor=Player();var reference=Player();
            var motion=new MovementController(room);
            ActorBodySupport.Bind(actor,room);ActorBodySupport.Bind(reference,flat);
            try
            {
                foreach(int along in new[]{-1,1,-1})
                {
                    float sign=along*direction;
                    int steps=0;
                    while((actor.x-toe)*sign<1.6f && steps++<Mathf.CeilToInt(3/dt))
                    {
                        motion.Step(actor,new Vector2(sign,0),false,dt,sprint,lookAtX:sprint?toe+10f:null);
                        ActorPose.Advance(actor,dt);
                        ActorPose.CopyMotion(actor,reference);
                        var actual=ActorBodySupport.Sample(actor);
                        var expected=ActorBodySupport.Sample(reference);
                        Require(Mathf.Abs(actor.y-ramp.y)<.0001f && actual.HasContact && actual.SlopeDirection==0 &&
                            Vector2.Distance(actual.BodyPosition,expected.BodyPosition)<.0001f &&
                            Vector2.Distance(PonyRenderSelection.ArtworkPosition(actor),PonyRenderSelection.ArtworkPosition(reference))<.0001f,
                            $"Лестница подхватила тело при проходе снизу, бег={sprint}, шаг={steps}, тело={actual.BodyPosition}, пол={expected.BodyPosition}",
                            direction,dt,actor.Position);
                    }
                    Require((actor.x-toe)*sign>=1.6f,"Проход под лестницей заблокирован",direction,dt,actor.Position);
                }
            }
            finally {ActorBodySupport.Unbind(actor);ActorBodySupport.Unbind(reference);}
        }
        private static void PlayerRoute(int direction,float dt,bool lowerPath,bool climb)
        {
            const float rise=1.6f;
            var surfaces=new System.Collections.Generic.List<RoomSurface>
            {
                new() {x=direction>0?-5:0,y=-.4f,width=5,height=.4f},
                new() {x=direction>0?0:-2,y=0,width=2,height=rise,slopeDirection=direction,oneWay=true},
                new() {x=direction>0?2:-5,y=rise-.2f,width=3,height=.2f,oneWay=true}
            };
            if(lowerPath)
                for(int cell=0;cell<5;cell++)
                    surfaces.Add(new RoomSurface {x=direction>0?cell:-cell-1,y=-.4f,width=1,height=.4f});
            var room=new RoomLayout {id="stair-route",left=-5,right=5,bottom=-4,top=8,platforms=surfaces.ToArray(),
                ladders=Array.Empty<RoomLadder>()};
            RoomSurfaces.Prepare(room);
            var actor=new ActorState {id="player",player=true,connected=true,x=-direction};
            var motion=new MovementController(room);
            bool useLowerPath=lowerPath && !climb;
            for(int step=0;step<Mathf.CeilToInt(4/dt) && actor.x*direction<2.5f;step++)
            {
                // Release up midway through the explicitly selected ramp.
                motion.Step(actor,new Vector2(direction,climb && actor.x*direction<.5f?1:0),false,dt);
                if(useLowerPath) Require(Mathf.Abs(actor.y)<.001f,"Проход снизу захватил наклон",direction,dt,actor.Position);
                Require(ActorTerrainMotion.Supported(room,Anatomy.Movement(actor),actor.Position),
                    "Потеря опоры при выборе маршрута",direction,dt,actor.Position);
            }
            Require(actor.x*direction>=2.5f && Mathf.Abs(actor.y-(useLowerPath?0:rise))<.001f,
                "Контроллер не дошёл по выбранному маршруту",direction,dt,actor.Position);
            if(!useLowerPath) return;
            var stopped=new ActorState {id="stopped-at-toe",player=true,connected=true};
            stopped.x=direction*(.01f-Anatomy.Movement(stopped).width*.5f);
            new MovementController(room).Step(stopped,Vector2.zero,false,dt);
            Require(Mathf.Abs(stopped.y)<.001f,"Остановка у нижней ступени захватила наклон",direction,dt,stopped.Position);
        }
        private static void DescentRoutes(int direction,float dt)
        {
            var room=Fixture(direction);
            var upper=direction>0?room.platforms[4]:room.platforms[0];
            float lip=direction>0?2.4f:0;
            var bridge=new RoomSurface {x=0,y=2.2f,width=2.4f,height=.2f,oneWay=true};
            upper.oneWay=true;
            Array.Resize(ref room.platforms,6);
            room.platforms[5]=bridge;
            RoomSurfaces.Prepare(room);
            ActorState Player()=>new() {id="descend",level=room.id,anatomy="pony",actorType="pony",health=100,
                player=true,connected=true,x=lip,y=2.4f};
            var actor=Player();var motion=new MovementController(room);
            ActorBodySupport.Bind(actor,room);
            float half=Anatomy.Movement(actor).width*.5f;
            for(int i=0;i<Mathf.CeilToInt(3/dt) && (lip-actor.x)*direction<2.4f+half+.1f;i++)
            {
                motion.Step(actor,new Vector2(-direction,0),false,dt);
                ActorPose.Advance(actor,dt);
                float progress=(lip-actor.x)*direction-half;
                float expected=Mathf.Clamp(2.4f-progress,0,2.4f);
                Require(!actor.crouched && Mathf.Abs(actor.y-expected)<.001f,
                    $"Спуск без S, шаг {i}, ожидалось {expected}",direction,dt,actor.Position);
                if(progress>.4f && progress<2)
                    Require(ActorBodySupport.Sample(actor).SlopeDirection==direction,
                        "Копыта остались на верхнем проходе",direction,dt,actor.Position);
            }
            Require((lip-actor.x)*direction>1 && actor.y<.001f,"Нет движения по спуску",direction,dt,actor.Position);
            ActorBodySupport.Unbind(actor);
            var drop=Player();var controller=new MovementController(room);
            var diagonal=new Vector2(-direction,-1);
            controller.Step(drop,diagonal,false,dt);
            controller.Step(drop,new Vector2(-direction,0),false,dt);
            controller.Step(drop,diagonal,false,dt);
            Require(drop.vy<0 && drop.y<2.4f,"Двойное S не сбросило со ступеней",direction,dt,drop.Position);
            var crouch=Player();controller=new MovementController(room);
            for(int i=0;i<Mathf.CeilToInt(1/dt);i++) controller.Step(crouch,Vector2.down,false,dt);
            Require(crouch.crouched && Mathf.Abs(crouch.y-2.4f)<.001f,"S на месте не включило приседание",direction,dt,crouch.Position);
            var solid=Fixture(direction);
            Array.Resize(ref solid.platforms,6);
            solid.platforms[5]=new RoomSurface {x=0,y=2.2f,width=2.4f,height=.2f};
            var above=Player();controller=new MovementController(solid);
            for(int i=0;i<Mathf.CeilToInt(.4f/dt);i++) controller.Step(above,diagonal,false,dt);
            Require(Mathf.Abs(above.y-2.4f)<.001f && (lip-above.x)*direction>.5f,
                "Спуск сквозь сплошной пол или застревание",direction,dt,above.Position);
        }
        // Two flights in the same X interval, as in the factory rest room.
        private static void Switchback(int direction,float dt)
        {
            var room=Fixture(direction);
            Array.Resize(ref room.platforms,9);
            for(int i=0;i<3;i++) room.platforms[5+i]=new RoomSurface {x=i*.8f,y=2.4f+(direction>0?2-i:i)*.8f,
                width=.8f,height=.8f,slopeDirection=-direction,oneWay=true};
            room.platforms[8]=new RoomSurface {x=direction>0?-4:2.4f,y=4.4f,width=4,height=.4f,oneWay=true};
            RoomSurfaces.Prepare(room);
            float lip=direction>0?2.4f:0;
            foreach(bool up in new[]{false,true})
            foreach(int facing in new[]{-1,1})
            {
                var actor=new ActorState {id="junction",level=room.id,anatomy="pony",actorType="pony",health=100,
                    player=true,connected=true,x=lip-direction*3.3f,facing=facing};
                var controller=new MovementController(room);
                ActorBodySupport.Bind(actor,room);
                for(int i=0;i<Mathf.CeilToInt(3/dt) && (actor.x-lip)*direction<.9f;i++)
                {
                    controller.Step(actor,new Vector2(direction,1),false,dt,lookAtX:actor.x+facing);
                    ActorPose.Advance(actor,dt);
                    var sample=ActorBodySupport.Sample(actor);
                    Require(sample.SlopeDirection!=-direction && sample.BodyPosition.y<2.65f,
                        $"Встречный марш подхватил тело {sample.BodyPosition}",direction,dt,actor.Position);
                }
                Require(Mathf.Abs(actor.y-2.4f)<.001f,"Не вышли на площадку",direction,dt,actor.Position);
                for(int i=0;i<Mathf.CeilToInt(3/dt) && (lip-actor.x)*direction<3.1f;i++)
                {
                    controller.Step(actor,new Vector2(-direction,up?1:0),false,dt,lookAtX:actor.x+facing);
                    ActorPose.Advance(actor,dt);
                    if(!up) Require(ActorBodySupport.Sample(actor).SlopeDirection!=-direction,
                        "При спуске копыта попали на верхний марш",direction,dt,actor.Position);
                }
                Require(Mathf.Abs(actor.y-(up?4.8f:0))<.001f,$"Неверный выход с развилки, W={up}",direction,dt,actor.Position);
                ActorBodySupport.Unbind(actor);
            }
        }
        private static RoomLayout Fixture(int direction)
        {
            var surfaces=new RoomSurface[5];
            surfaces[0]=new RoomSurface {x=-4,y=(direction>0?0:2.4f)-.4f,width=4,height=.4f};
            for(int i=0;i<3;i++) surfaces[i+1]=new RoomSurface {x=i*.8f,y=(direction>0?i:2-i)*.8f,width=.8f,height=.8f,
                slopeDirection=direction,oneWay=true,shotsPassThrough=true,movementSound="metal",texture="Hub/floor"};
            surfaces[4]=new RoomSurface {x=2.4f,y=(direction>0?2.4f:0)-.4f,width=4,height=.4f};
            return new RoomLayout {id="slope-check",left=-4,right=6.4f,bottom=-4,top=8,platforms=surfaces,ladders=Array.Empty<RoomLadder>()};
        }
        private static void Ceiling()
        {
            var room=Fixture(1);Array.Resize(ref room.platforms,6);
            room.platforms[5]=new RoomSurface {x=.5f,y=1.5f,width=1,height=.2f};
            var hull=new MovementHull {width=.2f,height=1};var start=new Vector2(.3f,.4f);
            var moved=ActorTerrainMotion.Move(room,hull,start,new Vector2(.4f,-.01f),false);
            Require(ActorTerrainMotion.IsClear(room,hull,moved) && moved.x<=.4001f,"Наклон протащил голову сквозь потолок",1,0,moved);
        }
        private static void Authoring()
        {
            foreach(int direction in new[]{-1,1})
            {
                var surface=Fixture(direction).platforms[1];
                var layer=new RoomArtwork {x=surface.x,y=surface.y,width=surface.width,height=surface.height,
                    slopeDirection=direction,texture=surface.texture};
                var layout=new RoomLayout {id="slope-art-check",left=0,right=.8f,bottom=0,top=4,platforms=new[]{surface},ladders=Array.Empty<RoomLadder>(),artwork=new[]{layer}};
                var root=new GameObject("Проверка наклона");
                try
                {
                    var authoring=RoomDraftGeometry.Create(root,layout);
                    var visual=RoomVisual.Build(layout,new RoomLightProfile {ambient=Color.white,lights=Array.Empty<RoomLight>()});
                    visual.transform.SetParent(root.transform,false);
                    var actual=authoring.CreateLayout();
                    Require(actual.platforms[0].slopeDirection==direction && actual.artwork[0].slopeDirection==direction &&
                        Mathf.Abs(actual.artwork[0].width-.8f)<.0001f && Mathf.Abs(actual.artwork[0].height-.8f)<.0001f,
                        "Графика и авторская опора потеряли направление или размер",direction,0,Vector2.zero);
                }
                finally {UnityEngine.Object.DestroyImmediate(root);}
            }
        }
        private static void Require(bool valid,string reason,int direction,float dt,Vector2 position)
        {if(!valid) throw new InvalidOperationException($"Наклонная опора: {reason}; direction={direction}, dt={dt}, position={position}.");}
    }
}
