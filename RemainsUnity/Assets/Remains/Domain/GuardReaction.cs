using System;
using Remains.Content;

namespace Remains.Domain
{
    // UnitAlicorn.damage checks a direct hit before the shield, on the victim's owner.
    internal sealed class GuardReaction
    {
        readonly Func<string,ActorState> find;
        readonly Func<string,RoomLayout> geometry;
        readonly Random random;

        public GuardReaction(Func<string,ActorState> find,Func<string,RoomLayout> geometry,Random random)
        {
            this.find=find;
            this.geometry=geometry;
            this.random=random;
        }

        public bool AvoidsDamage(ActorState guard,AttackEvent hit)
        {
            bool purple=guard.actorType=="alicorn1";
            if((!purple && guard.actorType!="alicorn2") || guard.down || guard.health<=0 ||
                guard.attackBusy || !string.IsNullOrEmpty(guard.target) || guard.perception?.hasKnownPosition==true ||
                guard.perception?.securityAlert==true || guard.creature?.holdingField==true ||
                string.IsNullOrEmpty(hit.attacker) || WeaponCatalog.IsExplosive(hit.weapon))return false;
            if(purple && !WeaponCatalog.IsMelee(hit.weapon))return false;
            var shooter=find(hit.attacker);
            if(!purple && (!hit.sourcePlayer || shooter?.player!=true))return false;
            guard.creature??=new NpcCreatureState();
            var magic=guard.creature.alicorn??=new AlicornCombat();
            magic.Initialize(guard,random);
            if(!magic.special || magic.reacted)return false;
            magic.reacted=true;
            if(purple)
            {
                // A receipt for the host. The triggering melee strike still goes through.
                magic.blastContact=hit.id;
                return false;
            }
            // All twenty positions can be blocked. The hit is still spent in the original.
            AlicornBlink.TryMove(guard,shooter,geometry(guard.level),random,true);
            return true;
        }
    }
}
