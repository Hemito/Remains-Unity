using UnityEngine;

namespace Remains.Domain
{
    // UnitZombie.findSuper / superSila, ss 1 and 9. A prepared leap targets a fixed
    // point, while the ordinary perception point keeps following the player.
    public static class ZombieLeap
    {
        public const string Ready="leap-ready",Flying="leap";
        public static bool Enabled(int power)=>power is 1 or 9;

        public static Vector2? Lock(ActorState actor,RoomLayout room,Vector2 point)
        {
            if(point.y-actor.y<=120*RaiderBrain.Px)return point;
            var opening=Opening(actor,room,point);
            return opening-Vector2.up*Anatomy.Movement(actor).height;
        }

        internal static Vector2? Opening(ActorState actor,RoomLayout room,Vector2 point)
        {
            // For a high target try pairs of empty cells under it, then the two pairs
            // on each side. Rects and positions in Unity use a bottom-left origin.
            const float size=40*RaiderBrain.Px;
            var bounds=room.BoundsAt(actor.Position);
            int column=Mathf.FloorToInt((point.x-bounds.xMin)/size);
            int row=Mathf.CeilToInt((point.y-bounds.yMin)/size)-2;
            float y=bounds.yMin+row*size;
            var opening=new MovementHull {width=2*size-.002f,height=size-.002f};
            for(int i=0;i<6;i++)
            {
                float x=bounds.xMin+(column+(i%2==0?-i/2:1+i/2))*size;
                if(x-size<bounds.xMin || x+size>bounds.xMax || y<bounds.yMin)continue;
                if(ActorTerrainMotion.IsClear(room,opening,new Vector2(x,y+.001f)))
                    return new Vector2(x,y);
            }
            return null;
        }

        public static void Launch(RaiderMind mind,RaiderSettings settings,ActorState actor,bool grounded)
        {
            if(!grounded || !mind.leapPoint.HasValue){mind.leapPoint=null;mind.timer=0;return;}
            var delta=mind.leapPoint.Value-actor.Position;
            float step=(settings.zombieSuper==9?40:30)*RaiderBrain.Px;
            mind.timer=Mathf.Min(settings.superFrames,Mathf.FloorToInt(delta.magnitude/step+.5f));
            if(mind.timer<=0){mind.leapPoint=null;return;}
            actor.Velocity=delta.normalized*(step/RaiderBrain.FrameSeconds);
            actor.climbing=false;
            actor.jumpSupportRemaining=0;
        }

        public static string Record(RaiderMind mind,ActorState actor)
        {
            if(!mind.leapPoint.HasValue || mind.state is not (RaiderState.Prepare or RaiderState.Super) ||
                (mind.state==RaiderState.Super && mind.timer<=0))return null;
            var state=actor.creature??=new NpcCreatureState();
            state.directionX=mind.leapPoint.Value.x;
            state.directionY=mind.leapPoint.Value.y;
            state.timer=mind.timer;
            return mind.state==RaiderState.Prepare?Ready:Flying;
        }

        public static void Resume(RaiderMind mind,NpcCreatureState state)
        {
            if(state?.mode is not (Ready or Flying))return;
            mind.state=state.mode==Ready?RaiderState.Prepare:RaiderState.Super;
            mind.timer=(int)state.timer;
            mind.alert=RaiderBrain.MaxAlert;
            mind.point=new Vector2(state.directionX,state.directionY);
            mind.leapPoint=mind.point;
        }

        public static bool Move(ActorState actor,RoomLayout room,float dt)
        {
            if(actor.creature?.mode!=Flying)return false;
            var start=actor.Position;
            var delta=actor.Velocity*dt;
            var end=ActorTerrainMotion.Move(room,Anatomy.Movement(actor),start,delta,false);
            actor.Position=end;
            if(Mathf.Abs(end.x-start.x-delta.x)>.0001f)actor.vx=0;
            if(Mathf.Abs(end.y-start.y-delta.y)>.0001f)actor.vy=0;
            if(Mathf.Abs(actor.vx)>.01f)actor.facing=actor.vx<0?-1:1;
            ActorPose.Select(actor,"jump");
            return true;
        }
    }
}
