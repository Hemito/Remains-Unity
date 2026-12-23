using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // UnitHellhound.control/checkStairs. Ищем опору у лап, когда цель на другой высоте.
    public static class HellhoundClimb
    {
        public static bool Step(ActorState actor,HellhoundTimers timers,CreatureMotionSettings motion,
            RoomLayout room,ActorState target,Vector2? known,float dt)
        {
            if(known.HasValue && !CurseEffects.Fettered(actor))
            {
                if(actor.climbing || timers.pursuit>=HellhoundTimers.GripDelay)
                {
                    float center=known.Value.y+(target==null?0:Anatomy.Movement(target).height*.5f);
                    float above=center-actor.y-Anatomy.Movement(actor).height;
                    int direction=actor.climbing
                        ?(actor.vy>0?(center>actor.y?1:0):(above<-.8f?-1:0))
                        :(above>.8f?1:above<-.8f?-1:0);
                    if(direction!=0 && Move(actor,motion,room,known.Value.x,direction,dt))
                    {
                        timers.pursuit=0;
                        return true;
                    }
                }
                timers.pursuit=Mathf.Min(HellhoundTimers.GripDelay,timers.pursuit+dt);
            }
            actor.climbing=false;
            if(actor.crouched && ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor.anatomy),actor.Position))
                actor.crouched=false;
            return false;
        }

        static bool Move(ActorState actor,CreatureMotionSettings motion,RoomLayout room,float goalX,int direction,float dt)
        {
            var hull=Anatomy.Crouching(actor.anatomy);
            var feet=actor.Position;
            if(direction<0 && !ActorTerrainMotion.IsClear(room,hull,feet+Vector2.down*.04f))return false;
            var ladder=LadderMotion.Select(room.ladders,feet.x,feet.y,actor.climbing,null);
            int face=actor.facing;
            float dx=0;
            if(ladder!=null && (direction>0?feet.y<ladder.top:feet.y>ladder.bottom))
            {
                face=(int)ladder.facing;
                dx=Mathf.MoveTowards(feet.x,LadderMotion.Axis(ladder),motion.runSpeed*dt)-feet.x;
            }
            else
            {
                if(!actor.climbing && Mathf.Abs(goalX-feet.x)>.35f)face=goalX>feet.x?1:-1;
                float sample=feet.y+(direction<0 && !actor.climbing?-.04f:.02f);
                if(!Wall(room,feet.x+face*hull.width*.5f,sample,face))return false;
            }
            float speed=motion.runSpeed*.6f;
            float vy=Mathf.MoveTowards(actor.climbing?actor.vy:0,direction*speed,speed*10*dt);
            var sweep=BodyMotion.Sweep(room,hull,feet,new Vector2(dx,vy*dt),true,true);
            if(sweep.BlockedX || sweep.BlockedY)return false;
            actor.Position=sweep.Feet;
            actor.facing=face;
            actor.climbing=actor.crouched=true;
            actor.Velocity=new Vector2(0,vy);
            ActorPose.Select(actor,"climb");
            return true;
        }

        static bool Wall(RoomLayout room,float x,float y,int face)
        {
            const float reach=.04f;
            foreach(var wall in RoomSurfaces.NearStatic(room,new Rect(x-reach,y-.01f,reach*2,.02f)))
            {
                if(wall.oneWay || wall.slopeDirection!=0 || y<wall.y || y>=wall.y+wall.height)continue;
                float edge=face>0?wall.x:wall.x+wall.width;
                if(Mathf.Abs(x-edge)<=reach)return true;
            }
            return false;
        }
    }
}
