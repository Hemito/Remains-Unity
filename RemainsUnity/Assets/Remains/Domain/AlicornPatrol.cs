using System;
using UnityEngine;

namespace Remains.Domain
{
    // UnitAlicorn.control, 1.04. Only the calm guard owns this clock. Fighting and
    // searching use AlicornPhase, which may be crossing an obstacle when sight is lost.
    [Serializable]
    public sealed class AlicornPatrol
    {
        public int remaining;
        public bool walking,jumping;
        public double remainder;

        internal bool ValidFor(ActorState actor)=>!actor.player && GuardTelekinesis.Guard(actor) &&
            remaining is >=0 and <=89 && remainder is >=0 and <1 && (!jumping || walking);

        internal static AlicornPatrol Capture(ActorState actor)=>
            !actor.player && actor.creature?.patrol is {} p && GuardTelekinesis.Guard(actor)?p.Copy():null;

        internal static void Apply(ActorState actor,AlicornPatrol sample)
        {
            if(actor.player || !GuardTelekinesis.Guard(actor))return;
            if(sample==null && actor.creature==null)return;
            (actor.creature??=new NpcCreatureState()).patrol=sample?.Copy();
        }
        AlicornPatrol Copy()=>(AlicornPatrol)MemberwiseClone();

        internal void Step(ActorState actor,CreatureMotionSettings motion,RoomLayout room,float elapsed,System.Random random)
        {
            const float dt=1f/30;
            var hull=Anatomy.Movement(actor);
            bool post=room.stationaryWhenCalm?.Contains(actor.id)==true;
            remainder+=(double)elapsed*30;
            while(remainder>=1)
            {
                remainder--;
                bool landed=actor.vy<=0 && ActorTerrainMotion.Supported(room,hull,actor.Position,false);
                if(landed)
                {
                    jumping=false;
                    if(remaining>0)remaining--;
                    else
                    {
                        walking=!post && random.Next(2)==1;
                        if(!walking && !post && actor.actorType=="alicorn1" && random.NextDouble()<.5)
                            actor.creature.alicorn.HideWhileIdle(random);
                        remaining=random.Next(40,90);
                    }
                    if(post)walking=false;
                    if(walking)
                    {
                        // shX > 0.25: over a quarter of the hull projects past the edge.
                        var ahead=actor.Position+Vector2.right*(actor.facing*hull.width*.25f);
                        if(!RoomSupport.IsSupported(room,ahead) && !OnSlope(room,actor.Position,hull))
                        {
                            var beyond=actor.Position+Vector2.right*(actor.facing*1.6f);
                            if(random.NextDouble()<.1 && RoomSupport.IsSupported(room,beyond) &&
                                ActorTerrainMotion.IsClear(room,hull,beyond))
                            {
                                jumping=true;
                                actor.vy=motion.jumpSpeed*.5f;
                            }
                            else actor.facing=-actor.facing;
                        }
                    }
                }
                // Descend onto the first support, including shelves. A guard returning
                // from combat must never keep hovering at its last target's height.
                float horizontal=walking && (landed || jumping)?actor.facing*motion.walkSpeed:0;
                float vertical=landed && !jumping?0:Mathf.MoveTowards(actor.vy,-motion.runSpeed,motion.acceleration*dt);
                var velocity=new Vector2(Mathf.MoveTowards(actor.vx,horizontal,motion.acceleration*dt),vertical);
                var sweep=BodyMotion.Sweep(room,hull,actor.Position,velocity*dt,false,false);
                actor.Position=sweep.Feet;
                actor.Velocity=sweep.StopBlocked(velocity);
                if(sweep.BlockedX && walking && velocity.x*actor.facing>0)actor.facing=-actor.facing;
                bool grounded=actor.vy<=0 && ActorTerrainMotion.Supported(room,hull,actor.Position,false);
                ActorPose.Select(actor,!grounded?"jump":Mathf.Abs(actor.vx)>.6f?"walk":"idle");
            }
        }

        static bool OnSlope(RoomLayout room,Vector2 feet,MovementHull hull)
        {
            foreach(var surface in RoomSurfaces.Near(room,new Rect(feet.x-hull.width*.5f,feet.y-.02f,hull.width,.04f)))
                if(surface.slopeDirection!=0 && Mathf.Abs(feet.y-RoomSupport.Top(surface,feet.x,hull.width))<=RoomSupport.ContactTolerance)return true;
            return false;
        }
    }
}
