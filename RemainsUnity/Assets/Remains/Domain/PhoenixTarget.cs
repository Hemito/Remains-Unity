using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // One read-only target for the NPC brains. Never register a second body, inventory or health pool.
    internal sealed class PhoenixTarget
    {
        const string Kind="companion:phoenix";
        internal const float SightHeight=PhoenixFlight.Size*.6f;
        ActorState view;
        string owner;
        int revision,deaths;
        internal static float AimHeight(ActorState subject,float normal)=>IsBird(subject)?SightHeight:normal;
        internal static bool IsBird(ActorState actor)=>actor?.actorType==Kind;
        internal static string Id(string friend,int call,int life)=>FormattableString.Invariant($"{PhoenixFriendship.Prefix}{call}:{life}:{friend}");

        internal ActorState Read(PhoenixFriendship pet,string level,Vector2 feet)
        {
            if(view==null || owner!=pet.friend || revision!=pet.whistleRevision || deaths!=pet.health.deaths)
            {
                owner=pet.friend;revision=pet.whistleRevision;deaths=pet.health.deaths;
                view=new ActorState {id=Id(owner,revision,deaths),actorType=Kind,anatomy=Kind,connected=true};
            }
            view.level=level;
            view.Position=feet;
            view.health=pet.health.fraction;
            return view;
        }

        // UnitZombie, UnitGutsy and UnitSentinel can hit with their body independently
        // of a weapon. NpcNaturalAttack.Touch generates its own ID for each contact.
        static bool BodyHit(ActorTypeDefinition type)=>type.raider?.bodyHit!=null &&
            (type.behavior==NpcCreatureBehaviours.Zombie || GutsyAttack.Model(type.id) || SentinelAttack.Model(type.id));

        // Unit.findCel: only a hostile hurt by this bird may choose it before the players.
        internal static bool CanAnswer(ActorState actor)
        {
            if(!NpcPost.HostileNpc(actor) || actor.down || actor.health<=0 || ActorPresence.Hidden(actor))return false;
            var type=ActorTypes.Get(actor.actorType);
            return type.combatAi && (BodyHit(type) || type.naturalAttack!=null &&
                type.behavior is not (NpcCreatureBehaviours.Alicorn or NpcCreatureBehaviours.Drone or
                    NpcCreatureBehaviours.Nest or NpcCreatureBehaviours.Slime));
        }

        internal static bool Contact(WorldState world,ActorState source,AttackEvent attack,RoomLayout room,
            Vector2 feet,bool grounded,double now)
        {
            if(!NpcNaturalAttack.IsNatural(attack) || attack.sourcePlayer || !CanAnswer(source) ||
                room==null || string.IsNullOrEmpty(attack.level) || room.LevelId!=attack.level || source.level!=attack.level || source.id!=attack.attacker ||
                source.actorType!=attack.naturalAttackType ||
                PhoenixHealth.Owner(world,attack.level) is not {} player ||
                !PhoenixCompanion.CanFollow(player,room))return false;
            var pet=world.campaign.phoenix;
            string target=Id(pet.friend,pet.whistleRevision,pet.health.deaths);
            if(attack.naturalAttackTarget!=target)return false;
            bool independent=BodyHit(ActorTypes.Get(source.actorType));
            if(independent)
            {
                if(source.target!=target || !Guid.TryParseExact(attack.id,"N",out _) ||
                    attack.id==source.attackId || attack.naturalAttackVariation<-.2f)return false;
            }
            else if(source.attackId!=attack.id || source.target!=target && source.attackTarget!=target)return false;
            string receipt="phoenix-touch:"+attack.id;
            if(world.completedTransactions.Contains(receipt))return false;
            // Consume even a miss. A second packet must never retry it against a different pose.
            world.completedTransactions.Add(receipt);
            world.revision++;
            if(pet.health.contactRemaining>0 || source.burnLevel==source.level && source.burnUntil>now)return false;
            // Unit.attKorp tests overlapping bodies. Reconstruct the attacker's feet at release,
            // not after its next movement packet. The host still checks the intervening room.
            var data=NpcNaturalAttack.Definition(source.actorType);
            var origin=attack.Origin-new Vector2(data.originX*Mathf.Sign(attack.endX-attack.originX),data.originY);
            var hull=Anatomy.Movement(source);
            var bounds=PhoenixHealth.Bounds(feet);
            // An independent touch has no prior wind-up. Its reported body must still
            // intersect the last body known to the host, even if a newer pose arrived.
            if(independent && (Mathf.Abs(origin.x-source.x)>hull.width || Mathf.Abs(origin.y-source.y)>hull.height))return false;
            if(origin.x+hull.width*.5f<bounds.xMin || origin.x-hull.width*.5f>bounds.xMax ||
                origin.y+hull.height<bounds.yMin || origin.y>bounds.yMax ||
                !RoomVisibility.Clear(room,origin+Vector2.up*(hull.height*.5f),feet+Vector2.up*SightHeight))return false;
            pet.health.contactRemaining=PhoenixHealth.ContactDelay;
            if(!independent && attack.naturalAttackVariation==0)
                attack.naturalAttackVariation=NpcNaturalAttack.Variation(1,EquippedArmorProtection.Roll("phoenix-contact",attack.id,target));
            pet.health.Hit(pet,player,attack,grounded:grounded);
            return true;
        }
    }
}
