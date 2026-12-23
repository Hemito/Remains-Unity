using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignFlightChecks
    {
        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Полёт в броне. "+context);
        }
        private static void Interior(ActorState pilot)
        {
            var room=new RoomLayout {id=CampaignFinal.Reactor,left=0,right=16,bottom=0,top=8,
                platforms=new[]{new RoomSurface{x=0,y=0,width=16,height=.8f},new RoomSurface{x=8,y=0,width=.8f,height=8}},
                ladders=Array.Empty<RoomLadder>()};
            RoomSurfaces.Prepare(room);
            pilot.level=room.id;
            pilot.Position=new Vector2(4,.8f);
            pilot.mana=100;
            Check(!CampaignFlight.Blink(pilot,room,new Vector2(11,2)) && pilot.mana==100,"Перенос за стену");
            Check(!CampaignFlight.Blink(pilot,room,new Vector2(7.85f,2)) && pilot.mana==100,"Перенос в стену");
            Check(CampaignFlight.Blink(pilot,room,new Vector2(5.6f,1.6f)) && Mathf.Abs(pilot.y-.82f)<.001f,"Перенос внутри комнаты");
            pilot.level="hub";
            Check(!CampaignFlight.Blink(pilot,room,new Vector2(4,2)),"Перенос без брони");
        }

        public static void Run(RoomLayout room,ActorState pilot,Vector2 station)
        {
            const float dt=1f/60;
            Interior(pilot.Copy());
            var origin=new Vector2(room.spawnX,room.spawnY);
            pilot.Position=origin;
            Check(room.IsOpenSkyAt(origin) && room.IsOpenSkyAt(station),"Арена "+origin+" и позиция "+station);
            var flight=new MovementController(room);
            for(int i=0;i<60;i++)flight.Step(pilot,Vector2.zero,i==20,dt);
            Check(pilot.flightActive && Vector2.Distance(origin,pilot.Position)<.001f,"Снижение без команды "+origin+" → "+pilot.Position);
            for(int i=0;i<600;i++)
            {
                var delta=station-pilot.Position;
                var steer=Runtime.CampaignGunneryProbe.Steer(pilot,station);
                flight.Step(pilot,steer,false,dt);
                if(delta.magnitude<.06f && pilot.Velocity.magnitude<.1f)break;
            }
            Check(Vector2.Distance(pilot.Position,station)<.1f,"Маршрут "+origin+" → "+station+", достигнуто "+pilot.Position);
            var center=room.BoundsAt(pilot.Position).center;
            var previous=pilot.Position;
            pilot.mana=49;
            flight.Step(pilot,Vector2.zero,false,dt,teleportCursor:center,suitTeleport:true);
            Check(!flight.SuitTeleported && pilot.mana==49,"Перенос без маны");
            pilot.mana=100;
            flight.Step(pilot,Vector2.zero,false,dt,teleportCursor:center,suitTeleport:true);
            Check(flight.SuitTeleported && Vector2.Distance(pilot.Position,previous)>1 && pilot.mana==50 && pilot.spendingMovementMana,
                "Перенос в центр "+center+", позиция "+pilot.Position+", мана "+pilot.mana);
            Check(!CampaignFlight.Blink(pilot,room,new Vector2(room.right+1,center.y)) && pilot.mana==50,"Выход за границу");
            pilot.progression.skills["lockpick"]=20;
            Check(CampaignFlight.Blink(pilot,room,origin+Vector2.up*2) && pilot.mana==30,"Стоимость при Взломе 5");
            var rules=ProgressionCatalog.Original;
            foreach(var pair in new[]{(0,5f),(2,4f),(5,3.2f),(9,2.5f),(14,2f),(20,1.6f)})
            {
                pilot.progression.skills["tele"]=pair.Item1;
                Check(Mathf.Approximately(rules.SuitRunMana(pilot.progression),pair.Item2),"Расход "+pair.Item1);
            }
            var speed=CampaignFlight.Velocity(pilot,Vector2.right,true,true,2,6,100,1);
            Check(Mathf.Approximately(speed.x,18) && Mathf.Approximately(pilot.mana,25.2f),"Ускорение "+speed+" мана "+pilot.mana);
            var descent=CampaignFlight.Velocity(pilot,Vector2.down,true,true,2,6,63,1f/30);
            Check(Mathf.Approximately(descent.y,-1.05f) && Mathf.Approximately(pilot.mana,25.2f),"Спуск");
            pilot.Velocity=descent;
            Check(Mathf.Approximately(CampaignFlight.Velocity(pilot,Vector2.zero,false,true,2,6,63,1f/30).y,-.945f),"Торможение");
            pilot.Velocity=Vector2.zero;
            pilot.mana=2;
            speed=CampaignFlight.Velocity(pilot,Vector2.right,true,true,2,6,100,1);
            Check(Mathf.Approximately(speed.x,7.8f) && pilot.mana==0,"Порог маны");
            Debug.Log($"CampaignFlight PASS {origin} → {station}, перенос и ускорение");
        }
    }
}
