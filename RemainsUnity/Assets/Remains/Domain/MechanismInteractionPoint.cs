using UnityEngine;

namespace Remains.Domain
{
    public readonly struct MechanismInteractionPoint
    {
        public readonly MechanismButtonState Button;
        public readonly FactoryPanel Panel;
        public MechanismInteractionPoint(FactoryPanel panel)
        {Button=null;Panel=panel;Bounds=panel.area;Radius=2;clock=null;}
        public readonly Rect Bounds;
        public readonly float Radius;
        readonly System.Func<string,double?> clock;
        public MechanismInteractionPoint(MechanismButtonState button,Rect bounds,float radius,System.Func<string,double?> clock=null)
        {Panel=null;Button=button;Bounds=bounds;Radius=radius;this.clock=clock;}

        public bool TrySample(out Rect bounds,out double elapsed)
        {
            bounds=Bounds;
            elapsed=0;
            if(Button?.trial?.motion is not { } motion)return true;
            if(clock==null)throw new System.InvalidOperationException("Не подключены часы мишени "+Button.id);
            if(clock(Button.level) is not double now)return false;
            elapsed=now;
            bounds.position+=motion.Offset(now);
            return true;
        }
    }
}
