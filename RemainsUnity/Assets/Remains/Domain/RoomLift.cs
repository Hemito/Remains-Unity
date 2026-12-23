using System;
using UnityEngine;

namespace Remains.Domain
{
    // Geometry belongs to the room. Each manual toggle contributes its own persisted bit.
    // The parity of presses controls all shafts in the group, including those initially on.
    public sealed class RoomLift
    {
        public readonly Rect Bounds;
        public readonly float Gravity;
        public readonly string SwitchId;
        public readonly bool InitiallyOn;
        private MechanismButtonState control;
        private MechanismButtonState[] toggles;
        public bool Active
        {
            get
            {
                if(SwitchId==null)return InitiallyOn;
                if(control==null || control.removed)return false;
                bool active=InitiallyOn ^ control.pressed;
                if(toggles!=null)
                    foreach(var toggle in toggles)
                        active^=toggle.pressed;
                return active;
            }
        }

        public RoomLift(Rect bounds,float gravity,string switchId,bool initiallyOn)
        {
            if(bounds.width<=0 || bounds.height<=0 || !float.IsFinite(gravity) || gravity==0)
                throw new ArgumentException($"Некорректный подъёмник {switchId}, {bounds}, grav={gravity}.");
            Bounds=bounds;Gravity=gravity;SwitchId=switchId;InitiallyOn=initiallyOn;
        }

        public RoomLift Copy()=>new RoomLift(Bounds,Gravity,SwitchId,InitiallyOn);

        public void Bind(WorldState world,string level)
        {
            if(SwitchId==null)return;
            control=world.mechanismButtons.Find(b=>b.level==level && b.id==SwitchId && b.trial?.action is "lift" or "liftOn");
            if(control==null)throw new InvalidOperationException($"Подъёмник {level}: нет переключателя {SwitchId}.");
            toggles=control.trial.action=="lift"?world.mechanismButtons.FindAll(b=>b!=control && b.level==level &&
                b.roomId==control.roomId && b.groupId==control.groupId && b.trial?.action=="lift").ToArray():null;
        }
    }
}
