using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // UnitFish uses the water at the target, not just its distance to the fish.
    internal static class FishMotion
    {
        public static bool Step(ActorState actor,CreatureMotionSettings motion,NpcCreatureState state,
            ActorState target,Vector2? known,RoomLayout room,float dt,System.Random random)
        {
            float RandomUnit()=>(float)random.NextDouble();
            if(state.swimSpeed<=0)state.swimSpeed=motion.walkSpeed+(RandomUnit()*2-1)*.6f;
            float walk=state.swimSpeed;
            float run=walk*(actor.factoryEnemy?.rolledChampion>0?2.5f:2);
            var hull=Anatomy.Movement(actor);
            bool swimming=room.WaterAt(actor.Position,hull.height)==WaterDepth.Swimming;
            bool chase=known.HasValue && target!=null && target.level==actor.level && !target.down &&
                room.WaterAt(known.Value,Anatomy.Movement(target).height)!=WaterDepth.Dry;
            var center=actor.Position+Vector2.up*hull.height*.5f;
            var delta=chase?known.Value+Vector2.up*Anatomy.Movement(target).height*.5f-center:Vector2.zero;
            if(state.mode=="dash" && state.timer<=0)
            {
                state.mode="run";
                state.timer=random.Next(100,200)/30f;
            }
            if(state.mode!="dash")
            {
                if(chase)
                {
                    if(state.mode=="windup" && state.timer<=0)
                    {
                        state.mode="dash";
                        state.timer=20f/30;
                    }
                    else if(state.mode!="windup")
                    {
                        state.mode=actor.health<HealingRules.NpcHealthLimit(actor)?"run":"chase";
                        if(state.timer<=0)
                        {
                            if(!swimming && delta.sqrMagnitude<7.6f*7.6f && RandomUnit()<.5f)
                            {
                                state.mode="windup";
                                state.timer=20f/30;
                            }
                            else state.timer=random.Next(100,200)/30f;
                        }
                    }
                    var heading=delta.normalized;
                    state.directionX=heading.x;
                    state.directionY=heading.y;
                }
                else if(state.timer<=0 || state.mode is not ("idle" or "swim"))
                {
                    state.mode=RandomUnit()<.5f?"idle":"swim";
                    state.timer=random.Next(40,90)/30f;
                    state.directionX=RandomUnit()<.5f?-1:1;
                    state.directionY=-(RandomUnit()*.2f+.1f);
                }
            }

            var headingNow=new Vector2(state.directionX,state.directionY);
            bool dash=state.mode=="dash";
            if(swimming || dash)
            {
                float speed=state.mode switch {"swim"=>walk*.2f,"chase"=>walk,"run"=>run,"dash"=>run*2.5f,_=>0};
                float force=motion.acceleration*(dash?3:state.mode=="swim"?.2f:1);
                var contact=FlyerMotion.Step(actor,room,headingNow*speed,force,dt);
                if(contact.BlockedX)state.directionX=-state.directionX;
                if(contact.BlockedY)state.directionY=-state.directionY;
            }
            else
            {
                var velocity=actor.Velocity;
                if(ActorTerrainMotion.Supported(room,hull,actor.Position) && velocity.y<=0)
                    velocity=new Vector2((RandomUnit()-.5f)*.5f,RandomUnit())*motion.jumpSpeed;
                velocity.y-=18f*room.GravityAt(center)*dt;
                actor.Velocity=velocity;
                FlyerMotion.Step(actor,room,velocity,0,dt);
            }
            ActorPose.Select(actor,!swimming?"jump":dash?"attack":chase?"run":"idle");
            return dash || chase && state.mode!="windup";
        }
    }
}
