using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    public static class TelekinesisFollow
    {
        public const float ResponseRate=8;
        public static (float responseScale,float axisSpeed) Limits(ITelekinesisRule rule,ActorState holder)
        {
            if(rule is not MassLimitedTelekinesisRule || holder is not {player:true})
                return (1f,float.PositiveInfinity);
            var catalog=ProgressionCatalog.Original;
            return (catalog.TelekinesisResponseScale(holder.progression),catalog.TelekinesisAxisSpeed(holder.progression));
        }
        public static Vector2 Displacement(Vector2 origin,Vector2 target,float dt,float responseScale=1f,
            float axisSpeed=float.PositiveInfinity)
        {
            if(dt<=0) return Vector2.zero;
            var delta=(target-origin)*(1-Mathf.Exp(-ResponseRate*responseScale*dt));
            float axisDistance=axisSpeed*dt;
            return new Vector2(Mathf.Clamp(delta.x,-axisDistance,axisDistance),
                Mathf.Clamp(delta.y,-axisDistance,axisDistance));
        }
    }
}
