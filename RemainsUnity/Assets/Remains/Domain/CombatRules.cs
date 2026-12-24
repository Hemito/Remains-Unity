using System.Collections.Generic;
using UnityEngine;
using Remains.Content;

namespace Remains.Domain
{
    [System.Serializable]
    public struct ProjectileAccuracyProfile
    {
        public float precision,nearRange,originX,originY;
    }

    [System.Serializable]
    public struct WeaponImpactProfile
    {
        public float knockback,stunSeconds;
    }

    public static class ProjectileAccuracy
    {
        private const float SourcePixelsPerMetre=50f;

        // Bullet.accuracy and Unit.udarBullet. Distances travel in world metres,
        // while the imported prec and antiprec values are in source pixels.
        public static float HitChance(float precision,float nearRange,float traveledMetres,float dexterity,float extraDexterity=0f)
        {
            if(dexterity<=0f || precision<=0f) return 1f;
            float distance=traveledMetres*SourcePixelsPerMetre;
            float accuracy=nearRange>0f && distance<nearRange
                ? .25f+.75f*distance/nearRange
                : distance>0f?precision/distance:float.PositiveInfinity;
            return Mathf.Clamp01(accuracy/(dexterity+extraDexterity+.05f));
        }

        public static bool AllowsContact(AttackEvent attack,ActorState target,float fraction)
            =>!attack.projectileAccuracy.HasValue || AllowsContact(attack,target.id,fraction,
                ProgressionCatalog.Original.TargetDexterity(target));

        public static bool AllowsContact(AttackEvent attack,string targetId,float fraction,float dexterity)
        {
            if(attack.projectileAccuracy is not { } accuracy) return true;
            var contact=Vector2.Lerp(attack.Origin,attack.End,fraction);
            float traveled=Vector2.Distance(new Vector2(accuracy.originX,accuracy.originY),contact);
            float chance=HitChance(accuracy.precision,accuracy.nearRange,traveled,dexterity);
            return EquippedArmorProtection.Roll("projectile-accuracy-v1",attack.id,targetId)<chance;
        }

        public static float ShooterMultiplier(float vx,float vy,bool grounded,bool facingBack,bool bypass,
            float runPenalty,float jumpPenalty,float backPenalty,float stayBonus)
        {
            if(bypass) return 1f;
            const float SourceTickSpeed=30f/SourcePixelsPerMetre;
            float multiplier=1f;
            if(Mathf.Abs(vx)>10f*SourceTickSpeed || Mathf.Abs(vy)>10f*SourceTickSpeed) multiplier*=1f-runPenalty;
            if(!grounded) multiplier*=1f-jumpPenalty;
            else if(Mathf.Abs(vx)<SourceTickSpeed) multiplier*=1f+stayBonus;
            if(facingBack) multiplier*=1f-backPenalty;
            return multiplier;
        }
    }

    [System.Serializable]
    public struct CriticalHitProfile
    {
        public float chance,multiplier;
    }

    public interface IDamageRule
    {
        float Calculate(string weapon, float contactSpeed);
    }

    public sealed class PrototypeDamageRule : IDamageRule
    {
        public float Calculate(string weapon, float contactSpeed)
        {
            var definition=WeaponCatalog.Get(weapon);
            return definition.damage+Mathf.Clamp(contactSpeed*definition.speedDamage,0,definition.maxSpeedDamage);
        }
    }

    public sealed class DamageReceiver
    {
        internal static float Incoming(IDamageRule rules,INaturalAttackDamageRule natural,AttackEvent attack,
            string victim,ActorState actor,float? blastDistance,AmmoVariants variant)
        {
            bool naturalContact=NpcNaturalAttack.IsNatural(attack);
            float amount=naturalContact?natural.Calculate(attack.naturalAttackType)*(1+attack.naturalAttackVariation):rules.Calculate(attack.weapon,attack.speed);
            if(amount>0 || naturalContact || !WeaponCatalog.Contains(attack.weapon) || string.IsNullOrEmpty(WeaponCatalog.Get(attack.weapon).impactBlast))
                amount+=attack.progressionFlatDamage??0f;
            if(WeaponCatalog.IsExplosive(attack.weapon))
            {
                amount=ExplosionRules.Damage(amount,ExplosionRules.Radius(attack),
                    blastDistance??Anatomy.BlastDistance(actor,attack.End),attack.id,victim,WeaponCatalog.Get(attack.weapon).directedBlast);
                if(attack.sourcePlayer && actor?.player==true && actor.progression!=null)
                    amount*=ProgressionCatalog.Original.FriendlyExplosionDamageScale(actor.progression);
            }
            amount*=variant?.damage??1;
            if(variant?.retained>0 && attack.precedingContacts>0)amount*=Mathf.Pow(variant.retained,attack.precedingContacts);
            amount*=FactoryEnemyScaling.AttackFactor(attack);
            amount*=attack.progressionDamageMultiplier??1;
            if(float.IsNaN(amount) || float.IsInfinity(amount) || amount<0)
                throw new System.InvalidOperationException($"Правило урона вернуло некорректное значение: actor={victim}, attack={attack.id}, damage={amount}.");
            return amount;
        }

        internal static float Critical(AttackEvent attack,string victim,float amount)
        {
            if(attack.criticalHit is { } critical &&
                EquippedArmorProtection.Roll("critical-hit-v1",attack.id,victim)<critical.chance)
                amount*=critical.multiplier;
            if(attack.sneakCriticalHit) amount*=2f;
            return amount;
        }

        public event System.Action<DamageResult> Applied;
        internal System.Func<ActorState,bool> SceneProtection {get;set;}
        public System.Func<string,bool> ReflectsDamage {get;set;}
        internal GuardReaction GuardReaction {get;set;}
        public System.Func<string,double> LevelSeconds {get;set;}
        readonly NpcSpeechClock speech=new();
        private readonly IDamageRule rules;
        private readonly IKnockdownRule knockdown;
        private readonly IHitProtectionRule protection;
        private readonly INaturalAttackDamageRule natural;
        public DamageReceiver(IDamageRule rules,IKnockdownRule knockdown=null,IHitProtectionRule protection=null)
            :this(rules,knockdown,protection,new TypeNaturalAttackDamageRule()) {}
        public DamageReceiver(IDamageRule rules,IKnockdownRule knockdown,IHitProtectionRule protection,INaturalAttackDamageRule natural)
        {this.rules=rules;this.knockdown=knockdown??new ZeroHealthKnockdownRule();this.protection=protection??new TypeHitProtectionRule();this.natural=natural??throw new System.ArgumentNullException(nameof(natural));}

        public bool Apply(ActorState actor, AttackEvent attack, bool contact)
            =>Apply(actor,attack,contact,null);

        internal bool Apply(ActorState actor,AttackEvent attack,bool contact,float? blastDistance)
        {
            if (SceneProtection?.Invoke(actor)==true || NpcCreatureBehaviours.BossTurret(actor) || NecromancerCombat.Shadow(actor) || NecromancerCombat.Recovering(actor) || !AttackScope.Includes(attack,actor) || !contact || !ZombieRevival.Damageable(actor) || actor.resolvedAttacks.Contains(attack.id)) return false;
            // Cosmetic receipt keeps the body at contact time, even when applying
            // damage immediately replaces the living pose with knockdown.
            var bodyPosition=actor.BodyPosition;
            float previousHealth=actor.health;
            bool previouslyDown=actor.down;
            bool naturalContact=NpcNaturalAttack.IsNatural(attack);
            if(naturalContact) NpcNaturalAttack.ValidateEvent(attack);
            if(naturalContact && actor.id!=attack.naturalAttackTarget) return false;
            if((!naturalContact && !blastDistance.HasValue && DroneCombat.Evades(actor,attack)) || DashEvades(actor,attack,naturalContact)) return RecordMiss(actor,attack.id);
            string region=null;
            if(attack.projectileAccuracy.HasValue)
            {
                region=Anatomy.Contact(actor,attack,out float fraction);
                if(region==null)
                {
                    // The owner may receive an already accepted contact after the target moved.
                    var segment=attack.End-attack.Origin;
                    fraction=segment.sqrMagnitude>0f
                        ? Mathf.Clamp01(Vector2.Dot(actor.Position-attack.Origin,segment)/segment.sqrMagnitude):0f;
                }
                if(!ProjectileAccuracy.AllowsContact(attack,actor,fraction))
                    return RecordMiss(actor,attack.id);
            }
            if(!naturalContact && !blastDistance.HasValue && GuardReaction?.AvoidsDamage(actor,attack)==true)
                return RecordMiss(actor,attack.id);
            var variant=AmmoVariants.Find(attack.ammoVariant);
            float amount=Incoming(rules,natural,attack,actor.id,actor,blastDistance,variant);
            amount=protection is TypeHitProtectionRule typed
                ?typed.ResolveAccepted(actor,attack,amount):protection.Resolve(actor,attack,amount);
            amount=Critical(attack,actor.id,amount);
            if(ThunderFlight.Of(actor) is {battery:{} guns} ship && guns.Hit(actor,ship,attack,amount,blastDistance))
            {
                actor.resolvedAttacks.Add(attack.id);
                actor.revision++;
                return true;
            }
            if(attack.disintegrationChance is float chance && amount>0f && previousHealth<=amount*10f &&
                DamageTypes.Of(attack) is (DamageTypes.Laser or DamageTypes.Plasma) &&
                EquippedArmorProtection.Roll("disintegration-v1",attack.id,actor.id)<chance)
                amount*=12f;
            var blastPush=WeaponCatalog.IsExplosive(attack.weapon)?WeaponCatalog.Get(attack.weapon).blastKnockback:0f;
            if(!actor.down && blastPush>0 && amount>0f)
            {
                var center=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.5f);
                ApplyWeaponImpact(actor,attack,new WeaponImpactProfile {knockback=blastPush},amount,center-attack.End);
            }
            else if(!actor.down && attack.weaponImpact is { } impact && amount>0f)
            {
                impact.knockback*=variant?.knock??1;
                ApplyWeaponImpact(actor,attack,impact,amount,attack.End-attack.Origin);
            }
            if(actor.player && attack.weapon is AlicornCombat.Psy or AlicornCombat.BloodPsy)
                PsychicEffects.Contact(actor,attack.id);
            if(!naturalContact && amount>0 && amount<actor.health && WeaponCatalog.Contains(attack.weapon))
            {
                var effect=WeaponCatalog.Get(attack.weapon);
                if(effect.freezeSeconds>0) actor.stunRemaining=Mathf.Max(actor.stunRemaining,effect.freezeSeconds);
                if(effect.acidPulses>1 || effect.igniteChance>0 || variant?.fire>0)
                {
                    if(LevelSeconds==null) throw new System.InvalidOperationException("Не подключены часы уровня для эффекта "+attack.weapon);
                    var now=LevelSeconds(actor.level);
                    if(effect.acidPulses>1)
                    {
                        actor.pulseDamageType=effect.damageType;
                        actor.acidLevel=actor.level;
                        actor.acidNext=now+1d/3;
                        actor.acidPulses=effect.acidPulses-1;
                        actor.acidDamage=Mathf.Min(amount,effect.damage);
                    }
                    if(variant?.fire>0)FireRules.IgniteActor(actor,now,7,variant.fire);
                    else if(effect.igniteChance>0 && EquippedArmorProtection.Roll("ignite-v1",attack.id,actor.id)<effect.igniteChance)
                    {
                        if(effect.blastBurnDamage>0)
                        {
                            if(actor.player || ActorTypes.Get(actor.actorType).DamageMultiplier(DamageTypes.Fire)*
                                FactoryEnemyScaling.RankVulnerability(actor.factoryEnemy,DamageTypes.Fire)>.1f)
                                FireRules.IgniteActor(actor,now,7,effect.blastBurnDamage);
                        }
                        else FireRules.IgniteActor(actor,now,7,effect.damage);
                    }
                }
            }
            string type=(actor.player || amount>=actor.health && ZombieRevival.Eligible(actor)) && amount>0?DamageTypes.Of(attack):null;
            if(actor.player && type!=null && type!=DamageTypes.Explosion && !blastDistance.HasValue && !naturalContact)
                region??=Anatomy.Contact(actor,attack.Origin,attack.End,attack.radius,out _);
            else region=null;
            bool accepted=ApplyAmount(actor,attack.id,amount,naturalContact:naturalContact,damageType:type,region:region);
            if(accepted && !actor.player && !ZombieRevival.Damageable(actor))
                actor.fatalCryoWeapon=attack.weapon is CryoTrial.Grenade or CryoTrial.Mine?attack.weapon:null;
            if(accepted && !naturalContact && attack.sourcePlayer && amount>0 && ReflectsDamage?.Invoke(attack.attacker)==true)
                actor.curseHit=new CurseEffects.Hit {id=attack.id,amount=Mathf.Min(previousHealth,amount)};
            return accepted;
        }

        private static bool DashEvades(ActorState actor,AttackEvent attack,bool naturalContact)
        {
            float evasion=(PlayerStamina.DashEvasionActive(actor)?1f:0f)+Stimulants.Add(actor.progression,"dodgePlus");
            if(evasion<=0) return false;
            if(naturalContact)
            {
                float chance=evasion-NpcNaturalAttack.Definition(attack.naturalAttackType).bypassDodge;
                return chance>=1 || chance>0 && EquippedArmorProtection.Roll("dash-contact-dodge-v1",attack.id,actor.id)<chance;
            }
            // WClub sets Bullet.tipBullet=1. WKick and ordinary projectiles leave it at zero.
            return WeaponCatalog.Get(attack.weapon) is {meleeMotion:not null,projectileSpeed:<=0} &&
                (evasion>=1 || EquippedArmorProtection.Roll("meal-contact-dodge-v1",attack.id,actor.id)<evasion);
        }

        private static bool RecordMiss(ActorState actor,string attackId)
        {
            actor.resolvedAttacks.Add(attackId);
            actor.revision++;
            return true;
        }

        private static void ApplyWeaponImpact(ActorState actor,AttackEvent attack,WeaponImpactProfile impact,float damage,Vector2 direction)
        {
            var type=ActorTypes.Get(actor.actorType);
            if(impact.knockback>0f && type.bodyMassKg>0f && !NpcCreatureBehaviours.Immobile(type.behavior))
            {
                BloatCombat.Release(actor);
                float massFactor=Mathf.Min(3f,(.8f+.4f*(float)EquippedArmorProtection.Roll("weapon-impulse-v1",attack.id,actor.id))
                    *50f/type.bodyMassKg);
                actor.Velocity+=direction.normalized*(impact.knockback*.6f*massFactor*CampaignSuit.Factor(actor,"knocked"));
                actor.climbing=false;
            }
            if(impact.stunSeconds<=0f || actor.down || damage>=actor.health ||
                type.hitMaterial=="metal" || (!actor.player && ProgressionCatalog.Original.IsRobotActorType(actor.actorType)))
                return;
            float maximum=ProgressionCatalog.Original.WeaponStunHealth(actor);
            if(maximum>0f && EquippedArmorProtection.Roll("weapon-stun-v1",attack.id,actor.id)<damage/maximum)
            {
                actor.stunRemaining=Mathf.Max(actor.stunRemaining,impact.stunSeconds);
                if(!actor.player && actor.attackBusy) NpcAttackRules.Cancel(actor);
            }
        }
        public bool ApplyPhysical(ActorState actor,PropImpactContact contact)
        {
            PropImpactRules.Validate(contact);
            if(actor==null || SceneProtection?.Invoke(actor)==true || contact==null || actor.id!=contact.target || actor.level!=contact.source.level ||
                actor.lifecycleSequence!=contact.lifecycle || !ZombieRevival.Damageable(actor) || actor.resolvedAttacks.Contains(contact.id)) return false;
            if(protection is not IPhysicalHitProtectionRule physical)
                throw new System.InvalidOperationException("Правило защиты не поддерживает физический контакт Box: "+actor.id);
            float amount=protection switch
            {
                TypeHitProtectionRule builtIn=>builtIn.ResolveAcceptedContact(actor,DamageTypes.Physical,contact.damage,contact.id),
                IPhysicalContactProtectionRule typed=>typed.ResolvePhysicalContact(actor,contact),
                _=>physical.ResolvePhysical(actor,contact.damage)
            };
            // Capture body placement before momentum changes and possible knockdown, just as ordinary damage does.
            bool applied=ApplyAmount(actor,contact.id,amount,damageType:DamageTypes.Physical);
            if(applied)
            {
                if(!contact.targetFixed) {actor.vx=contact.targetVx;actor.vy=contact.targetVy;actor.climbing=false;}
                PropImpactCooldown.Record(actor,contact.source.level,contact.until);
                // Unit.damage calls alarma; a hanging bat wakes before its control can zero the received momentum.
                if(!actor.down && ActorTypes.Get(actor.actorType).behavior==NpcCreatureBehaviours.Bat && actor.creature?.mode=="hang")
                    actor.creature.mode="return";
            }
            return applied;
        }
        // A level contact (spikes): the amount before protection is the contact rule's; the victim's typed protection
        // applies as to any attack of that damage type.
        public bool ApplyContact(ActorState actor,string contactId,string damageType,float amount)
        {
            if(actor==null || SceneProtection?.Invoke(actor)==true || NecromancerCombat.Recovering(actor) || string.IsNullOrWhiteSpace(contactId) || !ZombieRevival.Damageable(actor) || actor.resolvedAttacks.Contains(contactId)) return false;
            if(!float.IsFinite(amount) || amount<0)
                throw new System.InvalidOperationException($"Некорректный урон контакта: actor={actor.id}, contact={contactId}, damage={amount}.");
            if(protection is not ITypedContactProtectionRule typed)
                throw new System.InvalidOperationException("Правило защиты не поддерживает типизированный контакт: "+actor.id);
            float resolved=typed is TypeHitProtectionRule builtIn?builtIn.ResolveAcceptedContact(actor,damageType,amount,contactId):
                typed.ResolveContact(actor,damageType,amount,contactId);
            return ApplyAmount(actor,contactId,resolved,damageType:damageType);
        }
        // A creature destroying itself (UnitMsp.control → die() next to its target): its remaining health, no protection;
        // the death then takes the ordinary accepted path (death voice, its deathExplosion).
        public bool SelfDestruct(ActorState actor,string id)
        {
            if(actor==null || actor.player || actor.down || actor.health<=0 || string.IsNullOrWhiteSpace(id) || actor.resolvedAttacks.Contains(id)) return false;
            return ApplyAmount(actor,id,actor.health);
        }
        internal void PoisonTick(ActorState actor,float amount)
        {
            if(protection is not ITypedContactProtectionRule typed)
                throw new System.InvalidOperationException("Правило защиты не поддерживает отравление "+actor.id);
            string id="poison:"+actor.id+":"+(actor.damageSequence+1);
            float loss=typed.ResolveContact(actor,DamageTypes.Poison,amount,id);
            ApplyAmount(actor,id,loss,record:false,damageType:DamageTypes.Poison);
        }

        public bool Suffocate(ActorState actor,float seconds)
        {
            if(!actor.player || actor.down || actor.health<=0 || seconds<=0)return false;
            float loss=PlayerRadiation.FullHealth(actor)*(30f/500f)*seconds;
            return ApplyAmount(actor,"suffocation:"+actor.id+":"+(actor.damageSequence+1),loss,record:false);
        }
        // A player's health above its radiation limit (PlayerRadiation.HealthLimit) drops to it, as the loss of a hit
        // (knockdown at 0) but with no attack to record: the owner calls it as the radiation grows.
        public bool LimitHealth(ActorState actor)
        {
            if(actor==null || !actor.player || actor.down || actor.health<=0) return false;
            float limit=PlayerRadiation.HealthLimit(actor);
            return actor.health>limit && ApplyAmount(actor,"radiation:"+actor.id+":"+(actor.damageSequence+1),actor.health-limit,record:false);
        }
        private bool ApplyAmount(ActorState actor,string attackId,float amount,bool record=true,bool naturalContact=false,string damageType=null,string region=null)
        {
            var bodyPosition=actor.BodyPosition;float previousHealth=actor.health;bool previouslyDown=actor.down;
            if(!float.IsFinite(amount) || amount<0)
                throw new System.InvalidOperationException($"Правило защиты вернуло некорректный урон: actor={actor.id}, attack={attackId}, damage={amount}.");
            if(NecromancerCombat.Recovering(actor) || NecromancerCombat.Shadow(actor) && damageType!=null)return false;
            if(ZombieRevival.Pending(actor))return ZombieRevival.Finish(actor,amount,damageType,attackId);
            float remaining=Mathf.Max(0,previousHealth-amount);
            float restore=ActorTypes.Get(actor.actorType).restoreHealthAfterHit;
            bool exhausted=restore<=0 && damageType!=null && OrganHealth.Damage(actor,attackId,damageType,region,amount);
            if(exhausted) remaining=0;
            float lost=previousHealth-remaining;
            bool enter=exhausted || restore<=0 && knockdown.ShouldEnter(new KnockdownContext(previousHealth,remaining,actor.player));
            if(record) actor.resolvedAttacks.Add(attackId);
            actor.health=restore>0?restore:remaining;
            if(lost>0) actor.damageSequence++;
            if(lost>0 && remaining>0 && actor.actorType=="bossnecr")
                ((actor.creature??=new NpcCreatureState()).necromancer??=new NecromancerCombat()).Hurt(lost);
            if(remaining==0 && !previouslyDown && CampaignBossLife.BeginSecondPhase(actor))enter=false;
            actor.down |= enter;
            if(enter && actor.health==0 && !previouslyDown && !actor.player)
            {
                if(MachineDestruction.Applies(actor))MachineDestruction.Begin(actor);
                else ZombieRevival.Fall(actor,amount-previousHealth,damageType,attackId);
            }
            actor.revision++;
            if (actor.down)
            {
                actor.stunRemaining=0f;
                actor.pendingSelfHealing=0f;
                ActorPose.Select(actor,"down");
                if(!actor.player)
                {
                    actor.target=null;
                    if(actor.attackBusy) NpcAttackRules.Cancel(actor);
                }
            }
            if(lost>0 && !previouslyDown)speech.Damage(actor,LevelSeconds);
            if(lost>0) Applied?.Invoke(new DamageResult {attack=attackId,actor=actor.id,level=actor.level,
                generation=actor.generation,actorType=actor.actorType,lifecycleSequence=actor.lifecycleSequence,
                damageSequence=actor.damageSequence,
                confirmedNpcDeath=!actor.player && !previouslyDown && previousHealth>0 && actor.health==0 && actor.down && !ZombieRevival.Pending(actor),
                naturalContact=naturalContact,amount=lost,x=bodyPosition.x,y=bodyPosition.y});
            return true;
        }
    }

    public static class HitGeometry
    {
        public static float? CircleEntry(Vector2 center,float radius,Vector2 start,Vector2 end)
        {
            var delta=end-start;var offset=start-center;
            float c=offset.sqrMagnitude-radius*radius;
            if(c<=0) return 0;
            float a=delta.sqrMagnitude;
            if(a<=0) return null;
            float b=Vector2.Dot(offset,delta),discriminant=b*b-a*c;
            if(discriminant<0) return null;
            float entry=(-b-Mathf.Sqrt(discriminant))/a;
            return entry>=0 && entry<=1?entry:null;
        }

        // One geometric contract for hitscan, swept melee and regional extensions.
        public static float SegmentDistance(Vector2 point, Vector2 start, Vector2 end)
        {
            var delta = end - start;
            var t = delta.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(point - start, delta) / delta.sqrMagnitude) : 0;
            return Vector2.Distance(point, start + delta * t);
        }

        public static bool Contacts(ActorState target, AttackEvent attack)
        {
            return Anatomy.Contact(target,attack)!=null;
        }
    }
}
