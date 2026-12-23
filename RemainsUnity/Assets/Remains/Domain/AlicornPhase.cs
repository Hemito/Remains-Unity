using System;
using UnityEngine;

namespace Remains.Domain
{
    // A guard obstructed on the way to its last sighting can pass through an interior wall.
    [Serializable]
    public sealed class AlicornPhase
    {
        public float blocked,fromX,fromY,toX,toY;
        public bool crossing,returning,warned;

        internal bool Move(ActorState actor,AlicornCombat magic,RoomLayout room,Vector2? destination,bool searching,
            float speed,float acceleration,float dt)
        {
            var hull=Anatomy.Movement(actor);
            if(!crossing)
            {
                var delta=destination.HasValue?destination.Value+Vector2.up*(.7f-hull.height*.5f)-actor.Position:Vector2.zero;
                var flight=Vector2.ClampMagnitude(delta*3,speed);
                var contact=FlyerMotion.Step(actor,room,flight,acceleration,dt);
                if(!searching || !destination.HasValue || !(contact.BlockedX || contact.BlockedY))
                {
                    blocked=0;
                    return false;
                }
                blocked+=dt;
                if(blocked+1e-6f<1 || magic.ability<0)return false;
                blocked=0;
                var bounds=room.BoundsAt(actor.Position);
                if(!bounds.Contains(destination.Value))return false;
                var end=destination.Value+Vector2.up*(.7f-hull.height*.5f);
                end.x=Mathf.Clamp(end.x,bounds.xMin+hull.width*.5f,bounds.xMax-hull.width*.5f);
                end.y=Mathf.Clamp(end.y,bounds.yMin,bounds.yMax-hull.height);
                if((end-actor.Position).sqrMagnitude<.0001f)return false;
                fromX=actor.x;fromY=actor.y;toX=end.x;toY=end.y;
                returning=warned=false;
                crossing=true;
                magic.ability=-200;
                return true;
            }
            var goal=returning?new Vector2(fromX,fromY):new Vector2(toX,toY);
            actor.Position=Vector2.MoveTowards(actor.Position,goal,speed*dt);
            actor.Velocity=Vector2.zero;
            if(ActorTerrainMotion.IsClear(room,hull,actor.Position))
            {
                crossing=returning=false;
            }
            else if(actor.Position==goal)
            {
                if(returning && !warned)
                {
                    Debug.LogWarning($"Аликорн {actor.id} зажат на уровне {actor.level}, вход {goal} перекрыт во время перехода.");
                    warned=true;
                }
                returning=!returning;
            }
            return true;
        }
    }
}
