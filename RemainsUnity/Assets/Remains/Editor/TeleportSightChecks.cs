using System;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TeleportSightChecks
    {
        internal static void Run()
        {
            var actor=new ActorState {id="teleport",player=true,connected=true,health=100,
                progression=new CharacterProgression(),x=.56f,y=.8f};
            actor.progression.perks["spell_port"]=1;
            var room=new RoomLayout {id="port",left=0,right=20,top=6,platforms=Array.Empty<RoomSurface>(),
                ladders=Array.Empty<RoomLadder>()};
            float y=actor.y+.753f*InventorySource.BodyBounds(actor).height;
            void Sight(float x,bool expected,string reason)
            {
                if(TeleportSight.Clear(room,actor,new Vector2(x,y))!=expected)
                    throw new InvalidOperationException("Видимость для телепортации, "+reason+" x="+x);
            }
            Sight(9.6f,true,"порог 80%");
            Sight(9.61f,false,"дальше порога");
            room.sightAt=_=>(.5f,0f);
            Sight(5.3f,false,"видимость комнаты");
            room.sightAt=_=>(1f,.15f);
            var glass=new RoomSurface {x=2,y=0,width=.8f,height=4,transparentOpening=true};
            var grate=new RoomSurface {x=4,y=0,width=.8f,height=4,transparentOpening=true,shotsPassThrough=true};
            room.platforms=new[]{glass,grate};
            Sight(3.5f,true,"стекло");
            Sight(6,false,"стекло и решётка");
            actor.x=.36f; // Отсчёты на 1,4 и 2,2 м внутри клеток, стекло во второй.
            room.water=RoomWater.Create(new[]{"..~....","..~....","..~...."},.8f);
            Sight(3.5f,true,"вода и стекло в одной клетке");
            room.water=RoomWater.Create(new[]{".~~....",".~~....",".~~...."},.8f);
            Sight(3.5f,false,"вода перед стеклом");
            actor.x=.56f;
            room.water=null;
            var other=new RoomSurface {x=2,y=0,width=.8f,height=4,transparentOpening=true,shotsPassThrough=true};
            room.platforms=new[]{grate,other};
            Sight(6,true,"две решётки");
            room.platforms=new[]{grate,other,new RoomSurface {x=3,y=0,width=.8f,height=4,transparentOpening=true,shotsPassThrough=true}};
            Sight(6,false,"три решётки");
            room.platforms=new[]{grate};
            Sight(8.2f,true,"решётка на пороге");
            Sight(8.21f,false,"решётка и расстояние");
            var magic=new MovementMagic();
            void Reject(float x)
            {
                var before=actor.Position;
                var target=new Vector2(x,y);
                if(magic.Teleport(actor,room,target,true,1) || magic.Teleport(actor,room,target,false,0) ||
                    actor.Position!=before || actor.mana!=100 || actor.teleportCooldown!=0)
                    throw new InvalidOperationException("Запрещённое перемещение или расход маны у "+target);
            }
            Reject(4.4f);
            room.platforms=new[]{glass,new RoomSurface {x=4,y=0,width=.8f,height=4}};
            Reject(6);
            Debug.Log("TeleportSightChecks PASS, дальность, вода, стекло, решётка и занятое место назначения.");
        }
    }
}
