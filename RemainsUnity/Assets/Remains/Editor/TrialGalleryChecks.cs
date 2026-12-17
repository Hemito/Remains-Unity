using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TrialGalleryChecks
    {
        public static void Check(WorldState original,string level,RoomAuthoring room)
        {
            void Require(bool ok,string reason)
            {
                if(!ok)throw new InvalidOperationException($"Галерея {level}: {reason}.");
            }

            var world=StateJson.Copy(original);
            var points=new TravelPointVisuals();
            points.Bind(room.gameObject);
            var exit=points.Find(level+":return");
            Require(exit && exit.gameObject.layer==ExplorationMemory.SceneryLayer,"выход отсутствует в памяти");
            var panes=world.doors.Where(d=>d.level==level && d.definition=="window2").ToArray();
            Require(panes.Length==4 && panes.All(d=>d.Blocks && d.integrity==null && !d.CanInteract),"неверные окна");
            var window=GameAssets.Load<DoorView>("Presentation/Doors/window2");
            Require(window && window.Definition && window.Artwork.sprite==window.Definition.Closed,"нет префаба окна или неверный начальный кадр");
            foreach(var frame in new[]{window.Definition.Closed,window.Definition.Opened,window.Definition.Destroyed})
            {
                Require(frame,"нет кадра бронестекла");
                var bounds=frame.bounds;
                Require(panes.All(d=>d.Bounds.size==(Vector2)bounds.size) &&
                    Mathf.Abs(bounds.center.x)<.0001f && Mathf.Abs(bounds.min.y)<.0001f,
                    $"{frame.name}: границы {bounds}, размер проёма {panes[0].Bounds.size}");
            }
            var actor=new ActorState {id="gallery-test",actorType="pony",player=true,connected=true,level=level,owner="tester",health=100};
            world.actors.Add(actor);
            var ops=new MechanismOperations(world);
            var controls=new TrialControls(world);
            var buttons=world.mechanismButtons.Where(b=>b.level==level).ToArray();
            var fire=buttons.Single(b=>b.trial?.emitter!=null);
            var timed=buttons.Single(b=>b.doors.Count==3);
            var catalog=MechanismCatalogAsset.Load();
            foreach(var b in buttons)
                Require((catalog.Button(MechanismCatalogAsset.ArtworkId(b)).Id==MechanismCatalogAsset.TargetId)==(b.trial?.damageType!=null),
                    "неверное изображение "+b.id);

            RoomLayout Geometry()
            {
                var layout=room.CreateLayout();
                layout.platforms=DoorGeometry.Compose(layout.platforms,world.doors,level);
                return layout;
            }
            void Press(MechanismButtonState b)
            {
                actor.Position=new Vector2(b.x,b.y);
                var operation="mechanism:"+Guid.NewGuid().ToString("N");
                Require(ops.TryToggleDoors(actor,b,1,b.revision,operation,42).Changed,"не работает "+b.id);
                Require(!ops.TryToggleDoors(actor,b,1,b.revision,operation,42).Changed,"повтор операции "+b.id);
            }
            var geometry=Geometry();
            var glass=geometry.platforms.Where(s=>s.texture=="door:glass").ToArray();
            Require(glass.Length==4 && glass.All(s=>s.transparentOpening && !s.oneWay && !s.shotsPassThrough),
                "бронестекло должно пропускать свет, задерживать игрока и пули");
            var lower=panes.OrderBy(d=>d.y).First();
            var legacy=StateJson.FromJson<DoorState>(StateJson.ToJson(lower).Insert(1,"\"shootingPort\":true,"));
            Require(!DoorGeometry.Compose(Array.Empty<RoomSurface>(),new[]{legacy},level).Single().shotsPassThrough,
                "в старом мире выстрел проходит сквозь окно");
            var top=panes.OrderBy(d=>d.y).Skip(1).First();
            float dir=Mathf.Sign(top.Bounds.center.x-fire.x);
            var start=new Vector2(fire.x,top.y);
            var hull=Anatomy.Movement("pony");
            var moved=ActorTerrainMotion.Move(geometry,hull,start,Vector2.right*dir*4,false);
            Require(Mathf.Abs(moved.x-top.Bounds.center.x)>=(top.width+hull.width)*.5f-.001f,"игрок прошёл через стекло");
            bool Hit(string id,RoomLayout layout)
            {
                var target=buttons.Single(b=>b.id.EndsWith(":"+id,StringComparison.Ordinal));
                var end=target.trial.Bounds(target).center;
                return controls.Flight(level,new Vector2(fire.x-dir*2,end.y),end,DamageTypes.Bullet,layout,42);
            }
            Require(!Hit("buttons1F1",geometry) && !Hit("buttons1F2",geometry),"попадание сквозь стекло или закрытые двери");
            Press(fire);
            var launch=fire.trial.emitter.Create(fire,actor.owner);
            var flight=ProjectileLaunch.Create(launch,WeaponCatalog.Get(launch.weapon));
            var path=flight.Path();
            path.Advance(.05f,(a,b)=>ShotObstacles.FirstContact(geometry,a,b));
            Require(ProjectileLifecycle.AcceptProgress(flight,actor.owner,flight.generation,1,path.Traveled,path.Finished) &&
                controls.Flight(level,launch.Origin,flight.Path().Position,WeaponCatalog.Get(launch.weapon).damageType,geometry,42),
                "команда пульта не достигла верхней мишени");
            Require(!ProjectileLifecycle.AcceptProgress(flight,actor.owner,flight.generation,1,path.Traveled,path.Finished),"повтор попадания");
            Require(fire.Spent() && fire.trial.until==44,"пульт должен сброситься через две секунды");
            controls.Step(new[]{actor},_=>44);
            Require(!fire.Spent() && !fire.pressed,"после сброса пульт остался заблокирован");
            Press(timed);
            var opened=Geometry();
            Require(Hit("buttons1F2",opened) && !Hit("buttons1F3",opened) && !world.trials[level].completed,
                "ошибка средней мишени или попадание сквозь нижнее окно");
            controls.Step(new[]{actor},_=>44);
            var target=buttons.Single(b=>b.id.EndsWith(":buttons1F3",StringComparison.Ordinal));
            var blast=GuideThroughGap(world,Geometry(),actor,lower.Bounds,target.trial.Bounds(target).center,dir);
            bool HitByBlast()=>controls.Blast(level,blast.attack.End,ExplosionRules.Radius(blast.attack),
                WeaponCatalog.Get(blast.attack.weapon).damageType,blast.grenadeCover,47);
            Require(HitByBlast() && target.pressed && !HitByBlast() && world.trials[level].completed,
                "нижняя мишень не засчитана или выдала повторную награду");
            Debug.Log($"Галерея {level} PASS: память, четыре окна, пульт, решётка, телекинез и награда.");
        }

        private static ExplosionState GuideThroughGap(WorldState world,RoomLayout room,ActorState actor,
            Rect pane,Vector2 target,float dir)
        {
            // The two quarter-height tiles above the window leave 3/4 of a cell next to the ceiling.
            float cell=pane.width;
            float gapY=pane.yMin+4.625f*cell;
            float near=pane.center.x-dir*1.5f*cell;
            actor.Position=new Vector2(near-dir*cell,pane.yMin-cell);
            actor.mana=100;
            if(!HeldItemPose.TryQuickLaunch(actor,new Vector2(near,pane.yMin),room,out var launch))
                throw new InvalidOperationException($"Галерея {actor.level}: нет места для броска.");
            var grenade=new GrenadeState {id="gallery-grenade",attacker=actor.id,level=actor.level,owner=actor.owner,
                sourcePlayer=true,generation=1,Position=launch.origin,Velocity=launch.velocity,
                remaining=WeaponCatalog.Get("grenade").grenadeFuseSeconds};
            world.grenades.Add(grenade);
            GrenadeRules.Step(grenade,room,.2f);
            var rule=new MassLimitedTelekinesisRule(TelekinesisSettings.Load());
            var body=GrenadeRules.TelekinesisBody(grenade);
            string reason=TelekinesisGrab.Rejection(rule,actor,body,_=>room);
            if(reason!=null)throw new InvalidOperationException($"Захват в {actor.level}: {reason}");
            GrenadeRules.Hold(grenade,actor);
            var limits=TelekinesisFollow.Limits(rule,actor);
            const float dt=1f/60;
            float beyond=pane.center.x+dir*2.25f*cell;
            bool crossed=false;
            while(grenade.remaining>0)
            {
                if(!crossed && (grenade.x-beyond)*dir>=0)
                {
                    if(Mathf.Abs(grenade.y-gapY)>.375f*cell)
                        throw new InvalidOperationException($"Галерея {actor.level}: обход щели в {grenade.Position}.");
                    crossed=true;
                }
                var aim=crossed?target:new Vector2(target.x,gapY);
                GrenadeRules.TelekinesisBody(grenade,body);
                reason=rule.Rejection(actor,body,true);
                if(reason!=null)throw new InvalidOperationException($"Удержание в {actor.level}: {reason}");
                GrenadeRules.MoveHeld(grenade,room,rule.Target(actor,aim),dt,limits.responseScale,limits.axisSpeed);
                actor.mana-=rule.ManaPerSecond(actor,body)*dt;
                GrenadeRules.Step(grenade,room,dt);
            }
            if(!crossed)throw new InvalidOperationException($"Галерея {actor.level}: граната осталась в {grenade.Position}, окно {pane}.");
            Debug.Log($"Галерея {actor.level}: взрыв в {grenade.Position}, цель {target}.");
            return GrenadeRules.Detonate(world,grenade,Array.Empty<string>(),room)
                ??throw new InvalidOperationException($"Галерея {actor.level}: нет взрыва.");
        }
    }
}
