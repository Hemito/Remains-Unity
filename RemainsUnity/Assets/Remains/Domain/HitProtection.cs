using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    public interface IHitProtectionRule
    {
        float Resolve(ActorState target,AttackEvent attack,float incomingDamage);
    }
    public interface IPhysicalHitProtectionRule {float ResolvePhysical(ActorState target,float incomingDamage);}
    public interface IPhysicalContactProtectionRule {float ResolvePhysicalContact(ActorState target,PropImpactContact contact);}
    // A level contact of a given damage type that is not a weapon attack (spikes).
    public interface ITypedContactProtectionRule {float ResolveContact(ActorState target,string damageType,float incomingDamage,string contactId);}
    public sealed class TypeHitProtectionRule : IHitProtectionRule,IPhysicalHitProtectionRule,IPhysicalContactProtectionRule,ITypedContactProtectionRule
    {
        private readonly System.Func<ActorState,DamageTargetContact> targetContact;
        public TypeHitProtectionRule(System.Func<ActorState,DamageTargetContact> targetContact=null)
        {this.targetContact=targetContact;}
        public float Resolve(ActorState target,AttackEvent attack,float incomingDamage)
            =>ResolveTyped(target,DamageTypes.Of(attack),incomingDamage,attack.id,attack.progressionArmorPiercing??0f,variant:AmmoVariants.Find(attack.ammoVariant));
        public float ResolveAccepted(ActorState target,AttackEvent attack,float incomingDamage)
            =>ResolveTyped(target,DamageTypes.Of(attack),incomingDamage,attack.id,attack.progressionArmorPiercing??0f,wear:true,variant:AmmoVariants.Find(attack.ammoVariant));
        public float ResolvePhysical(ActorState target,float incomingDamage)
        {
            // Compatibility for callers that request the legacy intrinsic protection only. Gameplay box contacts
            // supply their real durable contact ID through IPhysicalContactProtectionRule below.
            incomingDamage*=FactoryEnemyScaling.RankVulnerability(target.factoryEnemy,DamageTypes.Physical);
            float absorbed=Mathf.Min(incomingDamage,ActorTypes.Get(target.actorType).hitProtection*FactoryEnemyScaling.Protection(target.factoryEnemy));
            return incomingDamage-absorbed;
        }
        public float ResolvePhysicalContact(ActorState target,PropImpactContact contact)
            =>ResolveTyped(target,DamageTypes.Physical,contact.damage,contact.id);
        public float ResolveContact(ActorState target,string damageType,float incomingDamage,string contactId)
        {DamageTypes.Validate(damageType);return ResolveTyped(target,damageType,incomingDamage,contactId);}
        public float ResolveAcceptedContact(ActorState target,string damageType,float incomingDamage,string contactId)
        {DamageTypes.Validate(damageType);return ResolveTyped(target,damageType,incomingDamage,contactId,wear:true);}
        public static float BaseProtection(ActorState target)
            => ActorTypes.Get(target.actorType).hitProtection*FactoryEnemyScaling.Protection(target.factoryEnemy);

        private float ResolveTyped(ActorState target,string type,float incomingDamage,string attackId,float armorPiercing=0f,bool wear=false,AmmoVariants variant=null)
        {
            if(type==DamageTypes.Emp && (target.player || !ProgressionCatalog.Original.IsRobotActorType(target.actorType)))return 0;
            if(type==DamageTypes.Electric)
            {
                if(targetContact==null) throw new System.InvalidOperationException(
                    $"Для электрического урона не подключён контакт цели: actor={target.id}, level={target.level}, attack={attackId}.");
                incomingDamage*=targetContact(target).ElectricMultiplier;
            }
            if(!target.player)incomingDamage*=FactoryEnemyScaling.RankVulnerability(target.factoryEnemy,type);
            var armor=wear?EquippedArmorProtection.DamageEquippedPiece(target,type,incomingDamage,out float conditionProtection):
                EquippedArmorProtection.ReadEquippedPiece(target,out conditionProtection);
            // Pers.armorParameters multiplies vulnerabilities before flat protection. Only the suit wears.
            if(target.player)incomingDamage*=EquippedArmorProtection.AmuletMultiplier(target,type);
            float intrinsic=BaseProtection(target)+EnclaveWing.Armor(target.actorType,type);
            if(target.actorType=="dron3" && DamageTypes.Channel(type)==DamageArmorChannel.Energy)
                intrinsic+=10*FactoryEnemyScaling.Protection(target.factoryEnemy);
            float multiplier=target.player?1:ActorTypes.Get(target.actorType).DamageMultiplier(type);
            if(target.player && target.progression!=null)
            {
                var catalog=ProgressionCatalog.Original;
                var protection=catalog.DamageProtection(target.progression);
                incomingDamage*=catalog.PerkDamageMultiplier(target.progression,type);
                intrinsic+=protection.skin;
                if(type is not (DamageTypes.Poison or DamageTypes.Bleed or DamageTypes.Internal))
                    multiplier=protection.multiplier;
            }
            if(target.creature?.alicorn is {shield:>0} magic)
            {
                bool green=target.actorType=="alicorn3";
                intrinsic+=green?50:25;
                multiplier*=green?.4f:.6f;
                if(type==DamageTypes.Emp)multiplier*=.2f;
                if(wear)magic.shield=Mathf.Max(0,magic.shield-incomingDamage);
            }
            if(target.creature?.ultra is {shield:>0} field)
            {
                intrinsic+=15;
                if(type==DamageTypes.Emp)multiplier*=.2f;
                if(wear)field.shield=Mathf.Max(0,field.shield-incomingDamage);
            }
            if(CampaignSuit.Active(target))
            {
                intrinsic+=CampaignSuit.Bonus(target,"alicornSkin");
                if(type is not (DamageTypes.Poison or DamageTypes.Bleed or DamageTypes.Internal))
                {
                    multiplier*=CampaignSuit.Bonus(target,"alicornVulner");
                    if(target.shieldHealth>0)
                    {
                        intrinsic+=100+CampaignCatalog.Load().suit["shitArmor"];
                        if(wear)target.shieldHealth=Mathf.Max(0,target.shieldHealth-incomingDamage);
                    }
                }
            }
            return EquippedArmorProtection.Resolve(armor,type,incomingDamage,intrinsic,attackId,target.id,armorPiercing+(variant?.pierce??0),conditionProtection,variant?.armor??1)*multiplier;
        }
    }
}
