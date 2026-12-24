using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    internal static class StickyGrenades
    {
        internal const string Mercenary="item:mercgr";

        // WThrow.getVel/getRot. Y is upwards in Unity. UnitMerc adds mazil to the weapon deviation.
        internal static GrenadeState Create(ActorState source,ActorState target,string weapon,int sequence,
            float skill,float deviation,float inaccuracy,System.Random random,float? rotation=null,float speedLimit=18,
            Vector2? mount=null,Vector2? aim=null)
        {
            var profile=WeaponCatalog.Get(weapon);
            var origin=mount??(source.Position+Vector2.up*(Anatomy.Movement(source).height*.5f));
            var delta=(aim??(target.Position+Vector2.up*(Anatomy.Movement(target).height*.5f)))-origin;
            float speed=Mathf.Min(speedLimit,(delta.magnitude+delta.y)*3)*skill;
            float angle=(rotation??Mathf.Atan2(delta.y,delta.x))+delta.x*.3f/(speed+.00006f)
                +(float)(random.NextDouble()-.5)*Mathf.Deg2Rad*(deviation/(skill+.01f)+inaccuracy);
            return new GrenadeState {id=source.id+":grenade:"+sequence,weapon=profile.id,attacker=source.id,level=source.level,
                owner=target.owner,generation=1,x=origin.x,y=origin.y,rotationVersion=1,
                vx=Mathf.Cos(angle)*speed,vy=Mathf.Sin(angle)*speed,remaining=profile.grenadeFuseSeconds,
                progressionDamageMultiplier=FactoryEnemyScaling.NaturalDamageFactor(source.factoryEnemy?.enemyLevel??0)*(1+(skill-1)*.5f)};
        }
    }
}
