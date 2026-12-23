using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // Incapacitation removes input, not momentum, gravity or terrain contacts.
    public static class PassiveActorMotion
    {
        public static void Step(ActorState actor,RoomLayout room,float dt,MovementSettings settings,PassengerMotionState passenger=null)
        {
            if(dt<=0 || !ActorSessionRules.IsPassive(actor) || MachineDestruction.Pending(actor)) return;
            if(actor.id==CampaignFinal.ShipId)
            {
                ThunderFlight.HoldWreck(actor);
                return;
            }
            if(actor.actorType==DroneCombat.Escort)DroneCombat.RestoreEscort(actor);
            actor.climbing=false;actor.jumpSupportRemaining=0;
            ActorPose.Select(actor,"down");
            var hull=Anatomy.Movement(actor);
            actor.Position=PassengerMotion.Carry(room,hull,actor.Position,dt,passenger,actor.vy<=0 && !ActorHoldRules.Active(actor));
            var previous=actor.Position;
            bool grounded=ActorTerrainMotion.Supported(room,hull,previous);
            actor.vx=HorizontalMotion.Step(actor.vx,0,grounded,false,dt,settings);
            float vertical=room.WaterAt(previous,hull.height)==WaterDepth.Swimming?
                SwimmingMotion.Vertical(actor,0,false,dt,settings,1):VerticalMotion.Step(actor,false,false,dt,settings,room.GravityAt(previous+Vector2.up*(hull.height*.25f)));
            var delta=new Vector2(actor.vx*dt,vertical);
            var sweep=BodyMotion.Sweep(room,hull,previous,delta,false,true);
            // A disabled escort no longer ticks FlyerMotion. The same applies
            // to pilots who lose control while still above the flight deck.
            if(actor.creature?.drone?.airWing is {} wing)
                actor.Position=wing.Constrain(sweep.Feet,hull);
            else if(actor.player && actor.level=="thunder" && room.IsOpenSkyAt(previous))
                actor.Position=BodyMotion.Confine(room.BoundsAt(previous),hull,sweep.Feet);
            else actor.Position=sweep.Feet;
            BodyMotion.ResolveActor(actor,sweep,previous,delta);
        }
    }
}
