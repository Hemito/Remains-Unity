using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool HoundProbe=>Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory) &&
            File.Exists(runtime.Options.Report+".hound");

        const string HuntLevel="factory:0",Climber="hound-climb",Runner="hound-rush";

        // Resolve both positions from the actual level on each peer. No coordinates or results pass via files.
        static bool SafeLanding(WorldState world,Vector2 goal)
        {
            foreach(var mine in world.mines)
            {
                if(mine.level!=HuntLevel)continue;
                float clearance=Mathf.Max(4,MineRules.Profile(mine).sensitivity);
                if((mine.Position-goal).sqrMagnitude<clearance*clearance)return false;
            }
            return true;
        }

        static (Vector2 start,Vector2 goal) HoundLadder(WorldState world,RoomLayout room)
        {
            var hull=Anatomy.Movement("hellhound1");
            var pony=Anatomy.Movement("pony");
            foreach(var ladder in room.ladders.OrderBy(l=>l.x).ThenBy(l=>l.bottom))
            {
                float height=ladder.top-ladder.bottom;
                if(height<3 || height>7)continue;
                var start=new Vector2(LadderMotion.Axis(ladder),ladder.bottom);
                if(!ActorTerrainMotion.IsClear(room,hull,start) ||
                    BodyMotion.Sweep(room,hull,start,Vector2.up*height,true,true).BlockedY)continue;
                foreach(float offset in new[]{0f,1f,-1f,1.6f,-1.6f})
                {
                    var goal=new Vector2(start.x+offset,ladder.top);
                    if(ActorTerrainMotion.IsClear(room,pony,goal) && ActorTerrainMotion.SupportedByStaticSurface(room,pony,goal) &&
                        SafeLanding(world,goal) && SafeLanding(world,start))
                        return (start,goal);
                }
            }
            throw new System.InvalidOperationException($"Нет лестницы с площадкой в {room.id}, проверено {room.ladders.Length}");
        }

        static (Vector2 start,Vector2 goal,string id) HoundDoor(WorldState world,RoomLayout room)
        {
            var hull=Anatomy.Movement("hellhound1");
            var pony=Anatomy.Movement("pony");
            foreach(var door in world.doors.Where(d=>d.level==room.id && d.Blocks && !d.trialSealed &&
                d.integrity is {health:>0 and <=5000} && d.height>=hull.height && d.width<2)
                .OrderBy(d=>d.id,System.StringComparer.Ordinal))
            {
                foreach(int dir in new[]{1,-1})
                {
                    var start=new Vector2((dir==1?door.x:door.x+door.width)-dir*3.4f,door.y);
                    var goal=new Vector2((dir==1?door.x+door.width:door.x)+dir*1.6f,door.y);
                    if(!ActorTerrainMotion.IsClear(room,pony,goal) || !ActorTerrainMotion.SupportedByStaticSurface(room,pony,goal))continue;
                    bool clear=true;
                    for(int i=0;i<=10;i++)
                    {
                        var feet=start+Vector2.right*(dir*i*.26f);
                        if(!ActorTerrainMotion.IsClear(room,hull,feet) || !ActorTerrainMotion.SupportedByStaticSurface(room,hull,feet))
                        {clear=false;break;}
                    }
                    if(clear && SafeLanding(world,goal) && SafeLanding(world,start))return (start,goal,door.id);
                }
            }
            throw new System.InvalidOperationException($"Нет прямого разбега к двери в {room.id}, проёмов {world.doors.Count}");
        }

        static bool OnHoundClimb(ActorState actor,string owner,float bottom)
            =>actor is {climbing:true,crouched:true,pose:"climb",vy:>0} && actor.owner==owner &&
              actor.y>bottom+.25f && actor.creature?.hound is {jump:>0,pursuit:0};

        static bool BrokenByHound(DoorState door)=>door is {Destroyed:true} &&
            door.integrity.resolvedAttacks.Count(id=>id.StartsWith("hound:",System.StringComparison.Ordinal))==1;

        string ReleaseHound(ActorState guest,string id,Vector2 start,bool downward=false)
        {
            var session=runtime.Session;
            var actor=CreatureCatalog.Load().Require("hellhound1").spawn.Create(
                new TrainingPlacement {id=id,type="hellhound1",x=start.x,y=start.y,facing=guest.x<start.x?-1:1},guest.level);
            // Изолируем погоню и пролом. Укус первой гончей иначе может настичь игрока на переносе.
            actor.attackCooldown=60;
            actor.owner=guest.owner;
            actor.target=guest.id;
            actor.perception=new NpcPerceptionMemory {hasKnownPosition=true,knownX=guest.x,knownY=guest.y,remainingSeconds=4};
            actor.creature=new NpcCreatureState {mode=NpcCreatureController.Running,
                hound=new HellhoundTimers {jump=2,pursuit=HellhoundTimers.GripDelay}};
            if(id==Runner || downward)actor.health*=.25f;
            if(downward)actor.vy=-9;
            Require(actor.owner!=session.LocalOwner && actor.owner!=null,"Гончая должна принадлежать гостю.");
            var world=session.ServerWorld;
            world.actors.Add(actor);
            WorldChanges.Mark(world,actor);
            session.CommitWorld();
            return actor.id;
        }

        IEnumerator HostHunt()
        {
            var session=runtime.Session;
            ActorState Guest()=>session.ServerWorld.actors.Single(a=>a.player && a.character=="pony-guest");
            evidence.stage="hound-factory";
            deadline=Time.unscaledTime+130;
            yield return Until(()=>Guest().level==HuntLevel);
            var room=session.CurrentServerInteractionRoom(HuntLevel);
            var ladder=HoundLadder(session.ServerWorld,room);
            var door=HoundDoor(session.ServerWorld,room);
            Debug.Log($"HoundPair host ladder {ladder}, door {door}");
            evidence.stage="hound-host-climb";
            yield return Until(()=>Vector2.Distance(Guest().Position,ladder.goal)<.3f);
            string first=ReleaseHound(Guest(),Climber,ladder.start);
            yield return Until(()=>OnHoundClimb(session.ServerWorld.Find(first),Guest().owner,ladder.start.y));
            Debug.Log($"HoundClimbPair PASS {first}, хозяин получил подъём от {Guest().owner}");
            evidence.stage="hound-host-rush";
            yield return Until(()=>Vector2.Distance(Guest().Position,door.goal)<.3f);
            Require(!Guest().down,"Игрок потерял сознание по пути к двери "+door.id);
            string second=ReleaseHound(Guest(),Runner,door.start);
            yield return Until(()=>BrokenByHound(session.ServerWorld.FindDoor(door.id)));
            evidence.stage="hound-host-cross";
            var opening=session.ServerWorld.FindDoor(door.id).Bounds;
            yield return Until(()=>door.start.x<door.goal.x?session.ServerWorld.Find(second).x>opening.xMax:
                session.ServerWorld.Find(second).x<opening.xMin);
            var runner=session.ServerWorld.Find(second);
            Require(runner.owner==Guest().owner,"Пролом выполнил не гость.");
            Debug.Log($"HoundBreachPair PASS {door.id}, {second}, {runner.owner}");
        }

        IEnumerator GuestHunt()
        {
            var session=runtime.Session;
            deadline=Time.unscaledTime+130;
            void Place(Vector2 point)
            {
                var actor=session.LocalActor;
                actor.Position=point;actor.Velocity=Vector2.zero;actor.revision++;
                runtime.WorldCamera.transform.position=new Vector3(point.x,point.y+1,-10);
                session.PublishActor(actor);
                session.PublishPose(actor);
            }
            evidence.stage="hound-map";
            var map=session.Travel.Find("original:hub:worldMap","hub");
            Place(map.Arrival);
            yield return new WaitForSecondsRealtime(.4f);
            session.Travel.RequestFactory(map.id,0);
            yield return Until(()=>session.LocalActor?.level==HuntLevel && !runtime.Hud.RoomPresentationPending && !session.Travel.Pending);
            var room=runtime.Geometry.Get(HuntLevel);
            var ladder=HoundLadder(session.World,room);
            var door=HoundDoor(session.World,room);
            Debug.Log($"HoundPair guest ladder {ladder}, door {door}");
            evidence.stage="hound-guest-climb";
            Place(ladder.goal);
            yield return Until(()=>session.World.Find(HuntLevel+":"+Climber)?.owner==session.LocalOwner);
            var input=runtime.CommandSource;
            try
            {
                runtime.CommandSource=()=>
                {
                    var player=session.LocalActor;
                    if(player!=null && !player.down)player.health=PlayerRadiation.HealthLimit(player);
                    return new PlayerCommand();
                };
                yield return Until(()=>OnHoundClimb(session.World.Find(HuntLevel+":"+Climber),session.LocalOwner,ladder.start.y));
                yield return new WaitForSecondsRealtime(.5f);
                evidence.stage="hound-guest-rush";
                Place(door.goal);
                yield return Until(()=>session.LocalActor.down || BrokenByHound(session.World.FindDoor(door.id)));
                Require(!session.LocalActor.down,"Игрок потерял сознание у двери "+door.id);
                var opening=session.World.FindDoor(door.id);
                bool Crossed()
                {
                    var runner=session.World.Find(HuntLevel+":"+Runner);
                    return runner!=null && runner.owner==session.LocalOwner &&
                        (door.start.x<door.goal.x?runner.x>opening.Bounds.xMax:runner.x<opening.Bounds.xMin);
                }
                yield return Until(Crossed);
                session.PublishPose(session.World.Find(HuntLevel+":"+Runner),final:true);
                Debug.Log($"HoundCrossPair PASS {door.id}, гость пересёк проём после ответа хоста");
            }
            finally{runtime.CommandSource=input;}
            houndDoorId=door.id;
            houndCrossedRight=door.start.x<door.goal.x;
        }
        string houndDoorId;
        bool houndCrossedRight;
    }
}
