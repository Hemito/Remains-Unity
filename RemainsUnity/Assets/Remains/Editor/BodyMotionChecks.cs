using System;
using System.IO;
using System.Security.Cryptography;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    public static class BodyMotionChecks
    {
        public static void RunBatch()
        {
            WeaponCatalog.Load();
            Anatomy.Load();
            ActorTypes.Load();
            foreach(int rate in new[]{30,60,144})
                foreach(float offset in new[]{0f,768f}) Trace(rate,offset);
            CheckPolicies();
            CheckGrab();
            TelekinesisRuleChecks.CheckBodyThrowBatch();
            FireChecks.CheckDropletPaths();
            FireChecks.CheckSurfaceAttachments();
            Debug.Log("BodyMotion PASS");
        }

        private static void CheckGrab()
        {
            var rule=new MassLimitedTelekinesisRule(TelekinesisSettings.Load());
            var holder=new ActorState {id="holder",level="test"};
            var prop=new PropState {id="box",level="test",mass=100,x=2,y=.6f};
            var room=new RoomLayout {platforms=new[]{new RoomSurface {x=1,y=0,width=.25f,height=3}}};
            int calls=0;
            RoomLayout Resolve(string level)
            {
                if(level!=holder.level) throw new InvalidOperationException("Проверяется другой уровень.");
                calls++;
                return room;
            }
            if(TelekinesisGrab.Rejection(rule,holder,prop,Resolve)==null || calls!=0)
                throw new InvalidOperationException("Масса должна проверяться до видимости.");
            prop.mass=5;
            if(TelekinesisGrab.Rejection(rule,holder,prop,Resolve)==null || calls!=1)
                throw new InvalidOperationException("Захват через стену.");
            room.platforms[0].shotsPassThrough=true;
            if(TelekinesisGrab.Rejection(rule,holder,prop,Resolve)!=null || calls!=2)
                throw new InvalidOperationException("Отклонён захват видимого предмета.");
        }

        private static void CheckPolicies()
        {
            var room=new RoomLayout {left=-20,right=20,bottom=-5,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=-5,y=1.9f,width=10,height=.1f,oneWay=true}}};
            var hull=new MovementHull {width=.2f,height=.2f};
            var start=new Vector2(0,2.1f);
            BodySweep Move(HoldMotion policy)=>BodyMotion.Follow(room,hull,start,start,Vector2.down*10,
                .1f,policy,1f,float.PositiveInfinity);
            if(!Mathf.Approximately(Move(HoldMotion.Placed).Feet.y,2f) ||
                !Mathf.Approximately(Move(HoldMotion.Throwable).Feet.y,1.1f) ||
                Move(HoldMotion.Actor).Feet.y>=1f || Move(HoldMotion.Prop).Feet.y>=1f)
                throw new InvalidOperationException("Изменились правила спуска через платформу или предел скорости.");
            var item=new PropState {id="fixed",movable=false,Position=start};
            PropMotion.Step(item,room,.1f,Vector2.zero);
            if(item.Position!=start) throw new InvalidOperationException("Сдвинут неподвижный предмет.");
            var support=new PropState {id="base",Position=new Vector2(0,.3f)};
            var top=new PropState {id="top",Position=new Vector2(0,1),vy=-3};
            PropMotion.Step(top,room,.1f,null,new[]{support});
            if(!Mathf.Approximately(top.y,.9f) || top.vy!=0)
                throw new InvalidOperationException("Верхний ящик потерял опору.");
        }

        private static void Trace(int rate,float offset)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            void Sample(Vector2 p,Vector2 v)
            {
                if(!float.IsFinite(p.sqrMagnitude+v.sqrMagnitude)) throw new InvalidOperationException("Неконечное движение тела.");
                writer.Write(p.x);writer.Write(p.y);writer.Write(v.x);writer.Write(v.y);
            }
            var room=new RoomLayout {left=offset-10,right=offset+10,bottom=0,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=offset-10,y=-1,width=20,height=1},
                    new RoomSurface {x=offset+3,y=0,width=1,height=10},
                    new RoomSurface {x=offset-4,y=2.9f,width=6,height=.1f,oneWay=true}}};
            var origin=new Vector2(offset,5);
            var prop=new PropState {id="box",Position=origin,anchorHeight=.17f,held=true};
            var support=new PropState {id="support",x=offset+2.6f,y=.3f,width=2};
            var neighbours=new[]{support};
            var hull=new MovementHull();
            var actor=new ActorState {id="actor",Position=origin};
            ActorHoldRules.Begin(new ActorState {id="holder"},actor,"token");
            var flyer=new ActorState {id="flyer",Position=origin};
            var flying=new GrenadeState {id="flight",Position=origin,holder="holder",remaining=4};
            var mine=new MineProfile {width=.25f,height=.2f};
            if(!MineRules.TryDrop(room,origin,mine,out var rest) || Mathf.Abs(rest.y-3)>.001f)
                throw new InvalidOperationException("Потеряна опора на платформе.");
            Sample(rest,Vector2.zero);
            float dt=1f/rate;
            for(int i=0;i<rate*2;i++)
            {
                var target=new Vector2(offset+(i<rate/3?0:6),i<rate/3?1:4);
                if(i<rate)
                {
                    PropMotion.StepHeld(prop,room,dt,target,neighbours,hull,1.3f,8);
                    actor.hold.targetX=target.x;actor.hold.targetY=target.y;
                    ActorHoldMotion.Step(actor,room,dt);
                    GrenadeRules.MoveHeld(flying,room,target,dt,1.3f,8);
                }
                else
                {
                    if(i==rate)
                    {
                        prop.held=false;
                        GrenadeRules.ReleaseHold(flying);
                        flying.Velocity=new Vector2(-7,2);
                        ActorHoldRules.Release(actor);
                    }
                    PropMotion.Step(prop,room,dt,null,neighbours,null,hull);
                    writer.Write(GrenadeRules.Step(flying,room,dt));
                }
                var contact=FlyerMotion.Step(flyer,room,new Vector2(6,-4),20,dt);
                writer.Write(contact.BlockedX);writer.Write(contact.BlockedY);
                Sample(flyer.Position,flyer.Velocity);Sample(prop.Position,new Vector2(prop.vx,prop.vy));
                Sample(actor.Position,actor.Velocity);Sample(flying.Position,flying.Velocity);
                writer.Write(flying.remaining);writer.Write(flying.angle);
            }
            using var hash=SHA256.Create();
            Debug.Log($"BodyTrace {rate} {offset} {BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-","")}");
        }
    }
}
