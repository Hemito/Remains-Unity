using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Presentation
{
    // Local presentation only. The weapon, facing and hitboxes keep their own targets.
    internal struct PonyHeadLook
    {
        // Registration of head/morda in the canonical idle rig, in mesh coordinates.
        private static readonly Vector3 Pivot=new(.23741795f,1.0468768f,0);
        private const float DegreesPerMetre=(float)RoomSpriteLayout.SourcePixelsPerMeter/10f;
        private float target,fastSeconds;
        public float Pitch {get;private set;}

        public void Advance(float? cursorHeight,bool hiding,float seconds)
        {
            if(!cursorHeight.HasValue) {this=default;return;}
            if(seconds<=0)return;
            float next=hiding?25f:Mathf.Clamp(cursorHeight.Value*DegreesPerMetre,-85,85);
            if(Mathf.Abs(next-target)>1)fastSeconds=1f/30;
            target=next;
            // Original 30 Hz response: close 1/3 of the gap on movement, 1/6 at rest.
            float fast=Mathf.Min(seconds,fastSeconds);
            fastSeconds-=fast;
            float remaining=Mathf.Pow(2f/3,fast*30)*Mathf.Pow(5f/6,(seconds-fast)*30);
            Pitch=Mathf.Clamp(Mathf.Abs(target-Pitch)<=1?target:target+(Pitch-target)*remaining,-35,55);
        }

        public static void Apply(Transform inner,Quaternion pose,float pitch)
        {
            var tilt=Quaternion.AngleAxis(pitch,Vector3.forward);
            inner.SetLocalPositionAndRotation(pose*(Pivot-tilt*Pivot),pose*tilt);
        }
    }
}
