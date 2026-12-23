using System;
using UnityEngine;

namespace Remains.Domain
{
    // A player's radiation (UnitPlayer.rad): it accumulates from the doses around the player and caps the health —
    // health is never above maxhp − rad (UnitPlayer.actions, heal); reaching 0 it knocks the player down (the original
    // dies). The player's owner accumulates it, as it decides its own hits; the coordinator never changes it.
    //   dose    drad per frame, the sum of the sources this frame: a radioactive object `rad` at distance d within its
    //           radius radrad (250 px) gives rad·(radrad − d)/radrad (Obj.ggModum → raddamage);
    //   accrual rad += drad/30 per frame (radX 1: no resistance yet), i.e. the dose per second at 30 frames.
    // Revival keeps rad ≤ maxhp − 40 (UnitPlayer.resurect); a cure (heal type 2, item hrad) takes it away.
    // A radioactive creature (the glowing ghoul: radioactiv 1 within 120 px; its flare 20 within 1200 px, falling back
    // over tSuper frames — taken here as its mean, the owner publishing only the flare's start and end).
    [Serializable] public sealed class RadiationAura
    {
        [Min(0),InspectorName("Сила (rad за кадр вплотную)")] public float strength;
        [Min(0),InspectorName("Радиус, м")] public float radius;
        [Min(0),InspectorName("Вспышка: сила в начале")] public float flareStrength;
        [Min(0),InspectorName("Вспышка: радиус, м")] public float flareRadius;
        // UnitZombie.setLevel scales only the peak. Keep the time-averaged dose for
        // peers that receive the start and end of the flare rather than every AI tick.
        public float Strength(bool flaring,int level=0)=>flaring?(flareStrength*(1+.05f*level)+strength)*.5f:strength;
        public float At(ActorState creature,Rect bounds,Vector2 sample)
        {
            if(!bounds.Contains(creature.Position) || creature.down || creature.health<=0 || ActorPresence.Hidden(creature))return 0;
            bool flaring=ZombieFlare.Active(creature);
            var centre=creature.Position+Vector2.up*(Anatomy.Movement(creature).height*.5f);
            return PlayerRadiation.Dose(Strength(flaring,creature.factoryEnemy?.enemyLevel??0),Vector2.Distance(sample,centre),Radius(flaring));
        }
        public float Radius(bool flaring)=>flaring?flareRadius:radius;
        public void Validate(string type)
        {
            if(!float.IsFinite(strength) || strength<=0 || !float.IsFinite(radius) || radius<=0 || !float.IsFinite(flareStrength) || flareStrength<strength ||
                !float.IsFinite(flareRadius) || flareRadius<radius)
                throw new InvalidOperationException($"Некорректное свечение {type}: сила {strength}, радиус {radius}, вспышка {flareStrength}/{flareRadius}.");
        }
    }

    // A radioactive touch (radiationHit) pairs the attack heard at its victim with that attack's applied damage, in either
    // order: each returns the touch's radiation when it completes the pair, else 0. A few recent halves are kept.
    public sealed class RadioactiveTouches
    {
        private const int Kept=32;
        private readonly System.Collections.Generic.Dictionary<string,float> heard=new(StringComparer.Ordinal);
        private readonly System.Collections.Generic.HashSet<string> damaged=new(StringComparer.Ordinal);
        public float Touched(string attack,float radiation)
        {
            if(damaged.Remove(attack)) return radiation;
            if(heard.Count>=Kept) heard.Clear();
            heard[attack]=radiation;return 0;
        }
        public float Damaged(string attack)
        {
            if(heard.Remove(attack,out float radiation)) return radiation;
            if(damaged.Count>=Kept) damaged.Clear();
            damaged.Add(attack);return 0;
        }
    }

    public static class PlayerRadiation
    {
        // UnitPlayer.drad2: a radioactive touch's dose fades by 0.1 a frame — 3 a second.
        public const float LingeringFadePerSecond=.1f*30;
        public const float MaximumHealth=100;
        // Original default difficulty (2): begHP=100 and lvlHP=20.
        private const float HealthPerLevel=20;
        // UnitPlayer.resurect: rad is cut to maxhp − 40, so a revived player has at least 40 health of room.
        public const float RevivedLimit=MaximumHealth-40;
        public static float FullHealth(ActorState actor)
        {
            if(actor is not {player:true,progression:not null}) return MaximumHealth;
            var catalog=Remains.Content.ProgressionCatalog.Original;
            float fullHealth=MaximumHealth+HealthPerLevel*(actor.progression.Level-1)+
                catalog.MedicineHealthBonus(actor.progression)+catalog.LifeHealthBonus(actor.progression)+CarriedItems.Bonus(actor.progression,"maxhp");
            return fullHealth*CampaignSuit.Factor(actor,"maxhp")*catalog.TorsoTraumaHealthScale(actor.progression)*Stimulants.Scale(actor.progression,"maxhp");
        }
        private static float RevivalRadiationLimit(ActorState actor)=>FullHealth(actor)-40;
        // Obj.radrad default: 250 px.
        public const float SourceRadius=250/50f;

        // Health a player may have: maxhp − rad (no lower than 0).
        public static float HealthLimit(ActorState actor)=>HealthLimit(actor,out _);
        public static float HealthLimit(ActorState actor,out float fullHealth)
        {
            fullHealth=FullHealth(actor);
            return actor is {player:true}?Mathf.Max(0,fullHealth-actor.radiation):fullHealth;
        }
        // Health a revived player may have: its radiation is cut to RevivedLimit first.
        public static float RevivedHealthLimit(ActorState actor)=>FullHealth(actor)-Mathf.Min(actor.radiation,RevivalRadiationLimit(actor));

        // Obj.ggModum: the dose per frame of a source of `strength` (Obj.radioactiv) at `distance` metres.
        public static float Dose(float strength,float distance,float radius=SourceRadius)
        {
            if(!float.IsFinite(strength) || strength<0 || !float.IsFinite(distance) || distance<0 || !float.IsFinite(radius) || radius<=0)
                throw new ArgumentOutOfRangeException(nameof(strength),$"Некорректный источник радиации: сила {strength}, расстояние {distance}, радиус {radius}.");
            return distance>=radius?0:strength*(radius-distance)/radius;
        }

        // rad += drad/30 per frame: a dose of `dosePerFrame` held for `seconds` adds dosePerFrame × seconds.
        // Returns whether the radiation changed.
        public static bool Accumulate(ActorState actor,float dosePerFrame,float seconds)
        {
            if(!float.IsFinite(dosePerFrame) || dosePerFrame<0 || !float.IsFinite(seconds) || seconds<0)
                throw new ArgumentOutOfRangeException(nameof(dosePerFrame),$"Некорректная доза радиации: actor={actor?.id}, доза {dosePerFrame}, время {seconds}.");
            if(actor==null || !actor.player || actor.down || dosePerFrame==0 || seconds==0) return false;
            float before=actor.radiation;
            float limit=FullHealth(actor);
            float dose=dosePerFrame*seconds;
            if(EquippedArmorProtection.Profile(actor) is { } armor)
                dose*=1f-armor.RadiationResistance;
            if(actor.progression!=null)
            {
                var catalog=Remains.Content.ProgressionCatalog.Original;
                limit*=catalog.RadiationDoseLimitFraction(actor.progression);
                dose*=catalog.RadiationDoseMultiplier(actor.progression);
            }
            actor.radiation=Mathf.Min(limit,before+dose);
            return actor.radiation!=before;
        }

        // UnitPlayer.heal(n, 2): rad −= n, not below 0; a negative cure (Rad-Cola hrad −33) adds radiation.
        public static void Cure(ActorState actor,float amount)
        {
            if(!float.IsFinite(amount)) throw new ArgumentOutOfRangeException(nameof(amount),$"Некорректное лечение радиации: actor={actor?.id}, {amount}.");
            actor.radiation=Mathf.Clamp(actor.radiation-amount,0,FullHealth(actor));
        }

        // After a revival (down → up): rad is cut to RevivedLimit. Returns whether it changed.
        public static bool LimitAfterRevival(ActorState actor)
        {
            if(actor==null || !actor.player || actor.down) return false;
            float limit=RevivalRadiationLimit(actor);
            if(actor.radiation<=limit) return false;
            actor.radiation=limit;return true;
        }
    }
}
