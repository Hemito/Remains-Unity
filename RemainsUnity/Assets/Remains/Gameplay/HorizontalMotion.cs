using Remains.Content;
using UnityEngine;

namespace Remains.Gameplay
{
    // Velocity relaxation in seconds; independent of the original game's tick loop.
    public static class HorizontalMotion
    {
        public static float Step(float velocity,float input,bool grounded,bool sprint,float dt,MovementSettings settings,bool crouched=false,float accelerationTime=-1)
            =>Step(velocity,input,grounded,sprint,dt,settings,crouched,accelerationTime,1f);

        public static float Step(float velocity,float input,bool grounded,bool sprint,float dt,MovementSettings settings,
            bool crouched,float accelerationTime,float runSpeedMultiplier,float walkSpeedMultiplier=1f,float crouchSpeedMultiplier=1f)
        {
            float target=Mathf.Clamp(input,-1,1)*(crouched?settings.crouchSpeed*crouchSpeedMultiplier:
                grounded && sprint?settings.runSpeed*runSpeedMultiplier:settings.walkSpeed*walkSpeedMultiplier);
            bool slowing=Mathf.Abs(target)<.001f || Mathf.Sign(target)==Mathf.Sign(velocity) && Mathf.Abs(velocity)>Mathf.Abs(target);
            float rate=grounded?(slowing?settings.groundBraking:settings.groundAcceleration):
                (slowing?settings.airBraking:settings.airAcceleration);
            float duration=!slowing && accelerationTime>=0?Mathf.Min(dt,accelerationTime):dt;
            return Mathf.MoveTowards(velocity,target,rate*Mathf.Max(0,duration));
        }
    }
}
