using System;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class EnclaveFlight
    {
        public int delay=30,vertical=-1;
        public float phase,rate;
        public double remainder;
        public bool Step(ActorState actor,CreatureMotionSettings motion,RoomLayout room,ActorState target,
            EnclaveBattle battle,float dt,System.Random random)
        {
            if(battle==null || target==null || target.down || !target.connected || target.level!=actor.level)
            {
                actor.Velocity=Vector2.zero;
                return false;
            }
            if(rate==0){rate=.02f+(float)random.NextDouble()*.1f;phase=(float)random.NextDouble()*10;}
            var area=room.BoundsAt(actor.Position);
            remainder+=dt*30d;
            while(remainder>=1)
            {
                remainder--;
                if(delay>0){delay--;continue;}
                phase+=rate;
                if(actor.y>area.yMax-5)vertical=-1;
                if(actor.y<area.yMax-17)vertical=1;
                float horizontal=actor.x<area.xMin+20?1:actor.x>area.xMin+32?-1:Mathf.Sin(phase)*.5f;
                var speed=actor.Velocity+new Vector2(horizontal,vertical)*(motion.acceleration/30);
                speed.x=Mathf.Clamp(speed.x,-motion.runSpeed,motion.runSpeed);
                speed.y=Mathf.Clamp(speed.y,-motion.runSpeed,motion.runSpeed);
                FlyerMotion.Step(actor,room,speed,motion.acceleration*1.5f,1f/30);
            }
            ActorPose.Select(actor,"jump");
            actor.facing=target.x<actor.x?-1:1;
            return delay==0 && battle.MayFire(EnclaveWing.Number(actor.actorType));
        }
    }
}
