using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    public static class TelekineticThrowRules
    {
        public static (float speed,float manaSpent) Resolve(float mass,float availableMana,float impulseSpeed,float manaPerKg)
        {
            float cost=mass*manaPerKg;
            float spent=Mathf.Min(Mathf.Max(0f,availableMana),cost);
            return (cost>0f?impulseSpeed*spent/cost:impulseSpeed,spent);
        }

        public static bool TrySpend(ActorState holder,TelekinesisTarget target,MassLimitedTelekinesisRule rule,out Vector2 impulse)
        {
            impulse=Vector2.zero;
            if(holder==null || rule==null || !float.IsFinite(holder.mana) || rule.Rejection(holder,target,true)!=null) return false;
            var profile=ProgressionCatalog.Original.TelekineticThrow(holder.progression);
            if(profile.impulseSpeed<=0) return false;
            Vector2 origin=holder.Position+Vector2.up*(Anatomy.Movement(holder).height*.5f+.2f);
            Vector2 direction=(target.PhysicalCenter-origin).normalized;
            if(direction==Vector2.zero) return false;
            float magicMultiplier=EquippedArmorProtection.Profile(holder)?.MagicMultiplier??1f;
            var (speed,spent)=Resolve(target.Mass,holder.mana,profile.impulseSpeed*magicMultiplier,profile.manaPerKg);
            impulse=direction*speed;
            holder.mana-=spent;
            ManaHealth.Spend(holder.progression,spent*.5f);
            holder.telekineticThrowManaSpent+=spent;
            holder.revision++;
            return true;
        }
    }

    public interface ITelekinesisRule
    {
        string Rejection(ActorState actor,PropState prop,bool alreadyHeld);
        Vector2 Target(ActorState actor,Vector2 cursor);
        float ManaPerSecond(ActorState actor,PropState prop);
    }
    // Optional extension preserves existing code-mod implementations of ITelekinesisRule.
    public interface ITelekinesisSightRule
    {
        string SightRejection(ActorState actor,PropState prop,RoomLayout room);
    }
    // Optional: code mods retaining their own resource economy need not opt in.
    public interface ITelekinesisRecoveryRule
    {
        float RecoveryAcceleration(ActorState actor);
    }
    // Mass is in kilograms, distance in Unity metres, time in seconds.
    public sealed class MassLimitedTelekinesisRule : ITelekinesisRule,ITelekinesisSightRule,ITelekinesisRecoveryRule,IActorTelekinesisRule
    {
        private readonly TelekinesisSettings settings;
        public MassLimitedTelekinesisRule(TelekinesisSettings settings)
        {this.settings=settings??throw new ArgumentNullException(nameof(settings));settings.Validate();}
        public string Rejection(ActorState actor,PropState prop,bool alreadyHeld)
            =>Rejection(actor,new TelekinesisTarget(prop),alreadyHeld);
        public string Rejection(ActorState actor,TelekinesisTarget prop,bool alreadyHeld)
        {
            if(!float.IsFinite(prop.Mass) || prop.Mass<0) return $"Некорректная масса объекта {prop.Id}: {prop.Mass}.";
            if(!prop.Movable) return "Этот объект закреплён.";
            float maximumMass=settings.maximumMass;
            if(actor is {player:true,progression:not null})
            {
                var catalog=ProgressionCatalog.Original;
                maximumMass+=settings.skillMassBonus*catalog.TelekinesisMassGrowth(actor.progression);
                maximumMass*=catalog.TelekinesisMassScale(actor.progression);
            }
            if(prop.Mass>maximumMass) return $"Слишком тяжело: {prop.Mass:0.#} кг. Предел подъёма — {maximumMass:0.#} кг.";
            if(actor.down) return "Нельзя удерживать объект без сознания.";
            if(actor.mana<=0) return "Не хватает маны для телекинеза.";
            if(!alreadyHeld && actor.mana<settings.minimumGrabMana)
                return $"Для захвата нужно не менее {settings.minimumGrabMana:0.#} маны.";
            if(prop.Level!=actor.level) return "Объект находится в другой локации.";
            if(Vector2.Distance(actor.Position,prop.Position)>(alreadyHeld?settings.releaseRange:settings.range)*RangeScale(actor))
                return "Объект вне досягаемости телекинеза.";
            return null;
        }
        public string SightRejection(ActorState actor,PropState prop,RoomLayout room)
            =>SightRejection(actor,new TelekinesisTarget(prop),room);
        public string SightRejection(ActorState actor,TelekinesisTarget prop,RoomLayout room)
        {
            if(room!=null && !room.IsSpatialMagicDisabledAt(actor.Position) && actor.player &&
                ProgressionCatalog.HasTelekinesisMaster(actor.progression)) return null;
            var origin=actor.BodyPosition+Vector2.up*(Anatomy.Movement(actor).height*.75f);
            return ShotObstacles.FirstContact(room,origin,prop.Center).HasValue?
                "Объект не виден: между вами препятствие.":null;
        }
        public Vector2 Target(ActorState actor,Vector2 cursor)
            =>actor.Position+Vector2.ClampMagnitude(cursor-actor.Position,settings.range*RangeScale(actor));

        private static float RangeScale(ActorState actor)
            =>actor is {player:true,progression:not null}
                ?ProgressionCatalog.Original.TelekinesisRangeScale(actor.progression):1f;
        public float ManaPerSecond(ActorState actor,PropState prop)
            =>ManaPerSecond(actor,new TelekinesisTarget(prop));
        public float ManaPerSecond(ActorState actor,TelekinesisTarget prop)
        {
            float freeMass=settings.freeMass, multiplier=1f;
            if(actor is {player:true,progression:not null})
            {
                var catalog=ProgressionCatalog.Original;
                freeMass*=catalog.TelekinesisFreeMassScale(actor.progression);
                multiplier=catalog.TelekinesisManaMultiplier(actor.progression)*catalog.HeadTraumaManaMultiplier(actor.progression);
            }
            if(prop.Mass<=freeMass) return 0;
            return settings.manaPerSecondPerRootKg*Mathf.Sqrt(prop.Mass)*multiplier;
        }
        public float RecoveryAcceleration(ActorState actor)=>settings.recoveryAcceleration;
    }
}
