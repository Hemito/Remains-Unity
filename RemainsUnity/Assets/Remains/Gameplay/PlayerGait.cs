using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    public static class PlayerGait
    {
        public static string GroundPose(ActorState actor,bool sprint,MovementSettings settings,float runScale,float walkScale,bool trot=false)
        {
            if(!ActorTerrainMotion.GroundStride(actor)) return "idle";
            if(trot) return "trot";
            // UnitPlayer selects the forward gallop by attainable speed, including encumbrance.
            bool gallop=sprint && (!actor.player || (actor.vx*actor.facing>0 &&
                settings.runSpeed*runScale>1.6f*settings.walkSpeed*walkScale));
            return gallop?"run":"walk";
        }

        public static void Advance(ActorState actor,float dt,MovementSettings settings)
        {
            // Animation and hoof contacts share poseTime. Never accelerate an action or a passive body.
            if(actor.player && actor.pose is ("walk" or "run") && !ActorSessionRules.IsPassive(actor))
            {
                float reference=actor.pose=="run"?settings.runSpeed:settings.walkSpeed;
                dt*=Mathf.Abs(actor.vx)/reference;
            }
            ActorPose.Advance(actor,dt);
        }
    }
}
