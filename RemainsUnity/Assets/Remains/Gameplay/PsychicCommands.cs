using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // Local control, like the mouse. Duration and status are part of the shared actor profile.
    public sealed class PsychicCommands
    {
        readonly System.Random random;
        bool firing,active;
        string level,actorId;
        double remainder;
        Vector2 aim;
        public PsychicCommands(System.Random random)=>this.random=random;

        public void Step(ActorState actor,RoomLayout room,ref PlayerCommand command,float dt,bool pointerFree)
        {
            bool invert=false,voices=false;
            int panic=0;
            if(actor.progression?.stimulants is { } state)
                foreach(var effect in state.effects)
                {
                    invert|=effect.id=="disorient";
                    voices|=effect.id=="vote";
                    if(effect.id=="horror")panic++;
                }
            if(invert)command.movement.x=-command.movement.x;
            if(panic>0 && Stimulants.Add(actor.progression,"runForever")>0)
            {
                command.sprint=true;
                command.careful=false;
                command.movement=new Vector2(actor.facing<0 || command.movement.x<0?-1:1,0);
            }
            if(!voices){active=false;return;}
            if(!active || actorId!=actor.id || level!=actor.level)
            {
                actorId=actor.id;
                level=actor.level;
                aim=command.hasAim?command.aim:actor.Position+new Vector2(actor.facing,1);
                active=firing=true;
                remainder=0;
            }
            remainder+=dt*30;
            while(remainder>=1)
            {
                remainder--;
                if(random.NextDouble()<.1)firing=!firing;
                if(random.NextDouble()<.05)
                {
                    var bounds=room.BoundsAt(actor.Position);
                    aim=bounds.min+Vector2.Scale(bounds.size,new Vector2((float)random.NextDouble(),(float)random.NextDouble()));
                }
            }
            command.reload=command.strike=command.grenade=command.telekinesis=command.tossHeld=false;
            command.weapon=command.weaponItem=command.weaponShortcut=null;
            command.wheel=command.itemStep=0;
            if(!pointerFree)return;
            command.aim=aim;
            command.hasAim=true;
            command.fire|=firing;
        }
    }
}
