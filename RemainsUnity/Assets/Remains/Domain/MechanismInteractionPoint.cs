using UnityEngine;

namespace Remains.Domain
{
    public readonly struct MechanismInteractionPoint
    {
        public readonly MechanismButtonState Button;
        public readonly FactoryPanel Panel;
        public MechanismInteractionPoint(FactoryPanel panel)
        {Button=null;Panel=panel;Bounds=panel.area;Radius=2;}
        public readonly Rect Bounds;
        public readonly float Radius;
        public MechanismInteractionPoint(MechanismButtonState button,Rect bounds,float radius)
        {Panel=null;Button=button;Bounds=bounds;Radius=radius;}
    }
}
