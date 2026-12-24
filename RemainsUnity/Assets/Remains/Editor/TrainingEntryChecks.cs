using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    internal static class TrainingEntryChecks
    {
        internal static void Run(WorldState world,string level,RoomLayout room)
        {
            var floor=TravelLanding.Preview(world,level,room);
            var group=new List<ActorState>();
            var origin=new Vector2(room.spawnX,room.spawnY);
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException($"Вход в {level} у {origin}. {detail}");
            }
            if(level=="begin")
            {
                foreach(string id in new[]{"introWakeLamp001","introJumpLamp001","introClimbLamp01","introExitLamp001"})
                {
                    var lamp=world.lamps.Find(l=>l.id=="begin:0,0:"+id);
                    Check(lamp!=null && !lamp.broken,"Нет рабочей лампы "+id);
                    if(id=="introWakeLamp001")
                    {
                        var head=origin+Vector2.up;
                        Check(Vector2.Distance(head,lamp.Bounds.center)<5 &&
                            RoomVisibility.Clear(floor,head,lamp.Bounds.center),"Лампа скрыта от точки пробуждения "+lamp.Bounds);
                    }
                }
                Debug.Log("TunnelLighting PASS, четыре лампы и видимость от точки пробуждения.");
            }
            ActorState Spawn(int index)
            {
                var player=new ActorState {id="entry-"+index,player=true,connected=true,health=100};
                CharacterPlacement.SpawnInTraining(world,player,level,room);
                return player;
            }
            try
            {
                for(int i=0;i<4;i++)
                {
                    var player=Spawn(i);
                    var hull=Anatomy.Movement(player);
                    Check(i>0 || player.Position==origin,"Первый игрок сместился.");
                    Check(player.y==origin.y && ActorTerrainMotion.IsClear(floor,hull,player.Position) &&
                        ActorTerrainMotion.SupportedByStaticSurface(floor,hull,player.Position) &&
                        RoomSupport.IsSupported(floor,player.Position),"Нет опоры у "+player.Position);
                    foreach(var other in group)
                        Check(Mathf.Abs(other.x-player.x)>=(level=="begin"?2.4f:.74f),
                            $"Наложение участников {player.Position} и {other.Position}");
                    group.Add(player);
                    world.actors.Add(player);
                }
                Debug.Log($"TrainingEntry PASS {level}, позиции "+string.Join(", ",group.ConvertAll(p=>p.Position.ToString("F2"))));
                var released=group[1].Position;
                group[1].x+=20;
                Check(Spawn(4).Position==released,"Не занято освободившееся место.");
            }
            finally
            {
                foreach(var player in group)world.actors.Remove(player);
            }
        }
    }
}
