using System;
using UnityEngine;

namespace Remains.Domain
{
    // Geometry belongs to the room. Only the controlling button's pressed bit belongs to a save.
    public sealed class RoomLift
    {
        public readonly Rect Bounds;
        public readonly float Gravity;
        public readonly string SwitchId;
        public readonly bool InitiallyOn;
        private MechanismButtonState control;
        public bool Active=>SwitchId==null?InitiallyOn:control!=null && !control.removed && (InitiallyOn ^ control.pressed);

        public RoomLift(Rect bounds,float gravity,string switchId,bool initiallyOn)
        {
            if(bounds.width<=0 || bounds.height<=0 || !float.IsFinite(gravity) || gravity>=0)
                throw new ArgumentException($"Некорректный подъёмник {switchId}, {bounds}, grav={gravity}.");
            Bounds=bounds;Gravity=gravity;SwitchId=switchId;InitiallyOn=initiallyOn;
        }

        public RoomLift Copy()=>new RoomLift(Bounds,Gravity,SwitchId,InitiallyOn);

        public void Bind(WorldState world,string level)
        {
            if(SwitchId==null)return;
            control=world.mechanismButtons.Find(b=>b.level==level && b.id==SwitchId && b.trial?.action=="lift");
            if(control==null)throw new InvalidOperationException($"Подъёмник {level}: нет переключателя {SwitchId}.");
        }
    }
}
