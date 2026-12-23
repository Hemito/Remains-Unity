using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitAlicorn: spellPower=2. Spell.cast_blast measures from feet to centre, without a line trace.
    internal static class GuardBlast
    {
        const float Radius=500f/(float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
        const int Strength=20*2;

        public static bool Apply(ActorState guard,ActorState player,Rect room,string attack)
        {
            if(player is not {player:true,connected:true,down:false,health:>0} || player.level!=guard.level ||
                !room.Contains(player.Position))return false;
            var delta=player.Position+Vector2.up*(Anatomy.Movement(player).height*.5f)-guard.Position;
            float distance=delta.magnitude;
            if(distance>Radius)return false;
            var type=ActorTypes.Get(player.actorType);
            if(type.bodyMassKg<=0 || NpcCreatureBehaviours.Immobile(type.behavior))return false;
            float Roll(string label)=>(float)EquippedArmorProtection.Roll(label,attack,player.id);
            float speed=Strength*(1-distance/Radius)*(.8f+.4f*Roll("guard-impulse-v1"))*
                CampaignSuit.Factor(player,"knocked")*PropImpactRules.KgPerOriginalMass/type.bodyMassKg;
            player.Velocity=delta.normalized*(Mathf.Min(Strength,speed)*PropImpactRules.MetresPerOriginalVelocity);
            player.stunRemaining+=Mathf.Min(Strength-1,Mathf.FloorToInt(Strength*Roll("guard-stun-v1")))/30f;
            player.climbing=false;
            player.jumpSupportRemaining=0;
            // Publish through the throw barrier so older owner motion cannot undo the impulse.
            player.throwEpoch=++player.holdEpoch;
            player.revision++;
            return true;
        }
    }
}
