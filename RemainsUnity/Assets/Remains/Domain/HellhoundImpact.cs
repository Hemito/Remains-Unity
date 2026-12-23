using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitHellhound.control, Unit.destroyWall, Location.hitTile. A charge damages
    // the touched faces only. It never grants passage through an intact surface.
    internal static class HellhoundImpact
    {
        internal static float Force(ActorState actor,ActorState target,float feetY)
        {
            if(actor.perception is not {hasKnownPosition:true} memory)return 0;
            float aim=memory.knownY;
            if(target!=null && target.level==actor.level)aim+=Anatomy.Movement(target).height*.5f;
            if(!(Mathf.Abs(aim-feetY-Anatomy.Movement(actor).height)<80f/50))return 0;
            float maximum=actor.factoryEnemy?.maxHealth??CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth;
            // Compare two stored single-precision values. Mono can keep an inline product
            // wider than health, losing the inclusive boundary (e.g. 1191 * .3f).
            return actor.health.CompareTo(maximum*.3f)<=0?5000:1000;
        }
    }
}
