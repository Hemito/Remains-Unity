using System;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class HiddenSafe
    {
        public const string Trial="barahlo",Painting="barahloF2",Safe="barahloF1";
        public string button,crate,box;
        public float dx,dy;
        public int ticks;
        public bool shifted;
        public double? started;

        public bool Blocked(WorldState world,MechanismButtonState control)
        {
            if(control.id!=button || started!=null)return true;
            var body=WorldProps.Find(world,crate);
            if(body==null || body.level!=control.level || !body.hasPhysicalBody)return false;
            return Mathf.Abs(body.x-control.x)<=body.width*.5f &&
                Mathf.Abs(body.Center.y-control.y-control.trial.size*.5f)<=body.height*.5f;
        }

        public void Seal(WorldState world,bool closed)
        {
            if(WorldProps.Find(world,box) is not ContainerState safe)
                throw new InvalidOperationException("Не найден сейф за картиной "+box);
            if(safe.trialSealed==closed)return;
            safe.trialSealed=closed;
            WorldChanges.Mark(world,safe);
        }

        public void Move(WorldState world,MechanismButtonState control,double now)
        {
            if(Blocked(world,control))return;
            if(shifted)Seal(world,true);
            started=now;
            control.pressed=!shifted;
            control.Changed(world);
        }

        public Vector2 Offset(double now)
        {
            float t=started.HasValue?Mathf.Clamp01((float)((now-started.Value)*30/ticks)):0;
            return new Vector2(dx,dy)*(shifted?1-t:t);
        }

        public bool Step(WorldState world,double now)
        {
            if(!started.HasValue || now<started.Value+ticks/30d)return false;
            started=null;
            shifted=!shifted;
            if(shifted)Seal(world,false);
            return true;
        }
    }
}
