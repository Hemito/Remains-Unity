using Remains.Content;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Domain
{
    // UnitPlayer.t_nogas and t_raddam. One accumulator per local player, never per overlapping cloud.
    public sealed class PinkCloudExposure
    {
        FactoryRoomPlacement location;
        int protection,ticks;
        double remainder;
        float pending;
        public float Advance(PinkCloudField field,ActorState actor,float elapsed,bool revived)
        {
            if(field==null || actor.down)
            {
                location=null;pending=0;ticks=0;remainder=0;
                return 0;
            }
            var room=field.RoomAt(actor.Position);
            if(room!=location)
            {
                location=room;
                protection=90;
            }
            if(revived)protection=250;
            remainder+=elapsed*30;
            int frames=(int)remainder;
            if(frames==0)return 0;
            remainder-=frames;
            float amount=0;
            float strength=field.Dose(room,actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.75f));
            while(frames>0)
            {
                int step=Mathf.Min(frames,31-ticks);
                int covered=Mathf.Min(step,protection);
                protection-=covered;
                pending+=(step-covered)*strength;
                ticks+=step;
                frames-=step;
                if(ticks==31)
                {
                    amount+=pending/30;
                    ticks=0;pending=0;
                }
            }
            return amount;
        }
    }
}
