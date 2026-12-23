using System;
using System.IO;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // UnitPet.setLevel keeps the fraction when the owner's level changes.
    [Serializable]
    public sealed class PhoenixHealth
    {
        internal const int RevivalSeconds=30; // Pers.setGlobalDif(2), the current campaign difficulty.
        internal const double ContactDelay=20d/30;
        static readonly INaturalAttackDamageRule Natural=new TypeNaturalAttackDamageRule();
        static readonly IDamageRule Damage=new PrototypeDamageRule();
        public float fraction;
        public double remaining;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public double contactRemaining;
        public int deaths,meals;

        internal static int Empathy(ActorState owner)=>owner.progression==null?0:
            ProgressionCatalog.PerkRank(owner.progression,"empathy");
        internal static float Maximum(ActorState owner)=>50*(1+.12f*((owner.progression?.Level??1)-1));

        internal void Validate(PhoenixFriendship pet)
        {
            if(string.IsNullOrEmpty(pet.friend) || !float.IsFinite(fraction) || fraction<0 || fraction>1 ||
                !double.IsFinite(contactRemaining) || contactRemaining<0 || contactRemaining>ContactDelay ||
                !double.IsFinite(remaining) || remaining<0 || remaining>RevivalSeconds ||
                (fraction==0)!=(remaining>0) || remaining>0 && (pet.recalled || deaths==0) || deaths<0 || meals<0)
                throw new InvalidDataException("Повреждено здоровье жар-феникса у "+pet.friend);
        }

        // UnitPet.call also resurrects a voluntarily recalled phoenix.
        internal static void Call(PhoenixFriendship pet,ActorState owner)
        {
            var health=pet.health??=new PhoenixHealth();
            health.fraction=Revived(owner);
            health.remaining=0;
            health.contactRemaining=0;
        }

        static float Revived(ActorState owner)=>Mathf.Min(.5f,100/Maximum(owner));

        internal void Advance(ActorState owner,double delta)
        {
            contactRemaining=Math.Max(0,contactRemaining-delta);
            if(remaining<=0)return;
            remaining=Math.Max(0,remaining-delta);
            if(remaining==0)fraction=Revived(owner);
        }

        [NonSerialized] string exposureLevel;
        [NonSerialized] double exposedUntil;

        // UnitPlayer: drad/15 per tick at 30 Hz, including lingering radiation.
        // Consume each interval once, even when a reliable report is repeated.
        internal bool Expose(ActorState owner,float rate,double seconds,double until)
        {
            double elapsed=exposureLevel==owner.level?Math.Min(seconds,until-exposedUntil):seconds;
            if(elapsed<=0 || remaining>0 || fraction<=0)return false;
            exposureLevel=owner.level;
            exposedUntil=until;
            float before=fraction;
            fraction=Mathf.Min(1,before+(float)(2*rate*elapsed/Maximum(owner)));
            return fraction>before;
        }

        internal static bool CanFeed(PhoenixFriendship pet,ActorState owner,ItemStack item)=>
            pet is {recalled:false,health:{fraction:>0} hp} &&
            owner is {connected:true,player:true,down:false,health:>0} && owner.id==pet.friend &&
            item?.definition==PhoenixFriendship.Cookie && InventoryAvailability.Count(owner,item)>0 &&
            Maximum(owner)*(1-hp.fraction)>=1;

        internal static bool Feed(WorldState world,ActorState owner,string item,int meals,RoomLayout room)
        {
            var pet=world.campaign?.phoenix;
            if(string.IsNullOrEmpty(item) || pet?.health?.meals!=meals || meals==int.MaxValue ||
                !CanFeed(pet,owner,InventoryStacks.Find(owner,item)) || !PhoenixCompanion.CanFollow(owner,room) ||
                !InventoryJournal.Debit(owner,Guid.NewGuid().ToString("N"),item,1))return false;
            pet.health.meals++;
            pet.health.fraction=Mathf.Min(1,pet.health.fraction+200/Maximum(owner));
            owner.revision++;
            WorldChanges.Mark(world,owner);
            return true;
        }

        internal static bool Hostile(WorldState world,AttackEvent attack)=>!attack.sourcePlayer &&
            !NpcPost.PlayerSide(world.Find(attack.attacker));

        internal static Rect Bounds(Vector2 feet)=>new(feet.x-PhoenixFlight.Size/2,feet.y,PhoenixFlight.Size,PhoenixFlight.Size);

        internal static ActorState Owner(WorldState world,string level)
        {
            var pet=world?.campaign?.phoenix;
            if(pet is not {recalled:false,health:{fraction:>0},combat:{Active:true}} || pet.combat.level!=level)return null;
            var owner=world.Find(pet.friend);
            return owner is {connected:true,down:false,health:>0} && owner.level==level?owner:null;
        }

        // Record at the canonical creation of the blast, never when replaying its effects.
        internal static void Blast(WorldState world,AttackEvent attack,GrenadeCoverVolume[] cover)
        {
            if(Owner(world,attack.level) is not {} owner)return;
            var pet=world.campaign.phoenix;
            var center=Bounds(pet.combat.flight.Position).center;
            float distance=Vector2.Distance(center,attack.End);
            if(distance<ExplosionRules.Radius(attack) && GrenadeRules.BlastClear(cover,attack.End,center))
                pet.health.Hit(pet,owner,attack,distance,pet.combat.flight.Perched || pet.combat.flight.InWater);
        }

        internal void Hit(PhoenixFriendship pet,ActorState owner,AttackEvent attack,float? distance=null,bool grounded=false)
        {
            if(remaining>0 || fraction<=0)return;
            string type=DamageTypes.Of(attack);
            float vulnerability=type switch
            {
                DamageTypes.Emp=>0,DamageTypes.Explosion=>.25f,DamageTypes.Laser=>.75f,
                DamageTypes.Fire or DamageTypes.Plasma=>.5f,DamageTypes.Electric when !grounded=>.5f,_=>1
            };
            if(vulnerability==0)return;
            string id="phoenix:"+pet.friend;
            var ammo=AmmoVariants.Find(attack.ammoVariant);
            float incoming=DamageReceiver.Incoming(Damage,Natural,attack,id,null,distance,ammo)*vulnerability;
            int rank=Empathy(owner);
            float amount=EquippedArmorProtection.Resolve(null,type,incoming,4*rank,attack.id,id,
                (attack.progressionArmorPiercing??0)+(ammo?.pierce??0),armorScale:ammo?.armor??1);
            amount=DamageReceiver.Critical(attack,id,amount);
            if(type is not (DamageTypes.Poison or DamageTypes.Bleed or DamageTypes.Internal))amount*=1-.2f*rank;
            fraction=Mathf.Max(0,fraction-amount/Maximum(owner));
            if(fraction>0)return;
            deaths++;
            remaining=RevivalSeconds;
            pet.combat?.Suspend();
        }
    }
}
