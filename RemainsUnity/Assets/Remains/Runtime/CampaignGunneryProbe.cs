using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    // Diagnostic only. Find a firing position on foot or in flight, then verify actual muzzle,
    // ballistic segments, cover and competing contacts before using the normal gun.
    internal static class CampaignGunneryProbe
    {
        private static readonly UniformAngularShotDirectionRule Spread=new();

        // Original deck route in rooms_thunder, shared by the deterministic and player probes.
        internal static IEnumerable<Vector2> Deck(float panelX)
        {
            yield return new Vector2(108.8f,45.6f);
            yield return new Vector2(108.8f,32.8f);
            yield return new Vector2(80,26.4f);
            yield return new Vector2(108.8f,20);
            yield return new Vector2(80,7.2f);
            yield return new Vector2(panelX,7.2f);
        }

        internal static bool Reached(ActorState pilot,Vector2 goal)=>
            Mathf.Abs(pilot.x-goal.x)<.17f && Mathf.Abs(pilot.y-goal.y)<.08f && Mathf.Abs(pilot.vx)<.35f;

        internal static PlayerCommand Walk(ActorState pilot,RoomLayout room,Vector2 goal)
        {
            float dx=goal.x-pilot.x;
            bool stop=Mathf.Abs(dx)<.15f;
            bool drop=stop && Mathf.Abs(pilot.vx)<.35f && pilot.y>goal.y+.4f &&
                ActorTerrainMotion.CanDrop(room,Anatomy.Movement(pilot),pilot.Position);
            return new PlayerCommand{movement=new Vector2(stop?0:Mathf.Clamp(dx,-1,1),drop?-1:0),jump=drop};
        }

        internal static Vector2 Steer(ActorState pilot,Vector2 station)
        {
            var thrust=(station-pilot.Position)*1.8f-pilot.Velocity*.28f;
            return new Vector2(Mathf.Clamp(thrust.x,-1,1),Mathf.Clamp(thrust.y,-1,1));
        }

        internal static Vector2 Aim(ActorState target)
        {
            if(ThunderFlight.Of(target) is {} ship)
            {
                var visible=ship.VisibleHull(target);
                return visible.width>0 && visible.height>0?visible.center:ThunderFlight.Center(target);
            }
            return target.BodyPosition+Vector2.up*(Anatomy.Movement(target).height*.5f);
        }

        internal static (Vector2 position,Vector2 aim) Station(RoomLayout room,ActorState pilot,
            ActorState target,IReadOnlyList<ActorState> actors)
        {
            var hull=Anatomy.Movement(target);
            var pony=Anatomy.Movement(pilot);
            var shooter=pilot.Copy();
            var center=target.BodyPosition;
            if(target.id==CampaignFinal.CoreId)
            {
                Vector2 aim=center+Vector2.up*(hull.height*.5f);
                if(Trace(room,shooter,target,actors,aim,"entrance",.5f,.5f)==null)
                    throw new InvalidOperationException($"Нет траектории от входа {pilot.Position} до реактора {aim}.");
                return (pilot.Position,aim);
            }
            int examined=0;
            if(target.id==CampaignFinal.ShipId && CampaignSuit.Active(pilot))
            {
                var sky=room.BoundsAt(new Vector2(room.spawnX,room.spawnY));
                center=sky.center-Vector2.up*4;
                foreach(float dx in new[]{0f,4f,-4f,8f,-8f,16f,-16f,17f,-17f})
                for(float gap=3.5f;gap<=12;gap+=.5f)
                {
                    Vector2 point=center+new Vector2(dx,-gap);
                    if(!ActorTerrainMotion.IsClear(room,pony,point) || room.IsLevitationDisabledAt(point) ||
                        ActorTerrainMotion.SupportedByStaticSurface(room,pony,point))continue;
                    shooter.Position=point;
                    var flight=new MovementController(room);
                    flight.Step(shooter,Vector2.zero,true,1f/30);
                    flight.Step(shooter,Vector2.zero,false,1f/30);
                    if(Vector2.Distance(shooter.Position,point)>.001f || shooter.vy!=0)continue;
                    examined++;
                    return(point,Aim(target));
                }
            }
            for(int gap=6;gap<=20;gap+=2)
            foreach(int sign in new[]{-1,1})
            {
                float x=center.x+sign*(hull.width*.5f+gap);
                for(float y=center.y-12;y<=center.y+hull.height+3;y+=.8f)
                {
                    var point=new Vector2(x,y);
                    if(!ActorTerrainMotion.IsClear(room,pony,point))continue;
                    point=ActorTerrainMotion.Move(room,pony,point,Vector2.down*1f,false,bodyTops:false);
                    if(!ActorTerrainMotion.SupportedByStaticSurface(room,pony,point))continue;
                    examined++;
                    shooter.Position=point;
                    foreach(float height in new[]{.5f,.25f,.75f,.125f})
                    {
                        Vector2 aim=center+Vector2.up*(height*hull.height);
                        if(Trace(room,shooter,target,actors,aim,"aim",.5f,.5f)!=null)
                            return (point,aim);
                    }
                }
            }
            throw new InvalidOperationException($"Нет позиции для стрельбы по {target.id} в {center}, проверено {examined}, корпус {hull.width} × {hull.height}, границы {room.left}..{room.right}, {room.bottom}..{room.top}.");
        }

        internal static AttackEvent Trace(RoomLayout room,ActorState shooter,ActorState target,
            IReadOnlyList<ActorState> actors,Vector2 aim,string id,float speed,float direction,ThunderHullTrace trace=null)
        {
            var weapon=WeaponCatalog.Get(shooter.weapon);
            WeaponPose.Aim(shooter,aim,room);
            Vector2 origin=WeaponPose.Muzzle(shooter);
            if(ShotObstacles.FirstContact(room,WeaponPose.RangedAnchor(shooter),origin).HasValue)return null;
            var end=origin+WeaponPose.Direction(shooter)*weapon.range;
            var hit=new AttackEvent {id=id,attacker=shooter.id,sourcePlayer=true,level=room.id,weapon=weapon.id,
                originX=origin.x,originY=origin.y,endX=end.x,endY=end.y,
                progressionDamageMultiplier=ProgressionCatalog.Original.ActorWeaponMultiplier(shooter,weapon.id)};
            var progression=ProgressionCatalog.Original;
            float multiplier=progression.ProjectileSpeedMultiplier(shooter.progression,weapon.id);
            ProjectileLaunch.PrepareOwnerLaunch(hit,weapon,speed,direction,Spread,
                progression.ShotSpreadMultiplier(shooter.progression,weapon.id),multiplier);
            var path=ProjectileLaunch.Create(hit,weapon,multiplier).Path();
            bool reached=false;
            while(!path.Finished)
                path.Advance(1f/60,(start,finish)=>
                {
                    hit.originX=start.x;hit.originY=start.y;hit.endX=finish.x;hit.endY=finish.y;
                    float? terrain=weapon.stopAtTerrain?ShotObstacles.FirstContact(room,start,finish):null;
                    trace?.Prepare(target,hit,path);
                    var contacts=AttackContacts.Capture(actors,hit,false,weapon.stopAtFirstActor,terrain??float.PositiveInfinity);
                    foreach(var contact in contacts)
                        if(contact.id==target.id)
                        {
                            reached=true;
                            Anatomy.Contact(target,hit,out float entry);
                            trace?.Finish(hit,entry);
                            return entry;
                        }
                    float? stop=contacts.Count>0 && weapon.stopAtFirstActor?0f:terrain;
                    trace?.Finish(hit,stop??1);
                    return stop;
                });
            return reached?hit:null;
        }
    }
}
