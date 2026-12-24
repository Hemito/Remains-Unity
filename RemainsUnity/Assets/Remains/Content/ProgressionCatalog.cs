using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public enum WeaponRequirementFailure : byte { None, Skill, Level, MagicUnavailable }

    public sealed class ProgressionCatalog
    {
        private readonly Dictionary<string, bool> skills;
        private readonly Dictionary<string, Perk> perks;
        private readonly Dictionary<string, string[][]> descriptionVariables;
        private readonly Dictionary<string, int> defeatExperience;
        private readonly float fastReloadMultiplier;
        private readonly float commandoFlatDamage;
        private readonly float blastRadiusMultiplier;
        private readonly float sapperMineDamageMultiplier;
        private readonly float friendlyExplosionDamageMultiplier;
        private readonly float meleeMasterSpeedBonus;
        private readonly float energyAmmoRecycleChance;
        private readonly float disintegrationChance;
        private readonly float stunningKnockMultiplier,shotKnockMultiplier,stunningSeconds;
        private readonly float normalWeaponSlow,trainedWeaponSlow,normalAimSpeed,trainedAimSpeed;
        private readonly float footstepNoiseBase,footstepNoisePerRank;
        private readonly float sneakPerPoint;
        private readonly Dictionary<string,(float basic,float trained)> accuracyStance=new(StringComparer.Ordinal);
        private readonly Dictionary<string,float> weaponPrecisionPerks=new(StringComparer.Ordinal);
        private readonly float[] headTraumaPrecision=new float[4],headTraumaAimError=new float[4];
        private readonly float organScalePerRank;
        private readonly float actionBonus,pistolCost;
        private readonly float[] planCosts;
        private readonly Dictionary<string,(float cost,int count)> plans=new(StringComparer.Ordinal);
        private readonly float precisionPotionPerRank,dexterityPerRank,dexterityPotionPerRank;
        private readonly bool grenadeSensorBase,grenadeSensorWithPerk;
        private readonly float powerKickDamageBonus;
        private readonly float baseKickDestruction,powerKickDestruction;
        private readonly float criticalChancePerRank,criticalDamageBonus,rifleCriticalChance;
        private readonly float lifeHealthPerRank;
        private readonly float spiritManaPerRank;
        private readonly float[] torsoTraumaHealthScale = new float[4];
        private readonly (float outgoing,float incoming)[] bloodTraumaDamageScale = new (float,float)[4];
        private readonly float potionCriticalChancePerRank;
        private readonly float potionMeleeDamagePerRank;
        private readonly float potionRunSpeedPerRank;
        private readonly float elementalPotionDamagePerRank;
        private readonly (float spellDamage,float liftMass)[] manaTraumaScales = new (float,float)[5];
        private readonly float sneakCriticalChancePerRank;
        private readonly float meleeReachScalePerRank;
        private readonly float meleeFollowBaseSpeed,meleeFollowSpeedPerRank;
        private readonly float airJumpBaseSpeed,airJumpSpeedPerRank;
        private readonly float potionPoisonResistance,potionBleedResistance,potionRadiationDelta;
        private readonly decimal[] fortuneCapsMultipliers=new decimal[3],fortuneBitMultipliers=new decimal[3];
        private readonly Dictionary<string,float> armorPiercingPerks = new(StringComparer.Ordinal);
        private readonly float plasmaShotSpeed;
        private readonly float hardnessRecoilMultiplier;
        private readonly int basicHackAttempts, coolHackAttempts;
        private readonly float infiltratorWear, infiltratorPinBreak;
        private readonly float manaRecoveryFloorPerMagicRank,spellDownPerRank;
        private readonly float[] warlockManaMultipliers = new float[4];
        private readonly float trapVisibilityPerRank;
        private readonly int baseMineDisarmRating, mineDisarmRatingPerRank;
        private readonly int baseRepairRating, repairRatingPerRank;
        private readonly double baseJamMultiplier, repairJamMultiplier;
        private readonly double baseRepairMultiplier, repairMultiplierPerPoint;
        private readonly float baseArmorWearMultiplier,durableArmorWearMultiplier;
        private readonly float staminaPerkCost, staminaPotionPerRank;
        private readonly (float cost,float recovery)[] staminaTrauma=new (float,float)[4];
        private readonly int lightStepTrapActivation;
        private readonly float[] medicineHealth;
        private readonly float baseHealing, healingPerPoint, metabolismHealing, metabolismSpeed;
        private readonly float skinPerRank, vulnerabilityPerSurvivalPoint, vulnerabilityPerDefenseRank;
        private readonly float damagePerAttackRank;
        private readonly float damageAgainstAlicorns;
        private readonly float damageAgainstInsects;
        private readonly float damageAgainstRobots;
        private readonly float damageAgainstMonsters, damageAgainstZombies, diaryZombieBonus;
        private readonly float damageAgainstPonies;
        [Flags]
        private enum CreatureDamageTraits { None=0, Insect=1, Robot=2, Monster=4, Zombie=8, Pony=16 }
        private Dictionary<string, (CreatureDamageTraits traits, float levitationSeconds, float dexterity, float maxHealth,float observation,float wallDamage)> creatureProgressionTraits;
        private readonly float jumpSpeedBonusFraction;
        private readonly (int level,float duration,float dependence) stimulantPerks;
        public (int level,float duration,float dependence) StimulantModifiers(CharacterProgression progress)
        {
            bool combat=progress.perks.GetValueOrDefault("fightstim")>0;
            return (combat?stimulantPerks.level:1,progress.perks.GetValueOrDefault("longtime")>0?stimulantPerks.duration:1f,
                combat?stimulantPerks.dependence:1f);
        }
        private readonly (float walk,float run,float jumpDelta)[] legTraumaMotion = new (float,float,float)[4];
        private readonly float environmentalRadiationDelta;
        private readonly float radiationChildProtectedHealth;
        private readonly Dictionary<string, (string perk, float resistance)> typedResistances;
        private readonly float telekinesisManaPerPoint;
        private readonly float crouchedRecognitionPerRank;
        private readonly float[] telekinesisMassGrowth = new float[6];
        private readonly float[] telekinesisFreeMassScale = new float[6];
        private readonly int[] escapeFrames=new int[6];
        internal float EscapeSeconds(CharacterProgression progress,string caster)
        {
            int ticks=escapeFrames[SkillRank(progress,"tele")];
            if(caster is "alicorn1" or "alicorn3")ticks/=2;
            return (ticks-1)/30f;
        }
        private readonly float[] telekinesisResponseScale = new float[6];
        private readonly float telekinesisBaseSpeed;
        private readonly float telekinesisSpeedPerRank;
        private readonly float telekinesisMasterRangeScale;
        private readonly float[] livingLevitationScale = new float[6];
        private readonly (float impulseSpeed, float manaPerKg)[] telekineticThrows = new (float, float)[3];
        private readonly float[] headTraumaManaMultipliers = new float[4];
        private readonly float[] headTraumaMeleeSpeeds = new float[4];
        private readonly Dictionary<int,(string id,float delta)> weaponSkills;
        private Dictionary<string,(int group,int rank,int level,bool strictThrowRank,string perk,float critChance,float critDamage,float heldMass,int recoil,float precision,float nearRange,float knockback,float turnPerTick,float shine)> weaponRequirements;
        private readonly Dictionary<string,(float spread,float damage)> weaponPerkMultipliers = new(StringComparer.Ordinal);
        private readonly struct Requirement
        {
            public readonly string Id;
            public readonly int Rank, Increment;
            public Requirement(string id, int rank, int increment)
            {
                Id = id;
                Rank = rank;
                Increment = increment;
            }

            public long AtPerkRank(int ownedRank) => Rank + (long)ownedRank * Increment;
        }

        private readonly struct Perk
        {
            public readonly bool Purchasable;
            public readonly int MaxRank;
            public readonly Requirement[] Requirements;
            public Perk(bool purchasable, int maxRank, Requirement[] requirements)
            {
                Purchasable = purchasable;
                MaxRank = maxRank;
                Requirements = requirements;
            }
        }

        public const string Resource = "Content/progression-original";
        private static ProgressionCatalog original;
        public static ProgressionCatalog Original => original ??= LoadOriginal();

        private static ProgressionCatalog LoadOriginal()
        {
            var asset = GameAssets.Load<TextAsset>(Resource);
            if (asset == null) throw new InvalidOperationException($"Не найден каталог прогрессии {Resource}.");
            return new ProgressionCatalog(XElement.Parse(asset.text));
        }

        private readonly Dictionary<string,(string skill,float initial,float delta)> alicornBonuses=new();
        private readonly float[] alicornRunMana=new float[6];
        internal float SuitRunMana(CharacterProgression progress)=>alicornRunMana[SkillRank(progress,"tele")];
        internal float SuitBonus(CharacterProgression progress,string id)
        {
            var bonus=alicornBonuses[id];
            return bonus.initial+bonus.delta*SkillRank(progress,bonus.skill);
        }

        private ProgressionCatalog(XElement root)
        {
            foreach(var skill in root.Elements("skill"))
                foreach(var effect in skill.Elements("sk"))
                    if(Id(effect) is "alicornSkin" or "alicornHeal" or "alicornVulner" or "alicornDexter" or "alicornFlyMult" or "alicornPortMana" or "alicornShitHP")
                        alicornBonuses.Add(Id(effect),(Id(skill),(float)effect.Attribute("v0"),LinearDelta(skill,Id(effect))));
            var runMana=root.Elements("skill").Single(skill=>Id(skill)=="tele").Elements("sk").Single(sk=>Id(sk)=="alicornRunMana");
            for(int rank=0;rank<alicornRunMana.Length;rank++)
            {
                float value=(float)runMana.Attribute("v"+rank);
                if(!float.IsFinite(value) || value<=0)throw new InvalidOperationException("Расход маны в полёте, ранг "+rank);
                alicornRunMana[rank]=value;
            }
            XElement Effect(string perk,string effect)=>root.Elements("perk").Single(node=>Id(node)==perk)
                .Elements("sk").Single(node=>Id(node)==effect);
            actionBonus=(float)Effect("action","maxOd").Attribute("vd");
            pistolCost=(float)Effect("pistol","pistolCons").Attribute("v1");
            var logic=Effect("mathlogic","satsMult");
            planCosts=new[]{1f,(float)logic.Attribute("v1"),(float)logic.Attribute("v2")};
            organScalePerRank=(float)Effect("potion_dskel","organMultPot").Attribute("vd");
            stimulantPerks=((int)Effect("fightstim","himLevel").Attribute("v1"),
                (float)Effect("longtime","himTimeMult").Attribute("v1"),(float)Effect("fightstim","himBadMult").Attribute("v1"));
            var weaponSlow=Effect("bigsize","bigGunsSlow");
            normalWeaponSlow=(float)weaponSlow.Attribute("v0");
            trainedWeaponSlow=(float)weaponSlow.Attribute("v1");
            var aimSpeed=Effect("bigsize","drotMult");
            normalAimSpeed=(float)aimSpeed.Attribute("v0");
            trainedAimSpeed=(float)aimSpeed.Attribute("v1");
            if(!float.IsFinite(normalWeaponSlow) || normalWeaponSlow<0f ||
                !float.IsFinite(trainedWeaponSlow) || trainedWeaponSlow<0f ||
                !float.IsFinite(normalAimSpeed) || normalAimSpeed<=0f ||
                !float.IsFinite(trainedAimSpeed) || trainedAimSpeed<=0f)
                throw new InvalidOperationException("Некорректные эффекты перка bigsize.");
            stunningKnockMultiplier=(float)Effect("stunning","stunningKnock").Attribute("v1");
            shotKnockMultiplier=(float)Effect("shot","shotKnock").Attribute("v1");
            stunningSeconds=(float)Effect("stunning","stunningStun").Attribute("v1")/30f;
            if(!float.IsFinite(stunningKnockMultiplier) || stunningKnockMultiplier<1f ||
                !float.IsFinite(shotKnockMultiplier) || shotKnockMultiplier<1f ||
                !float.IsFinite(stunningSeconds) || stunningSeconds<=0f)
                throw new InvalidOperationException("Некорректные эффекты импульса или оглушения.");
            foreach(var (perk,effect) in new[]{("rungun","runPenalty"),("rungun","jumpPenalty"),
                ("composure","backPenalty"),("composure","stayBonus")})
            {
                var values=Effect(perk,effect);
                accuracyStance.Add(effect,((float)values.Attribute("v0"),(float)values.Attribute("v1")));
            }
            foreach(var (tag,perk) in new[]{("pistol","pistol"),("commando","hardness"),("plasma","plasma")})
                weaponPrecisionPerks.Add(tag,(float)Effect(perk,tag+"Prec").Attribute("v1"));
            precisionPotionPerRank=(float)Effect("potion_prec","allPrecMult").Attribute("vd");
            dexterityPerRank=(float)Effect("dexter","dexter").Attribute("vd");
            dexterityPotionPerRank=(float)Effect("potion_dexter","dexter").Attribute("vd");
            headTraumaPrecision[0]=1f;
            for(int rank=1;rank<headTraumaPrecision.Length;rank++)
            {
                headTraumaPrecision[rank]=(float)Effect("trauma_head","allPrecMult").Attribute("v"+rank);
                headTraumaAimError[rank]=(float)Effect("trauma_head","mazilAdd").Attribute("v"+rank);
            }
            skills = root.Elements("skill").ToDictionary(Id, node => (int?)node.Attribute("post") == 1, StringComparer.Ordinal);
            commandoFlatDamage=(float)root.Elements("perk").Single(perk=>Id(perk)=="commando")
                .Elements("sk").Single(effect=>Id(effect)=="commandoDet").Attribute("v1");
            if(!float.IsFinite(commandoFlatDamage) || commandoFlatDamage<0f)
                throw new InvalidOperationException("Некорректная прибавка к урону перка commando.");
            blastRadiusMultiplier=(float)root.Elements("perk").Single(perk=>Id(perk)=="zona")
                .Elements("sk").Single(effect=>Id(effect)=="explRadMult").Attribute("v1");
            if(!float.IsFinite(blastRadiusMultiplier) || blastRadiusMultiplier<=0f)
                throw new InvalidOperationException("Некорректный множитель радиуса взрыва перка zona.");
            plasmaShotSpeed = (float)root.Elements("perk").Single(perk => Id(perk) == "plasma")
                .Elements("sk").Single(effect => Id(effect) == "plasmaSpeed").Attribute("v1");
            if (!float.IsFinite(plasmaShotSpeed) || plasmaShotSpeed <= 0f)
                throw new InvalidOperationException("Некорректный множитель скорости перка plasma.");
            hardnessRecoilMultiplier = (float)root.Elements("perk").Single(perk => Id(perk) == "hardness")
                .Elements("sk").Single(effect => Id(effect) == "recoilMult").Attribute("v1");
            if (!float.IsFinite(hardnessRecoilMultiplier) || hardnessRecoilMultiplier <= 0f || hardnessRecoilMultiplier > 1f)
                throw new InvalidOperationException("Некорректный множитель отдачи перка hardness.");
            var hackAttempts = root.Elements("perk").Single(perk => Id(perk) == "coolhacker")
                .Elements("sk").Single(effect => Id(effect) == "hackAtt");
            basicHackAttempts = (int)hackAttempts.Attribute("v0");
            coolHackAttempts = (int)hackAttempts.Attribute("v1");
            if (basicHackAttempts <= 0 || coolHackAttempts < basicHackAttempts)
                throw new InvalidOperationException("Некорректное число попыток перка coolhacker.");
            var infiltrator = root.Elements("perk").Single(perk => Id(perk) == "infiltrator");
            infiltratorWear = (float)infiltrator.Elements("sk").Single(effect => Id(effect) == "lockAtt").Attribute("v1");
            infiltratorPinBreak = (float)infiltrator.Elements("sk").Single(effect => Id(effect) == "pinBreak").Attribute("v1");
            if (!float.IsFinite(infiltratorWear) || infiltratorWear < 0f || infiltratorWear > 1f ||
                !float.IsFinite(infiltratorPinBreak) || infiltratorPinBreak < 0f || infiltratorPinBreak > 1f)
                throw new InvalidOperationException("Некорректные множители перка infiltrator.");
            // Original mana is 0–1000 and recManaMin applies at 30 ticks per second.
            spellDownPerRank=LinearDelta(root.Elements("skill").Single(skill=>Id(skill)=="magic"),"spellDown");
            manaRecoveryFloorPerMagicRank = LinearDelta(root.Elements("skill").Single(skill => Id(skill) == "magic"),
                "recManaMin") * 30f / 10f;
            if (manaRecoveryFloorPerMagicRank < 0f)
                throw new InvalidOperationException("Некорректный минимум восстановления маны навыка magic.");
            var warlock = root.Elements("perk").Single(perk => Id(perk) == "warlock")
                .Elements("sk").Single(effect => Id(effect) == "warlockDManaMult");
            for (int rank = 0; rank < warlockManaMultipliers.Length; rank++)
            {
                float multiplier = (float)warlock.Attribute("v" + rank);
                if (!float.IsFinite(multiplier) || multiplier <= 0f || multiplier > 1f)
                    throw new InvalidOperationException($"Некорректный расход маны перка warlock: ранг {rank}.");
                warlockManaMultipliers[rank] = multiplier;
            }
            var jumpEffect = root.Elements("perk").Single(perk => Id(perk) == "jump")
                .Elements("sk").Single(effect => Id(effect) == "jumpdy");
            // Pers.setParameters initializes the original player's jumpdy to 12.
            jumpSpeedBonusFraction = (float)jumpEffect.Attribute("v1") / 12f;
            if (!float.IsFinite(jumpSpeedBonusFraction) || jumpSpeedBonusFraction < 0f)
                throw new InvalidOperationException("Некорректная прибавка скорости прыжка перка jump.");
            var environmentalPerk = root.Elements("perk").Single(perk => Id(perk) == "envir");
            radiationChildProtectedHealth = (float)root.Elements("perk").Single(perk => Id(perk) == "radchild")
                .Elements("sk").Single(effect => Id(effect) == "radChild").Attribute("v1");
            if (!float.IsFinite(radiationChildProtectedHealth) || radiationChildProtectedHealth < 0f || radiationChildProtectedHealth > 1f)
                throw new InvalidOperationException("Некорректная защищённая доля здоровья перка radchild.");
            environmentalRadiationDelta = (float)environmentalPerk.Elements("sk").Single(effect => Id(effect) == "radX").Attribute("v1");
            typedResistances = new(StringComparer.Ordinal);
            foreach (var perk in root.Elements("perk").Where(perk => (int?)perk.Attribute("tip") == 1))
                foreach (var effect in perk.Elements("sk").Where(effect => (string)effect.Attribute("tip") == "res"))
                {
                    int damageId = (int)effect.Attribute("id");
                    float resistance = (float)effect.Attribute("v1");
                    if (!float.IsFinite(resistance) || resistance < 0f || resistance > 1f)
                        throw new InvalidOperationException($"Некорректное сопротивление перка {Id(perk)}: тип урона {damageId}.");
                    typedResistances.Add(DamageTypes.FromOriginal(damageId), (Id(perk), resistance));
                }
            if (!float.IsFinite(environmentalRadiationDelta) || environmentalRadiationDelta < -1f || environmentalRadiationDelta > 0f)
                throw new InvalidOperationException("Некорректная поправка к дозе радиации перка envir.");
            var alicornEffect = root.Elements("perk").Single(perk => Id(perk) == AlicornBookPerk)
                .Elements("sk").Single(effect => Id(effect) == "damAlicorn");
            damageAgainstAlicorns = (float)alicornEffect.Attribute("v1");
            damageAgainstInsects = (float)root.Elements("perk").Single(perk => Id(perk) == "entomolog")
                .Elements("sk").Single(effect => Id(effect) == "damInsect").Attribute("v1");
            if (!float.IsFinite(damageAgainstInsects) || damageAgainstInsects <= 0f)
                throw new InvalidOperationException("Некорректный множитель урона перка entomolog.");
            damageAgainstRobots = (float)root.Elements("perk").Single(perk => Id(perk) == "robot")
                .Elements("sk").Single(effect => Id(effect) == "damRobot").Attribute("v1");
            if (!float.IsFinite(damageAgainstRobots) || damageAgainstRobots <= 0f)
                throw new InvalidOperationException("Некорректный множитель урона перка robot.");
            var purifier = root.Elements("perk").Single(perk => Id(perk) == "purifier");
            damageAgainstPonies = (float)root.Elements("perk").Single(perk => Id(perk) == "anatomy")
                .Elements("sk").Single(effect => Id(effect) == "damPony").Attribute("v1");
            if (!float.IsFinite(damageAgainstPonies) || damageAgainstPonies <= 0f)
                throw new InvalidOperationException("Некорректный множитель урона перка anatomy.");
            damageAgainstMonsters = (float)purifier.Elements("sk").Single(effect => Id(effect) == "damMonster").Attribute("v1");
            damageAgainstZombies = 1f + (float)purifier.Elements("sk").Single(effect => Id(effect) == "damZombie").Attribute("v1");
            diaryZombieBonus = (float)root.Elements("perk").Single(perk => Id(perk) == DiaryPerk)
                .Elements("sk").Single(effect => Id(effect) == "damZombie" && (string)effect.Attribute("ref") == "add").Attribute("v1");
            if (!float.IsFinite(diaryZombieBonus) || diaryZombieBonus <= 0f)
                throw new InvalidOperationException("Некорректный бонус дневника dam_zombie.");
            if (!float.IsFinite(damageAgainstMonsters) || damageAgainstMonsters <= 0f ||
                !float.IsFinite(damageAgainstZombies) || damageAgainstZombies <= 0f)
                throw new InvalidOperationException("Некорректные множители урона перка purifier.");
            if (!float.IsFinite(damageAgainstAlicorns) || damageAgainstAlicorns <= 0)
                throw new InvalidOperationException($"Некорректный множитель урона перка {AlicornBookPerk}.");
            var sneak = root.Elements("skill").Single(skill => Id(skill) == "sneak");
            sneakPerPoint=LinearDelta(sneak,"sneak");
            var footstepNoise=sneak.Elements("sk").Single(effect=>Id(effect)=="noiseRun");
            footstepNoiseBase=(float)footstepNoise.Attribute("v0");
            footstepNoisePerRank=LinearDelta(sneak,"noiseRun");
            var lurk = sneak.Elements("sk").Single(effect => Id(effect) == "sneakLurk");
            float baseLurk = (float)lurk.Attribute("v0");
            float lurkDelta = LinearDelta(sneak, "sneakLurk");
            if (!float.IsFinite(baseLurk) || baseLurk <= 0 || lurkDelta < 0)
                throw new InvalidOperationException("Некорректная кривая скрытности в приседе.");
            crouchedRecognitionPerRank = lurkDelta / baseLurk;
            var telekinesis = root.Elements("skill").Single(skill => Id(skill) == "tele");
            elementalPotionDamagePerRank = LinearDelta(root.Elements("perk").Single(perk => Id(perk) == "potion_elements"),"spellsDamMult");
            if(elementalPotionDamagePerRank<0f)
                throw new InvalidOperationException("Некорректная прибавка магического урона от зелья.");
            var manaTrauma = root.Elements("perk").Single(perk=>Id(perk)=="trauma_mana");
            var manaTraumaDamage=manaTrauma.Elements("sk").Single(effect=>Id(effect)=="spellsDamMult");
            var manaTraumaMass=manaTrauma.Elements("sk").Single(effect=>Id(effect)=="maxTeleMassa");
            manaTraumaScales[0]=(1f,1f);
            for(int rank=1;rank<manaTraumaScales.Length;rank++)
            {
                string key="v"+rank;
                float damage=(float)manaTraumaDamage.Attribute(key),liftScale=(float)manaTraumaMass.Attribute(key);
                if(!float.IsFinite(damage) || damage<0f || damage>1f || !float.IsFinite(liftScale) || liftScale<=0f || liftScale>1f)
                    throw new InvalidOperationException($"Некорректные параметры магической травмы: ранг={rank}.");
                manaTraumaScales[rank]=(damage,liftScale);
            }
            var legs = root.Elements("perk").Single(perk => Id(perk) == "trauma_legs").Elements("sk").ToArray();
            var legWalk=legs.Single(effect=>Id(effect)=="allSpeedMult");
            var legRun=legs.Single(effect=>Id(effect)=="runSpeedMult");
            var legJump=legs.Single(effect=>Id(effect)=="jumpdy");
            legTraumaMotion[0]=(1f,1f,0f);
            for(int rank=1;rank<legTraumaMotion.Length;rank++)
            {
                string key="v"+rank;
                float walk=(float)legWalk.Attribute(key),run=(float)legRun.Attribute(key),jump=(float)legJump.Attribute(key)/12f;
                if(!float.IsFinite(walk) || walk<=0f || walk>1f || !float.IsFinite(run) || run<=0f || run>1f ||
                    !float.IsFinite(jump) || jump<=-1f || jump>0f)
                    throw new InvalidOperationException($"Некорректные параметры движения при травме ног: ранг={rank}.");
                legTraumaMotion[rank]=(walk,run,jump);
            }
            var bloodTrauma = root.Elements("perk").Single(perk => Id(perk) == "trauma_blood");
            var outgoingBlood = bloodTrauma.Elements("sk").Single(effect => Id(effect) == "allDamMult");
            var incomingBlood = bloodTrauma.Elements("sk").Single(effect => Id(effect) == "allVulnerMult");
            bloodTraumaDamageScale[0]=(1f,1f);
            for(int rank=1;rank<bloodTraumaDamageScale.Length;rank++)
            {
                string value="v"+rank;
                float outgoing=(float)outgoingBlood.Attribute(value),incoming=(float)incomingBlood.Attribute(value);
                if(!float.IsFinite(outgoing) || outgoing<0f || outgoing>1f || !float.IsFinite(incoming) || incoming<1f)
                    throw new InvalidOperationException($"Некорректные множители урона при кровопотере: ранг={rank}.");
                bloodTraumaDamageScale[rank]=(outgoing,incoming);
            }
            var melee = root.Elements("skill").Single(skill => Id(skill) == "melee");
            var reach = melee.Elements("sk").Single(effect => Id(effect) == "meleeR");
            float baseReach = (float)reach.Attribute("v0");
            float reachDelta = LinearDelta(melee,"meleeR");
            if (!float.IsFinite(baseReach) || baseReach <= 0f || reachDelta < 0f)
                throw new InvalidOperationException("Некорректный радиус удержания оружия ближнего боя.");
            meleeReachScalePerRank = reachDelta/baseReach;
            sneakCriticalChancePerRank = LinearDelta(root.Elements("skill").Single(skill => Id(skill) == "sneak"),"critInvis");
            if (sneakCriticalChancePerRank < 0f || sneakCriticalChancePerRank > 1f)
                throw new InvalidOperationException("Некорректный шанс скрытного критического попадания.");
            lifeHealthPerRank = LinearDelta(root.Elements("perk").Single(perk => Id(perk) == "life"),"maxhp");
            spiritManaPerRank = LinearDelta(root.Elements("perk").Single(perk => Id(perk) == "spirit"),"inMaxMana");
            if(spiritManaPerRank<=0)
                throw new InvalidOperationException("Некорректная прибавка магической силы для перка spirit.");
            var torsoHealth = root.Elements("perk").Single(perk => Id(perk) == "trauma_tors")
                .Elements("sk").Single(effect => Id(effect) == "maxhp");
            torsoTraumaHealthScale[0]=1f;
            for(int rank=1;rank<torsoTraumaHealthScale.Length;rank++)
            {
                float scale=(float)torsoHealth.Attribute("v"+rank);
                if(!float.IsFinite(scale) || scale<=0f || scale>torsoTraumaHealthScale[rank-1])
                    throw new InvalidOperationException($"Некорректный предел здоровья при травме корпуса: ранг={rank}.");
                torsoTraumaHealthScale[rank]=scale;
            }
            potionCriticalChancePerRank = LinearDelta(root.Elements("perk").Single(perk => Id(perk) == "potion_crit"),"critCh");
            potionMeleeDamagePerRank = LinearDelta(root.Elements("perk").Single(perk => Id(perk) == "potion_might"),"meleeDamMult");
            potionRunSpeedPerRank = LinearDelta(root.Elements("perk").Single(perk => Id(perk) == "potion_speed"),"runSpeedMult");
            if (potionRunSpeedPerRank < 0f)
                throw new InvalidOperationException("Некорректная прибавка скорости бега от зелья.");
            var immunity = root.Elements("perk").Single(perk => Id(perk) == "potion_immun");
            potionPoisonResistance = LinearDelta(immunity,"12");
            potionBleedResistance = LinearDelta(immunity,"13");
            potionRadiationDelta = LinearDelta(immunity,"radX");
            if (potionPoisonResistance < 0f || potionBleedResistance < 0f || potionRadiationDelta > 0f)
                throw new InvalidOperationException("Некорректные множители зелья иммунитета.");
            if (lifeHealthPerRank < 0f)
                throw new InvalidOperationException("Некорректная прибавка здоровья для перка life.");
            if (potionCriticalChancePerRank < 0f || potionCriticalChancePerRank > 1f)
                throw new InvalidOperationException("Некорректная прибавка шанса крита от зелья.");
            if (potionMeleeDamagePerRank < 0f)
                throw new InvalidOperationException("Некорректная прибавка урона ближнего оружия от зелья.");
            criticalChancePerRank = LinearDelta(root.Elements("perk").Single(perk => Id(perk) == "critch"),"critCh");
            criticalDamageBonus = (float)root.Elements("perk").Single(perk => Id(perk) == "critdam")
                .Elements("sk").Single(effect => Id(effect) == "critDamMult").Attribute("v1");
            rifleCriticalChance = (float)root.Elements("perk").Single(perk => Id(perk) == "rifle")
                .Elements("sk").Single(effect => Id(effect) == "rifleCritch").Attribute("v1");
            if (!float.IsFinite(criticalDamageBonus) || criticalDamageBonus < 0 ||
                !float.IsFinite(rifleCriticalChance) || rifleCriticalChance < 0 || rifleCriticalChance > 1)
                throw new InvalidOperationException("Некорректные бонусы критического попадания.");
            var powerKick = root.Elements("perk").Single(perk => Id(perk) == "powerkick");
            powerKickDamageBonus = (float)powerKick.Elements("sk").Single(effect => Id(effect) == "punchDamMult").Attribute("v1");
            var kickDestruction = powerKick.Elements("sk").Single(effect => Id(effect) == "kickDestroy");
            baseKickDestruction = (float)kickDestruction.Attribute("v0");
            powerKickDestruction = (float)kickDestruction.Attribute("v1");
            if(!float.IsFinite(baseKickDestruction) || !float.IsFinite(powerKickDestruction) ||
                baseKickDestruction<=0 || powerKickDestruction<baseKickDestruction)
                throw new InvalidOperationException("Некорректная сила разрушения перка powerkick.");
            if (!float.IsFinite(powerKickDamageBonus) || powerKickDamageBonus < 0f)
                throw new InvalidOperationException("Некорректная прибавка урона перка powerkick.");
            foreach (string id in new[] {"acute","shot","perf"})
            {
                float bonus = (float)root.Elements("perk").Single(perk => Id(perk) == id)
                    .Elements("sk").Single(effect => Id(effect) == id + "Pier").Attribute("v1");
                if (!float.IsFinite(bonus) || bonus < 0f)
                    throw new InvalidOperationException($"Некорректное бронепробитие перка {id}.");
                armorPiercingPerks.Add(id,bonus);
            }
            energyAmmoRecycleChance = (float)root.Elements("perk").Single(perk => Id(perk) == "recyc")
                .Elements("sk").Single(effect => Id(effect) == "recyc").Attribute("v1");
            if (!float.IsFinite(energyAmmoRecycleChance) || energyAmmoRecycleChance < 0f || energyAmmoRecycleChance > 1f)
                throw new InvalidOperationException("Некорректный шанс сохранения энергозаряда для перка recyc.");
            disintegrationChance = (float)root.Elements("perk").Single(perk => Id(perk) == "desintegr")
                .Elements("sk").Single(effect => Id(effect) == "desintegr").Attribute("v1");
            if (!float.IsFinite(disintegrationChance) || disintegrationChance is < 0f or > 1f)
                throw new InvalidOperationException("Некорректный шанс дезинтеграции у перка desintegr.");
            var grenadeSensor=root.Elements("perk").Single(perk=>Id(perk)=="grenader")
                .Elements("sk").Single(effect=>Id(effect)=="grenader");
            int baseSensor=(int)grenadeSensor.Attribute("v0"),perkSensor=(int)grenadeSensor.Attribute("v1");
            if(baseSensor is not (0 or 1) || perkSensor is not (0 or 1))
                throw new InvalidOperationException("Некорректное состояние датчика гранаты у перка grenader.");
            grenadeSensorBase=baseSensor==1;
            grenadeSensorWithPerk=perkSensor==1;
            foreach(var (effect,multipliers) in new[]{("capsMult",fortuneCapsMultipliers),("bitsMult",fortuneBitMultipliers)})
            {
                var fortune=Effect("fortune",effect);
                for(int rank=0;rank<multipliers.Length;rank++)
                {
                    decimal multiplier=(decimal)fortune.Attribute("v"+rank);
                    if(rank==0?multiplier!=1m:multiplier<multipliers[rank-1])
                        throw new InvalidOperationException($"Некорректный множитель fortune: effect={effect}, ранг={rank}.");
                    multipliers[rank]=multiplier;
                }
            }
            meleeMasterSpeedBonus = (float)root.Elements("perk").Single(perk => Id(perk) == "mmaster")
                .Elements("sk").Single(effect => Id(effect) == "meleeSpdMult").Attribute("v1");
            if (!float.IsFinite(meleeMasterSpeedBonus) || meleeMasterSpeedBonus < 0f)
                throw new InvalidOperationException("Некорректная прибавка скорости мастера ближнего боя.");
            sapperMineDamageMultiplier = (float)root.Elements("perk").Single(perk => Id(perk) == "sapper")
                .Elements("sk").Single(effect => Id(effect) == "sapper").Attribute("v1");
            if (!float.IsFinite(sapperMineDamageMultiplier) || sapperMineDamageMultiplier < 1f)
                throw new InvalidOperationException("Некорректный множитель урона мины для перка «Сапёр».");
            friendlyExplosionDamageMultiplier = (float)root.Elements("perk").Single(perk => Id(perk) == "friendly")
                .Elements("sk").Single(effect => Id(effect) == "autoExpl").Attribute("v1");
            if (!float.IsFinite(friendlyExplosionDamageMultiplier) ||
                friendlyExplosionDamageMultiplier < 0f || friendlyExplosionDamageMultiplier > 1f)
                throw new InvalidOperationException("Некорректный множитель урона от взрывов игроков для перка friendly.");
            const float sourceSpeedToMetersPerSecond = 30f / (float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
            var meleeFollow=melee.Elements("sk").Single(effect=>Id(effect)=="meleeRun");
            meleeFollowBaseSpeed=(float)meleeFollow.Attribute("v0")*sourceSpeedToMetersPerSecond;
            meleeFollowSpeedPerRank=LinearDelta(melee,"meleeRun")*sourceSpeedToMetersPerSecond;
            if(!float.IsFinite(meleeFollowBaseSpeed) || meleeFollowBaseSpeed<=0f || meleeFollowSpeedPerRank<0f)
                throw new InvalidOperationException("Некорректная скорость ведения ближнего оружия.");
            var airJump=telekinesis.Elements("sk").Single(effect=>Id(effect)=="djumpdy");
            airJumpBaseSpeed=(float)airJump.Attribute("v0")*sourceSpeedToMetersPerSecond;
            airJumpSpeedPerRank=LinearDelta(telekinesis,"djumpdy")*sourceSpeedToMetersPerSecond;
            if(!float.IsFinite(airJumpBaseSpeed) || airJumpBaseSpeed<=0f || airJumpSpeedPerRank<0f)
                throw new InvalidOperationException("Некорректная кривая скорости воздушного прыжка.");
            var range = root.Elements("perk").Single(perk => Id(perk) == "telemaster")
                .Elements("sk").Single(effect => Id(effect) == "teleDist");
            float baseRangeSquared = (float)range.Attribute("v0");
            float masterRangeSquared = (float)range.Attribute("v1");
            if (!float.IsFinite(baseRangeSquared) || baseRangeSquared <= 0f ||
                !float.IsFinite(masterRangeSquared) || masterRangeSquared < baseRangeSquared)
                throw new InvalidOperationException("Некорректная дальность мастера телекинеза.");
            telekinesisMasterRangeScale = Mathf.Sqrt(masterRangeSquared / baseRangeSquared);
            var throwPerk = root.Elements("perk").Single(perk => Id(perk) == "telethrow");
            var throwForce = throwPerk.Elements("sk").Single(effect => Id(effect) == "throwForce");
            var throwMana = throwPerk.Elements("sk").Single(effect => Id(effect) == "throwDmagic");
            var headTrauma = root.Elements("perk").Single(perk => Id(perk) == "trauma_head");
            var headTraumaMana = headTrauma.Elements("sk").Single(effect => Id(effect) == "allDManaMult");
            var headTraumaMelee = headTrauma.Elements("sk").Single(effect => Id(effect) == "meleeSpdMult");
            headTraumaManaMultipliers[0] = 1f;
            headTraumaMeleeSpeeds[0] = 1f;
            for (int rank = 1; rank < headTraumaManaMultipliers.Length; rank++)
            {
                float multiplier = (float)headTraumaMana.Attribute("v" + rank);
                if (!float.IsFinite(multiplier) || multiplier <= 0f)
                    throw new InvalidOperationException($"Некорректный расход маны при травме головы: ранг={rank}.");
                headTraumaManaMultipliers[rank] = multiplier;
                float swingSpeed = (float)headTraumaMelee.Attribute("v" + rank);
                if (!float.IsFinite(swingSpeed) || swingSpeed <= 0f || swingSpeed > 1f)
                    throw new InvalidOperationException($"Некорректная скорость удара при травме головы: ранг={rank}.");
                headTraumaMeleeSpeeds[rank] = swingSpeed;
            }
            for (int rank = 1; rank < telekineticThrows.Length; rank++)
            {
                string value = "v" + rank;
                float impulse = (float)throwForce.Attribute(value) * sourceSpeedToMetersPerSecond;
                // Source mass is kg / 50 and source mana 0–1000 maps to 0–100.
                float cost = (float)throwMana.Attribute(value) / 500f;
                if (!float.IsFinite(impulse) || impulse <= 0 || !float.IsFinite(cost) || cost <= 0)
                    throw new InvalidOperationException($"Некорректные параметры силового броска: ранг={rank}.");
                telekineticThrows[rank] = (impulse, cost);
            }
            var speed = telekinesis.Elements("sk").Single(effect => Id(effect) == "teleSpeed");
            telekinesisBaseSpeed = (float)speed.Attribute("v0") * sourceSpeedToMetersPerSecond;
            telekinesisSpeedPerRank = (float)speed.Attribute("vd") * sourceSpeedToMetersPerSecond;
            if (!float.IsFinite(telekinesisBaseSpeed) || telekinesisBaseSpeed <= 0 ||
                !float.IsFinite(telekinesisSpeedPerRank) || telekinesisSpeedPerRank < 0)
                throw new InvalidOperationException("Некорректный предел скорости телекинеза.");
            var acceleration = telekinesis.Elements("sk").Single(effect => Id(effect) == "teleAccel");
            var enemy=telekinesis.Elements("sk").Single(effect=>Id(effect)=="teleEnemy");
            var livingLevitation = telekinesis.Elements("sk").Single(effect => Id(effect) == "unitLevitMult");
            for (int rank = 0; rank < telekinesisResponseScale.Length; rank++)
            {
                float scale = (float)acceleration.Attribute("v" + rank);
                if (!float.IsFinite(scale) || scale < 1 ||
                    (rank > 0 && scale < telekinesisResponseScale[rank - 1]))
                    throw new InvalidOperationException($"Некорректное ускорение телекинеза: ранг={rank}.");
                telekinesisResponseScale[rank] = scale;
                escapeFrames[rank]=(int)enemy.Attribute("v"+rank);
                if(escapeFrames[rank]<4)throw new InvalidOperationException($"Некорректная длительность захвата teleEnemy, ранг {rank}.");
                float durationScale = (float)livingLevitation.Attribute("v" + rank);
                if (!float.IsFinite(durationScale) || durationScale <= 0 ||
                    (rank > 0 && durationScale < livingLevitationScale[rank - 1]))
                    throw new InvalidOperationException($"Некорректный множитель длительности телекинеза: ранг={rank}.");
                livingLevitationScale[rank] = durationScale;
            }
            var freeMass = telekinesis.Elements("sk").Single(effect => Id(effect) == "telePorog");
            float baseFreeMass = (float)freeMass.Attribute("v0");
            if (!float.IsFinite(baseFreeMass) || baseFreeMass <= 0f)
                throw new InvalidOperationException("Некорректный базовый порог бесплатного телекинеза.");
            for (int rank = 0; rank < telekinesisFreeMassScale.Length; rank++)
            {
                float scale = (float)freeMass.Attribute("v" + rank) / baseFreeMass;
                if (!float.IsFinite(scale) || scale < 1f)
                    throw new InvalidOperationException($"Некорректный порог бесплатного телекинеза: ранг {rank}.");
                telekinesisFreeMassScale[rank] = scale;
            }
            var telekinesisMana = telekinesis.Elements("sk").Single(effect => Id(effect) == "teleMult");
            float baseTelekinesisMana = (float)telekinesisMana.Attribute("v0");
            float telekinesisManaDelta = LinearDelta(telekinesis, "teleMult");
            if (!float.IsFinite(baseTelekinesisMana) || baseTelekinesisMana <= 0 ||
                baseTelekinesisMana + 20 * telekinesisManaDelta <= 0)
                throw new InvalidOperationException("Некорректная кривая расхода маны телекинеза.");
            telekinesisManaPerPoint = telekinesisManaDelta / baseTelekinesisMana;
            var mass = telekinesis.Elements("sk").Single(effect => Id(effect) == "maxTeleMassa");
            float firstMass = (float)mass.Attribute("v0");
            float lastMass = (float)mass.Attribute("v5");
            if (!float.IsFinite(firstMass) || !float.IsFinite(lastMass) || lastMass <= firstMass)
                throw new InvalidOperationException("Некорректные пределы кривой массы телекинеза.");
            for (int rank = 1; rank < telekinesisMassGrowth.Length; rank++)
            {
                float fraction = ((float)mass.Attribute("v" + rank) - firstMass) / (lastMass - firstMass);
                if (!float.IsFinite(fraction) || fraction < telekinesisMassGrowth[rank - 1] || fraction > 1)
                    throw new InvalidOperationException($"Некорректная кривая массы телекинеза: ранг={rank}.");
                telekinesisMassGrowth[rank] = fraction;
            }
            weaponSkills = root.Elements("skill")
                .SelectMany(skill => skill.Elements("sk").Where(effect => (string)effect.Attribute("tip") == "weap" &&
                    (int?)effect.Attribute("dop") == 1).Select(effect => (skill, effect)))
                .ToDictionary(pair => (int)pair.effect.Attribute("id"), pair => (Id(pair.skill), (float)pair.effect.Attribute("vd")));
            perks = root.Elements("perk").ToDictionary(Id, ReadPerk, StringComparer.Ordinal);
            perks.Add(VagueMemory,new Perk(true,1,Array.Empty<Requirement>()));
            perks.Add(GoodMemory,new Perk(true,1,new[]{new Requirement(VagueMemory,1,0)}));
            perks.Add(PerfectMemory,new Perk(true,1,new[]{new Requirement(GoodMemory,1,0)}));
            foreach(var perk in root.Elements("perk").Where(node=>Id(node) is "perf" or "laser" or "pyro"))
            {
                string id=Id(perk);
                float spread=(float?)perk.Elements("sk").SingleOrDefault(effect=>Id(effect)==id+"Dev")?.Attribute("v1")??1f;
                float damage=(float?)perk.Elements("sk").SingleOrDefault(effect=>Id(effect)==id+"Dam")?.Attribute("v1")??1f;
                if(!float.IsFinite(spread) || spread<=0f || !float.IsFinite(damage) || damage<=0f)
                    throw new InvalidOperationException($"Некорректные множители оружейного перка {id}.");
                weaponPerkMultipliers.Add(id,(spread,damage));
            }
            descriptionVariables = root.Elements().Where(node => node.Name == "skill" || node.Name == "perk")
                .Where(node => node.Element("textvar") != null)
                .ToDictionary(Id, DescriptionVariables.Read, StringComparer.Ordinal);
            defeatExperience = root.Elements("defeat").ToDictionary(Id, node => (int)node.Attribute("xp"), StringComparer.Ordinal);
            var reloadEffect = root.Elements("perk").Single(perk => Id(perk) == "fastreload")
                .Elements("sk").Single(effect => Id(effect) == "reloadMult");
            fastReloadMultiplier = (float)reloadEffect.Attribute("v1");
            if (!float.IsFinite(fastReloadMultiplier) || fastReloadMultiplier <= 0 || fastReloadMultiplier > 1)
                throw new InvalidOperationException("Некорректный множитель длительности у перка fastreload.");
            var explosives = root.Elements("skill").Single(skill => Id(skill) == "explosives");
            var disarm = explosives.Elements("sk").Single(effect => Id(effect) == "remine");
            baseMineDisarmRating = (int)disarm.Attribute("v0");
            mineDisarmRatingPerRank = (int)disarm.Attribute("vd");
            if (baseMineDisarmRating < 0 || mineDisarmRatingPerRank < 0)
                throw new InvalidOperationException("Некорректный рейтинг remine навыка explosives.");
            var repairSkill = root.Elements("skill").Single(skill => Id(skill) == "repair");
            var repair = repairSkill.Elements("sk").Single(effect => Id(effect) == "repair");
            var repairMultiplier=repairSkill.Elements("sk").Single(effect=>Id(effect)=="repairMult");
            baseRepairMultiplier=(double)repairMultiplier.Attribute("v0");
            repairMultiplierPerPoint=(double)repairMultiplier.Attribute("vd");
            var armorWear=Effect("durable","armorVulner");
            baseArmorWearMultiplier=(float)armorWear.Attribute("v0");
            durableArmorWearMultiplier=(float)armorWear.Attribute("v1");
            staminaPerkCost=(float)Effect("stamina","stamRun").Attribute("v1");
            staminaPotionPerRank=(float)Effect("potion_speed","stamRun").Attribute("vd");
            staminaTrauma[0]=(1,1);
            for(int rank=1;rank<staminaTrauma.Length;rank++)
                staminaTrauma[rank]=((float)Effect("trauma_tors","stamRun").Attribute("v"+rank),
                    (float)Effect("trauma_tors","stamRes").Attribute("v"+rank));
            baseRepairRating = (int)repair.Attribute("v0");
            var jam=Effect("remont","jammedMult");
            baseJamMultiplier=(double)jam.Attribute("v0");
            repairJamMultiplier=(double)jam.Attribute("v1");
            repairRatingPerRank = (int)repair.Attribute("vd");
            if (baseRepairRating < 0 || repairRatingPerRank < 0)
                throw new InvalidOperationException("Некорректный рейтинг навыка repair.");
            var visibility = explosives.Elements("sk").Single(effect => Id(effect) == "visiTrap");
            float baseVisibility = (float)visibility.Attribute("v0");
            float visibilityDelta = (float)visibility.Attribute("vd");
            if (!float.IsFinite(baseVisibility) || baseVisibility <= 0 || !float.IsFinite(visibilityDelta) || visibilityDelta < 0)
                throw new InvalidOperationException("Некорректная кривая visiTrap навыка explosives.");
            trapVisibilityPerRank = visibilityDelta / baseVisibility;
            lightStepTrapActivation = (int)root.Elements("perk").Single(perk => Id(perk) == "lightstep")
                .Elements("sk").Single(effect => Id(effect) == "activateTrap").Attribute("v1");
            if (lightStepTrapActivation is < 0 or > 2)
                throw new InvalidOperationException("Некорректный уровень активации ловушек у перка lightstep.");
            damagePerAttackRank = LinearDelta(root.Elements("skill").Single(skill => Id(skill) == "attack"), "allDamMult");
            if (damagePerAttackRank < 0 || !float.IsFinite(1 + 10 * damagePerAttackRank))
                throw new InvalidOperationException("Некорректный множитель навыка attack.");
            var survival = root.Elements("skill").Single(skill => Id(skill) == "survival");
            skinPerRank = LinearDelta(survival, "skin");
            vulnerabilityPerSurvivalPoint = LinearDelta(survival, "allVulnerMult");
            vulnerabilityPerDefenseRank = LinearDelta(root.Elements("skill").Single(skill => Id(skill) == "defense"), "allVulnerMult");
            if (skinPerRank < 0 || 1 + 20 * vulnerabilityPerSurvivalPoint < 0 || 1 + 10 * vulnerabilityPerDefenseRank < 0)
                throw new InvalidOperationException("Некорректные эффекты защиты в каталоге прогрессии.");
            var medicine = root.Elements("skill").Single(skill => Id(skill) == "medic");
            var healing = medicine.Elements("sk").Single(effect => Id(effect) == "healMult");
            baseHealing = (float)healing.Attribute("v0");
            healingPerPoint = (float)healing.Attribute("vd");
            metabolismHealing = (float)root.Elements("perk").Single(perk => Id(perk) == "metabol")
                .Elements("sk").Single(effect => Id(effect) == "healMult").Attribute("v1");
            metabolismSpeed=(float)Effect("metabol","metaMult").Attribute("v1");
            if (!float.IsFinite(baseHealing) || baseHealing <= 0 ||
                !float.IsFinite(healingPerPoint) || healingPerPoint < 0 ||
                !float.IsFinite(metabolismHealing) || metabolismHealing < 0 ||
                !float.IsFinite(metabolismSpeed) || metabolismSpeed<=0f)
                throw new InvalidOperationException("Некорректные множители лечения в каталоге прогрессии.");
            var healthEffect = medicine.Elements("sk").Single(effect => Id(effect) == "maxhp");
            medicineHealth = new float[6];
            for (int rank = 1; rank < medicineHealth.Length; rank++)
            {
                float bonus = (float)healthEffect.Attribute("v" + rank);
                if (!float.IsFinite(bonus) || bonus < 0)
                    throw new InvalidOperationException($"Некорректная прибавка здоровья у навыка medic: ранг={rank}.");
                medicineHealth[rank] = bonus;
            }
        }

        public float CrouchedRecognitionMultiplier(CharacterProgression progress)
            => 1f / (1 + crouchedRecognitionPerRank * RequirementRank(progress, "sneak"));

        public float TelekinesisManaMultiplier(CharacterProgression progress)
            => 1 + telekinesisManaPerPoint * Math.Min(MaxSkillPoints("tele"), progress.SkillPointsIn("tele"));

        public float TelekinesisMassGrowth(CharacterProgression progress)
            => telekinesisMassGrowth[RequirementRank(progress, "tele")];

        public float TelekinesisFreeMassScale(CharacterProgression progress)
            => telekinesisFreeMassScale[RequirementRank(progress, "tele")];

        public float TelekinesisResponseScale(CharacterProgression progress)
            => progress == null ? 1f : telekinesisResponseScale[RequirementRank(progress, "tele")];

        public float MaximumTelekinesisResponseScale => telekinesisResponseScale[^1];
        public float MaximumTelekineticThrowImpulse => telekineticThrows.Max(profile=>profile.impulseSpeed)*StimulantCatalog.Original.maximumThrowScale;

        public float? PlacedMineDamageBonus(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("sapper",out int rank) && rank>0
                ? sapperMineDamageMultiplier : null;

        public float FriendlyExplosionDamageScale(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("friendly",out int rank) && rank>0
                ? friendlyExplosionDamageMultiplier : 1f;

        public bool HasGrenadeSensor(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("grenader",out int rank) && rank>0
                ? grenadeSensorWithPerk : grenadeSensorBase;

        public float MeleeWeaponSpeedScale(CharacterProgression progress)
            => headTraumaMeleeSpeeds[HeadTraumaRank(progress)] * (1f+Stimulants.Add(progress,"meleeSpdMult")) *
                (progress!=null && progress.perks.TryGetValue("mmaster",out int rank) && rank>0
                    ? 1f+meleeMasterSpeedBonus : 1f);

        public int FortuneCurrencyBonus(string sourceId,int count,int rank)
        {
            var multipliers=sourceId switch {"item:money"=>fortuneCapsMultipliers,"item:bit"=>fortuneBitMultipliers,_=>null};
            if(multipliers==null) return 0;
            return (int)(decimal.Truncate(count*multipliers[rank])-decimal.Truncate(count*multipliers[rank-1]));
        }

        public float EnergyAmmoRecycleChance(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("recyc",out int rank) && rank>0
                ? energyAmmoRecycleChance : 0f;

        public float? DisintegrationChance(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("desintegr",out int rank) && rank>0
                ? disintegrationChance : null;

        public float? AttackArmorPiercing(CharacterProgression progress,AttackEvent attack)
        {
            // Отдельный бросок на событие, без бонусов к критическому попаданию.
            if(progress.installedModules.Contains("item:mod_target") &&
                TryWeaponRequirements(attack.weapon,out var weapon) && weapon.critChance>0 &&
                EquippedArmorProtection.Roll("target-module-v1",attack.id,attack.attacker)<weapon.critChance)
                return 1000f;
            return WeaponArmorPiercingBonus(progress,attack.weapon);
        }

        public float? WeaponArmorPiercingBonus(CharacterProgression progress,string weaponId)
            => progress!=null && TryWeaponRequirements(weaponId,out var requirements) && requirements.perk!=null &&
                armorPiercingPerks.TryGetValue(requirements.perk,out float bonus) &&
                progress.perks.TryGetValue(requirements.perk,out int rank) && rank>0 ? bonus : null;

        public CriticalHitProfile? WeaponCriticalHit(CharacterProgression progress,string weaponId,float armorCriticalChance=0f)
        {
            if(!TryWeaponRequirements(weaponId,out var weapon)) return null;
            float chance=weapon.critChance+armorCriticalChance+Stimulants.Add(progress,"critCh");
            float multiplier=2f+weapon.critDamage+Stimulants.Add(progress,"critDamMult");
            if(progress!=null)
            {
                if(progress.perks.TryGetValue("critch",out int rank)) chance+=Mathf.Clamp(rank,0,3)*criticalChancePerRank;
                if(progress.perks.TryGetValue("potion_crit",out int potionRank))
                    chance+=Mathf.Clamp(potionRank,0,perks["potion_crit"].MaxRank)*potionCriticalChancePerRank;
                if(weapon.perk=="rifle" && progress.perks.TryGetValue("rifle",out int rifleRank) && rifleRank>0)
                    chance+=rifleCriticalChance;
                if(progress.perks.TryGetValue("critdam",out int damageRank) && damageRank>0) multiplier+=criticalDamageBonus;
            }
            return chance>0f?new CriticalHitProfile {chance=Mathf.Clamp01(chance),multiplier=multiplier}:null;
        }

        public float MaximumTelekinesisRangeScale => telekinesisMasterRangeScale;

        public float TelekinesisRangeScale(CharacterProgression progress)
            => HasTelekinesisMaster(progress) ? telekinesisMasterRangeScale : 1f;

        public static bool HasTelekinesisMaster(CharacterProgression progress)
            => progress != null && progress.perks.TryGetValue("telemaster",out int rank) && rank>0;

        public float TelekinesisAxisSpeed(CharacterProgression progress)
            => telekinesisBaseSpeed + telekinesisSpeedPerRank * (progress == null ? 0 : RequirementRank(progress, "tele"));

        public (float impulseSpeed, float manaPerKg) TelekineticThrow(CharacterProgression progress)
        {
            if (progress == null || MagicBlockedByTrauma(progress) || !progress.perks.TryGetValue("telethrow", out int rank) ||
                rank <= 0 || rank >= telekineticThrows.Length) return default;
            var profile = telekineticThrows[rank];
            profile.impulseSpeed*=Stimulants.Scale(progress,"throwForce");
            profile.manaPerKg *= HeadTraumaManaMultiplier(progress);
            return profile;
        }

        private int HeadTraumaRank(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("trauma_head",out int rank)
                ? Mathf.Clamp(rank,0,headTraumaManaMultipliers.Length-1):0;

        public float HeadTraumaManaMultiplier(CharacterProgression progress)
            => headTraumaManaMultipliers[HeadTraumaRank(progress)]*ItemModifiers.Scale(progress,"allDManaMult");

        // The original divides angular deviation by weaponSkill + 0.01.
        // Normalize to the authored Unity spread at weaponSkill = 1.
        public float ShotSpreadMultiplier(CharacterProgression progress, string weaponId)
        {
            int gap=WeaponRankGap(progress,weaponId);
            float confidence=gap switch {1=>.8f,2=>.6f,_=>1f};
            return WeaponPerkMultipliers(progress,weaponId).spread*1.01f /
                ((WeaponSkillPointMultiplier(progress, weaponId) + .01f)*confidence);
        }

        public string WeaponRequirementRejection(CharacterProgression progress,string weaponId,string context)
            => WeaponRequirementNotice(WeaponRequirement(progress,weaponId),context);

        public WeaponRequirementFailure WeaponRequirement(CharacterProgression progress,string weaponId)
        {
            if(MagicBlockedByTrauma(progress) && UsesOriginalMagicSkill(weaponId))
                return WeaponRequirementFailure.MagicUnavailable;
            bool known=TryWeaponRequirements(weaponId,out var requirements);
            if(WeaponRankGap(progress,weaponId)>(known && requirements.strictThrowRank?0:2))
                return WeaponRequirementFailure.Skill;
            if(known && requirements.level>(progress?.Level??1))
                return WeaponRequirementFailure.Level;
            return WeaponRequirementFailure.None;
        }

        public static bool MagicBlockedByTrauma(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("trauma_mana",out int trauma) && trauma>=4;

        public IEnumerable<(string id,int current,int required)> WeaponRankRequirements(CharacterProgression progress,string weaponId)
        {
            if(!TryWeaponRequirements(weaponId,out var requirements)) yield break;
            if(requirements.level>0) yield return ("level",progress?.Level??1,requirements.level);
            if(requirements.rank>0 && weaponSkills.TryGetValue(requirements.group,out var skill))
                yield return (skill.id,progress==null?0:RequirementRank(progress,skill.id),requirements.rank);
        }

        public static string WeaponRequirementNotice(WeaponRequirementFailure failure,string context) => failure switch
        {
            WeaponRequirementFailure.None=>null,
            WeaponRequirementFailure.Skill=>GameLocalization.Text("info:weaponSkillLevel[0]/n[0]","Ваш навык владения оружием недостаточен",context),
            WeaponRequirementFailure.Level=>GameLocalization.Text("info:persLevel[0]/n[0]","Ваш уровень недостаточен",context),
            WeaponRequirementFailure.MagicUnavailable=>GameLocalization.Text("info:noSpells[0]/n[0]","Использование заклинаний невозможно",context),
            _=>throw new ArgumentOutOfRangeException(nameof(failure),failure,"Неизвестное требование оружия.")
        };

        public float ActionLimit(CharacterProgression progress)
            =>Math.Max(0,75+actionBonus*Math.Clamp(progress?.perks.GetValueOrDefault("action")??0,0,3)+ItemModifiers.Add(progress,"maxOd"));

        internal int TrapBurst(string id)
        {
            if(!TryWeaponRequirements(id,out _) || !plans.TryGetValue(OriginalWeaponIds.SourceId(id),out var plan) || plan.count<1)
                throw new InvalidOperationException($"Не задана длина очереди для ловушки {id}.");
            return plan.count>1?2*plan.count:1;
        }

        public bool PlanPrice(CharacterProgression progress,string id,out float price,out int count)
        {
            price=0;count=0;
            if(!TryWeaponRequirements(id,out var requirement) ||
                !plans.TryGetValue(OriginalWeaponIds.SourceId(id),out var plan) ||
                WeaponRequirement(progress,id)!=WeaponRequirementFailure.None) return false;
            float confidence=WeaponRankGap(progress,id) switch {1=>.8f,2=>.6f,>2=>0,_=>1};
            if(confidence==0) return false;
            float multiplier=requirement.perk=="pistol" && progress?.perks.GetValueOrDefault("pistol")>0?pistolCost:1;
            price=plan.cost*multiplier*planCosts[Math.Clamp(progress?.perks.GetValueOrDefault("mathlogic")??0,0,2)]/confidence;
            count=plan.count;
            return true;
        }

        private int WeaponRankGap(CharacterProgression progress,string weaponId)
            => TryWeaponRequirements(weaponId,out var requirements) && weaponSkills.TryGetValue(requirements.group,out var skill)
                ? requirements.rank-(progress==null?0:RequirementRank(progress,skill.id)) : 0;

        public float WeaponSkillDamageMultiplier(CharacterProgression progress, string weaponId)
            => WeaponSkillPointMultiplier(progress, weaponId) * (1f + .1f * Math.Max(0,-WeaponRankGap(progress,weaponId))) *
                WeaponPerkMultipliers(progress,weaponId).damage;

        private (float spread,float damage) WeaponPerkMultipliers(CharacterProgression progress,string weaponId)
            => progress!=null && TryWeaponRequirements(weaponId,out var requirements) && requirements.perk!=null &&
                weaponPerkMultipliers.TryGetValue(requirements.perk,out var multipliers) &&
                progress.perks.TryGetValue(requirements.perk,out int rank) && rank>0 ? multipliers : (1f,1f);

        private float WeaponSkillPointMultiplier(CharacterProgression progress, string weaponId)
        {
            if (progress == null || !TryWeaponSkill(weaponId,out var skill)) return 1f;
            int points = Math.Min(MaxSkillPoints(skill.id), progress.SkillPointsIn(skill.id));
            return 1f + skill.delta * points;
        }

        public int WeaponSkillRank(CharacterProgression progress,string weaponId)
            => progress!=null && TryWeaponSkill(weaponId,out var skill) ? SkillRank(progress,skill.id) : 0;

        public float ManaRecoveryFloor(CharacterProgression progress)
            => manaRecoveryFloorPerMagicRank * RequirementRank(progress, "magic")+Stimulants.Add(progress,"recManaMin");

        public float RecoilMultiplier(CharacterProgression progress)
            => progress.perks.TryGetValue("hardness",out int rank) && rank>0 ? hardnessRecoilMultiplier : 1f;

        public float RecoilDisplacementMultiplier(string weaponId,float multiplier)
        {
            if(multiplier==1f || !TryWeaponRequirements(weaponId,out var source) || source.recoil<=0)
                return multiplier;
            int ticks=Mathf.FloorToInt(source.recoil*multiplier+.5f);
            return (source.recoil>3?Mathf.Max(3,ticks):ticks)/(float)source.recoil;
        }

        public float? BlastRadiusBonus(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("zona",out int rank) && rank>0 ? blastRadiusMultiplier : null;

        public float? WeaponFlatDamageBonus(CharacterProgression progress,string weaponId)
            => progress!=null && progress.perks.TryGetValue("commando",out int rank) && rank>0 &&
                TryWeaponRequirements(weaponId,out var requirements) && requirements.perk=="commando" ? commandoFlatDamage : null;

        public float ProjectileSpeedMultiplier(CharacterProgression progress,string weaponId)
            => progress!=null && progress.perks.TryGetValue("plasma",out int rank) && rank>0 &&
                TryWeaponRequirements(weaponId,out var requirements) && requirements.perk=="plasma" ? plasmaShotSpeed : 1f;

        public int ElectronicLockAttempts(CharacterProgression progress)
            => progress != null && progress.perks.TryGetValue("coolhacker", out int rank) && rank > 0
                ? coolHackAttempts : basicHackAttempts;

        public (float wear, float pinBreak) MechanicalLockFailure(CharacterProgression progress)
            => progress != null && progress.perks.TryGetValue("infiltrator", out int rank) && rank > 0
                ? (infiltratorWear, infiltratorPinBreak) : (1f, 1f);

        public float WeaponManaMultiplier(CharacterProgression progress, string weaponId)
        {
            return progress==null || !UsesOriginalMagicSkill(weaponId)?1f:SpellManaMultiplier(progress);
        }

        internal float SpellManaMultiplier(CharacterProgression progress)
        {
            float warlock=progress.perks.TryGetValue("warlock",out int rank) && rank>0
                ? warlockManaMultipliers[Math.Min(rank,warlockManaMultipliers.Length-1)]:1f;
            return warlock*HeadTraumaManaMultiplier(progress)*ItemModifiers.Scale(progress,"warlockDManaMult");
        }

        public bool UsesOriginalMagicSkill(string weaponId)
            // WMagic applies spell costs and modifiers to both magic and telekinesis projectiles.
            // Their skill point bonus still comes from their individual weapon group.
            => TryWeaponRequirements(weaponId,out var source) && source.group is 6 or 7;

        private bool TryWeaponSkill(string weaponId,out (string id,float delta) skill)
        {
            skill=default;
            return TryWeaponRequirements(weaponId,out var requirements) && weaponSkills.TryGetValue(requirements.group,out skill);
        }

        private bool TryWeaponRequirements(string weaponId,out (int group,int rank,int level,bool strictThrowRank,string perk,float critChance,float critDamage,float heldMass,int recoil,float precision,float nearRange,float knockback,float turnPerTick,float shine) requirements)
        {
            requirements=default;
            string sourceId=OriginalWeaponIds.SourceId(weaponId);
            if(string.IsNullOrEmpty(sourceId)) return false;
            weaponRequirements ??= ExportedContentCatalog.Load().items.Where(entry => entry.category == "weapon")
                .ToDictionary(entry => entry.sourceId, entry =>
                {
                    var node=XElement.Parse(entry.rawXml);
                    var stats=node.Element("char");
                    var plan=node.Element("sats");
                    if(plan?.Attribute("no")==null)
                    {
                        float cost=(float?)plan?.Attribute("cons")??10;
                        int count=(int?)plan?.Attribute("que")??1;
                        if(!float.IsFinite(cost) || cost<=0 || count<=0)
                            throw new InvalidOperationException($"Некорректная цена SATS для {entry.sourceId}.");
                        plans.Add(entry.sourceId,(cost,count));
                    }
                    return ((int?)node.Attribute("skill")??0,(int?)node.Attribute("lvl")??0,
                        (int?)node.Attribute("perslvl")??0,((int?)node.Attribute("throwtip")??0)>0,(string)node.Attribute("perk"),
                        .1f*((float?)stats?.Attribute("crit")??0f),(float?)stats?.Attribute("critdam")??0f,
                        (float?)node.Element("phis")?.Attribute("massa")??0f,
                        (int?)node.Element("phis")?.Attribute("recoil")??0,
                        40f*((float?)stats?.Attribute("prec")??0f),40f*((float?)stats?.Attribute("antiprec")??0f),
                        (float?)stats?.Attribute("knock")??0f,
                        (float?)node.Element("phis")?.Attribute("drot")??0f,
                        (float?)node.Element("vis")?.Attribute("shine")??500f);
                },StringComparer.Ordinal);
            return weaponRequirements.TryGetValue(sourceId,out requirements);
        }

        private static bool LargeWeaponTraining(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("bigsize",out int rank) && rank>0;

        public float HeldWeaponRunScale(CharacterProgression progress,string weaponId)
        {
            if(!TryWeaponRequirements(weaponId,out var source) || source.heldMass<5f) return 1f;
            float coefficient=LargeWeaponTraining(progress)?trainedWeaponSlow:normalWeaponSlow;
            return Mathf.Clamp01(1f-source.heldMass/50f*coefficient);
        }

        public float WeaponAimDegreesPerSecond(CharacterProgression progress,string weaponId)
            => TryWeaponRequirements(weaponId,out var source) && source.turnPerTick>0f
                ? source.turnPerTick*30f*(LargeWeaponTraining(progress)?trainedAimSpeed:normalAimSpeed):0f;

        public float FootstepNoiseRadius(CharacterProgression progress,float horizontalSpeed)
        {
            const float unitsPerTick=.6f;
            float speed=Mathf.Abs(horizontalSpeed)/unitsPerTick;
            float gait=speed>12f?1f:speed>7f?.5f:speed>3f?.25f:0f;
            return Mathf.Max(0f,footstepNoiseBase+footstepNoisePerRank*SkillRank(progress,"sneak"))*gait/50f*Stimulants.Scale(progress,"noiseRun");
        }

        public WeaponImpactProfile? WeaponImpact(CharacterProgression progress,string weaponId)
        {
            if(progress==null || !TryWeaponRequirements(weaponId,out var source))return null;
            // Each spell projectile carries the impulse defined by Weapon.setBullet, without a weapon perk.
            if(source.group is 6 or 7 && source.knockback>0f)return new WeaponImpactProfile {knockback=source.knockback};
            if(source.perk is not ("stunning" or "shot") ||
                !progress.perks.TryGetValue(source.perk,out int rank) || rank<=0) return null;
            bool stunning=source.perk=="stunning";
            return new WeaponImpactProfile
            {
                knockback=source.knockback*(stunning?stunningKnockMultiplier:shotKnockMultiplier),
                stunSeconds=stunning?stunningSeconds:0f
            };
        }

        public bool HasShotPrecision(string weaponId)
            =>TryWeaponRequirements(weaponId,out var source) && source.precision>0f;

        public (float precision,float nearRange) ShotPrecision(ActorState shooter,string weaponId,bool grounded,bool facingBack)
        {
            if(!TryWeaponRequirements(weaponId,out var source) || source.precision<=0f) return default;
            var progress=shooter.progression;
            int Rank(string perk)=>progress!=null && progress.perks.TryGetValue(perk,out int rank)?rank:0;
            float Stance(string effect,bool trained)
            {
                var value=accuracyStance[effect];
                return trained?value.trained:value.basic;
            }
            float multiplier=1f;
            if(shooter.player)
            {
                bool running=Rank("rungun")>0,steady=Rank("composure")>0;
                multiplier=ProjectileAccuracy.ShooterMultiplier(shooter.vx,shooter.vy,grounded,facingBack,false,
                    Stance("runPenalty",running),Stance("jumpPenalty",running),Stance("backPenalty",steady),Stance("stayBonus",steady));
                multiplier*=Stimulants.Scale(progress,"precMultCont")*headTraumaPrecision[HeadTraumaRank(progress)]*(1f+precisionPotionPerRank*Math.Clamp(Rank("potion_prec"),0,5)+ItemModifiers.Add(progress,"allPrecMult"));
                if(source.perk!=null && weaponPrecisionPerks.TryGetValue(source.perk,out float bonus) &&
                    Rank(source.perk=="commando"?"hardness":source.perk)>0) multiplier*=bonus;
                multiplier*=1f+(WeaponSkillPointMultiplier(progress,weaponId)-1f)*.5f;
            }
            return (source.precision*multiplier*CampaignSuit.Factor(shooter,"allPrecMult"),source.nearRange);
        }

        public float PlayerDexterity(CharacterProgression progress)
        {
            int Rank(string perk)=>progress!=null && progress.perks.TryGetValue(perk,out int rank)?rank:0;
            return Stimulants.Scale(progress,"dexterityScale")*(1f+(progress?.installedModules.Contains("item:mod_holo")==true ? HologramPercent/100f : 0f)+Stimulants.Add(progress,"dexter")+dexterityPerRank*Math.Clamp(Rank("dexter"),0,3)+dexterityPotionPerRank*Math.Clamp(Rank("potion_dexter"),0,5));
        }

        public float HeadTraumaAimError(CharacterProgression progress)=>headTraumaAimError[HeadTraumaRank(progress)];

        private static float LinearDelta(XElement skill, string effectId)
        {
            float value = (float)skill.Elements("sk").Single(effect => Id(effect) == effectId).Attribute("vd");
            if (!float.IsFinite(value)) throw new InvalidOperationException($"Некорректный шаг эффекта {effectId} навыка {Id(skill)}.");
            return value;
        }

        public (float skin,float multiplier) DamageProtection(CharacterProgression progress)
        {
            int survivalPoints = Math.Min(20, progress.SkillPointsIn("survival"));
            int defenseRank = RequirementRank(progress, "defense");
            return (ItemModifiers.Add(progress,"skin")+skinPerRank * RequirementRank(progress, "survival"),
                (1 + survivalPoints * vulnerabilityPerSurvivalPoint) * (1 + defenseRank * vulnerabilityPerDefenseRank) *
                BloodTraumaDamageScale(progress).incoming * Stimulants.Scale(progress,"allVulnerMult"));
        }

        public float MedicineHealthBonus(CharacterProgression progress)
            => progress == null ? 0f : medicineHealth[RequirementRank(progress, "medic")];

        public float SneakCriticalChance(CharacterProgression progress)
            => progress==null?0f:Mathf.Clamp01(sneakCriticalChancePerRank*RequirementRank(progress,"sneak"));

        public float MeleeReachScale(CharacterProgression progress)
            => progress==null?1f:1f+meleeReachScalePerRank*RequirementRank(progress,"melee");

        public float MeleeFollowSpeed(CharacterProgression progress,string weaponId)
        {
            float speed=meleeFollowBaseSpeed+meleeFollowSpeedPerRank*(progress==null?0:RequirementRank(progress,"melee"));
            if(!TryWeaponRequirements(weaponId,out var weapon)) return speed;
            // WClub caps each tick at max(levitRun, 1 / (massa / 50)); pixels and mass divisors cancel.
            return weapon.heldMass>0f?Mathf.Max(speed,30f/weapon.heldMass):float.PositiveInfinity;
        }

        public float AirJumpBaseImpulse(CharacterProgression progress)
            => progress!=null && !MagicBlockedByTrauma(progress) && progress.perks.TryGetValue("levitation",out int rank) && rank>0
                ? airJumpBaseSpeed+airJumpSpeedPerRank*RequirementRank(progress,"tele"):0f;

        public float LifeHealthBonus(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("life",out int rank)
                ? lifeHealthPerRank*Mathf.Clamp(rank,0,perks["life"].MaxRank):0f;

        internal float SpiritBonus(CharacterProgression progress)
            => spiritManaPerRank*Math.Clamp(progress?.perks.GetValueOrDefault("spirit")??0,0,perks["spirit"].MaxRank);

        internal float SpiritNext(CharacterProgression progress)
            => (progress?.perks.GetValueOrDefault("spirit")??0)<perks["spirit"].MaxRank?spiritManaPerRank:0;

        public float TorsoTraumaHealthScale(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("trauma_tors",out int rank)
                ? torsoTraumaHealthScale[Mathf.Clamp(rank,0,torsoTraumaHealthScale.Length-1)]:1f;

        public float RunSpeedMultiplier(CharacterProgression progress)
            => ItemModifiers.Scale(progress,"runSpeedMult")*(progress!=null && progress.perks.TryGetValue("potion_speed",out int rank) && rank>0
                ? 1f+potionRunSpeedPerRank*Mathf.Min(rank,perks["potion_speed"].MaxRank):1f);

        public (float walk,float run,float jumpDelta) LegTraumaMotion(CharacterProgression progress)
        {
            int rank=progress?.perks.GetValueOrDefault("trauma_legs")??0;
            var movement=legTraumaMotion[Mathf.Clamp(rank,0,legTraumaMotion.Length-1)];
            movement.walk*=Stimulants.Scale(progress,"allSpeedMult");
            return movement;
        }

        public float ActorWeaponMultiplier(ActorState actor,string weaponId)
            => CampaignSuit.Factor(actor,"allDamMult")*ArmorWeaponDamageScale(EquippedArmorProtection.Amulet(actor),weaponId)*
                WeaponAttackMultiplier(actor.progression,weaponId,EquippedArmorProtection.Profile(actor));

        public float WeaponAttackMultiplier(CharacterProgression progress,string weaponId,ArmorProtectionProfile armor=null)
            => ArmorWeaponDamageScale(armor,weaponId)*(progress==null?1f:(1f + damagePerAttackRank * RequirementRank(progress,"attack")) *
                WeaponSkillDamageMultiplier(progress,weaponId) * PonyStrikeDamageScale(progress,weaponId) *
                MeleePotionDamageScale(progress,weaponId) * BloodTraumaDamageScale(progress).outgoing *
                SpellDamageScale(progress,weaponId)*ItemModifiers.Scale(progress,"allDamMult"));

        private float ArmorWeaponDamageScale(ArmorProtectionProfile armor,string weaponId)
        {
            if(armor==null || !TryWeaponRequirements(weaponId,out var weapon)) return 1f;
            return weapon.group switch {1=>armor.MeleeMultiplier,2 or 3 or 4=>armor.GunsMultiplier,
                6 or 7=>armor.MagicMultiplier,_=>1f};
        }

        private float SpellDamageScale(CharacterProgression progress,string weaponId)
        {
            if(!UsesOriginalMagicSkill(weaponId)) return 1f;
            int rank=progress.perks.TryGetValue("potion_elements",out int level)
                ?Mathf.Clamp(level,0,perks["potion_elements"].MaxRank):0;
            return (1f+rank*elementalPotionDamagePerRank+ItemModifiers.Add(progress,"spellsDamMult"))*Stimulants.Scale(progress,"spellDamageScale")*ManaTraumaScales(progress).spellDamage;
        }

        public float TelekinesisMassScale(CharacterProgression progress)=>ManaTraumaScales(progress).liftMass*Stimulants.Scale(progress,"maxTeleMassa");

        private (float spellDamage,float liftMass) ManaTraumaScales(CharacterProgression progress)
            => progress.perks.TryGetValue("trauma_mana",out int rank)
                ?manaTraumaScales[Mathf.Clamp(rank,0,manaTraumaScales.Length-1)]:(1f,1f);

        private (float outgoing,float incoming) BloodTraumaDamageScale(CharacterProgression progress)
            => progress.perks.TryGetValue("trauma_blood",out int rank)
                ? bloodTraumaDamageScale[Mathf.Clamp(rank,0,bloodTraumaDamageScale.Length-1)]:(1f,1f);

        private float MeleePotionDamageScale(CharacterProgression progress,string weaponId)
        {
            if(!TryWeaponRequirements(weaponId,out var weapon))return 1f;
            if(weapon.group is 2 or 3 or 4)return 1f+ItemModifiers.Add(progress,"gunsDamMult");
            if(weapon.group!=1)return 1f;
            int rank=progress.perks.GetValueOrDefault("potion_might");
            float melee=1f+ItemModifiers.Add(progress,"meleeDamMult")+potionMeleeDamagePerRank*Math.Clamp(rank,0,perks["potion_might"].MaxRank);
            melee*=Stimulants.Scale(progress,"meleeDamageScale");
            return weapon.perk=="acute"?melee*CarriedItems.Factor(progress,"acuteDam"):melee;
        }

        public float PonyStrikeDamageScale(CharacterProgression progress,string weaponId)
            => weaponId is (PonyStrikeRules.Punch or PonyStrikeRules.Kick)
                ? 1f+ItemModifiers.Add(progress,"punchDamMult")+(progress?.perks.GetValueOrDefault("powerkick")>0?powerKickDamageBonus:0f):1f;

        public float TeleportDelay(CharacterProgression progress)
            => (float)Math.Floor(300d*SpellDelayScale(progress))/30f;

        internal double SpellDelayScale(CharacterProgression progress)
            => (double)(1f+spellDownPerRank*RequirementRank(progress,"magic"))*Stimulants.Scale(progress,"spellDown");

        public float KickDestruction(CharacterProgression progress)
            => Stimulants.Add(progress,"kickDestroy")+(progress?.perks.GetValueOrDefault("powerkick")>0
                ? powerKickDestruction : baseKickDestruction);

        public float JumpSpeedMultiplier(CharacterProgression progress)
            => 1f+Stimulants.Add(progress,"jumpdy")/12f+(progress?.perks.GetValueOrDefault("jump")>0?jumpSpeedBonusFraction:0f);

        public float NpcDamageMultiplier(CharacterProgression progress,string actorType)
        {
            if(progress==null) return 1f;
            float multiplier=ActorTypes.Get(actorType).alicorn ? DamageAgainstAlicorn(progress) : 1f;
            if(IsInsectActorType(actorType)) multiplier*=DamageAgainstInsect(progress);
            if(IsRobotActorType(actorType)) multiplier*=DamageAgainstRobot(progress);
            multiplier*=PurifierDamageMultiplier(progress,actorType);
            if(IsAnatomyTarget(actorType)) multiplier*=AnatomyDamageMultiplier(progress);
            return multiplier;
        }

        public float DamageAgainstAlicorn(CharacterProgression progress)
            => progress != null && progress.perks.TryGetValue(AlicornBookPerk, out int rank) && rank > 0
                ? damageAgainstAlicorns : 1f;

        public bool IsInsectActorType(string actorType)
            => (DamageTraits(actorType) & CreatureDamageTraits.Insect) != 0;

        public bool IsRobotActorType(string actorType)
            => (DamageTraits(actorType) & CreatureDamageTraits.Robot) != 0;

        public bool IsAnatomyTarget(string actorType)
            => (DamageTraits(actorType) & CreatureDamageTraits.Pony) != 0;

        public float AnatomyDamageMultiplier(CharacterProgression progress)
            => progress.perks.TryGetValue("anatomy", out int rank) && rank > 0 ? damageAgainstPonies : 1f;

        public float PurifierDamageMultiplier(CharacterProgression progress, string actorType)
        {
            if (progress == null) return 1f;
            bool purifier = progress.perks.TryGetValue("purifier", out int rank) && rank > 0;
            bool diary = progress.perks.TryGetValue(DiaryPerk, out int read) && read > 0;
            if (!purifier && !diary) return 1f;
            var traits = DamageTraits(actorType);
            float multiplier = purifier && (traits & CreatureDamageTraits.Monster) != 0 ? damageAgainstMonsters : 1f;
            if ((traits & CreatureDamageTraits.Zombie) != 0)
                multiplier *= (purifier ? damageAgainstZombies : 1f) + (diary ? diaryZombieBonus : 0f);
            return multiplier;
        }

        private CreatureDamageTraits DamageTraits(string actorType)
            => CreatureProgressionTraits(actorType).traits;

        public float LivingLevitationLimit(string actorType, CharacterProgression progress)
            => CreatureProgressionTraits(actorType).levitationSeconds *
                livingLevitationScale[progress == null ? 0 : RequirementRank(progress, "tele")];

        public float TargetDexterity(ActorState actor)
            => actor.player ? PlayerDexterity(actor.progression)+(CampaignSuit.Active(actor)?SuitBonus(actor.progression,"alicornDexter"):
                    EquippedArmorProtection.Profile(actor)?.Dexterity??0f)
                : CreatureProgressionTraits(actor.actorType).dexterity;

        public float ShotReveal(string weaponId)
            =>TryWeaponRequirements(weaponId,out var source)?source.shine:0f;

        public float SneakObservationScale(CharacterProgression progress,string observerType,float reveal=0f,float observationOffset=0f)
        {
            float sneak=sneakPerPoint*Math.Clamp(progress?.SkillPointsIn("sneak")??0,0,MaxSkillPoints("sneak"))-reveal/20f;
            float visibility=progress?.installedModules.Contains("item:mod_holo")==true ? 1f-HologramPercent/100f : 1f;
            visibility=(visibility+Stimulants.Add(progress,"visibilityBonus"))*ItemModifiers.Scale(progress,"visiMult")*Stimulants.Scale(progress,"stealthMult");
            if(sneak<=0f && observationOffset==0) return visibility;
            // Keep the normal type's detection time as baseline. UnitPlayer.observation
            // clamps sneak to zero, but room modifiers can make observation negative.
            float observation=Mathf.Max(0f,CreatureProgressionTraits(observerType).observation);
            float gap=observation+observationOffset-Mathf.Max(0,sneak);
            float sourceFactor=gap>=0f?1f+.2f*gap:1f/(1f-.3f*gap);
            return visibility*sourceFactor/(1f+.2f*observation);
        }

        public float ThrowWallDamage(string actorType) => CreatureProgressionTraits(actorType).wallDamage;

        public float WeaponStunHealth(ActorState actor)
            => actor.player ? PlayerRadiation.FullHealth(actor)
                : actor.factoryEnemy?.maxHealth ?? CreatureProgressionTraits(actor.actorType).maxHealth;

        private (CreatureDamageTraits traits, float levitationSeconds, float dexterity, float maxHealth,float observation,float wallDamage) CreatureProgressionTraits(string actorType)
        {
            creatureProgressionTraits ??= LoadCreatureProgressionTraits();
            return actorType != null && creatureProgressionTraits.TryGetValue(actorType, out var traits) ? traits : default;
        }

        private static Dictionary<string, (CreatureDamageTraits traits, float levitationSeconds, float dexterity, float maxHealth,float observation,float wallDamage)> LoadCreatureProgressionTraits()
        {
            var units = ExportedContentCatalog.Load().items.Where(entry => entry.category == "unit")
                .ToDictionary(entry => entry.sourceId, entry => XElement.Parse(entry.rawXml), StringComparer.Ordinal);
            var result = new Dictionary<string, (CreatureDamageTraits traits, float levitationSeconds, float dexterity, float maxHealth,float observation,float wallDamage)>(StringComparer.Ordinal);
            foreach (var creature in CreatureCatalog.Load().Creatures)
            {
                var traits = CreatureDamageTraits.None;
                float? levitationTicks = null,dexterity=null,observation=null,wallDamage=null;
                string source = creature.sourceId;
                int ancestry = 0;
                while (!string.IsNullOrEmpty(source) && units.TryGetValue(source, out var unit))
                {
                    if (++ancestry > units.Count)
                        throw new InvalidOperationException($"Цикл наследования существа {creature.sourceId}.");
                    levitationTicks ??= (float?)unit.Element("move")?.Attribute("levit_max");
                    wallDamage ??= (float?)unit.Element("move")?.Attribute("damwall");
                    dexterity ??= (float?)unit.Element("comb")?.Attribute("dexter");
                    observation ??= (float?)unit.Element("comb")?.Attribute("observ");
                    foreach (var parameters in unit.Elements("param"))
                    {
                        if (!string.IsNullOrEmpty((string)parameters.Attribute("insect"))) traits |= CreatureDamageTraits.Insect;
                        if (!string.IsNullOrEmpty((string)parameters.Attribute("robot"))) traits |= CreatureDamageTraits.Robot;
                        if (!string.IsNullOrEmpty((string)parameters.Attribute("monster"))) traits |= CreatureDamageTraits.Monster;
                        if (!string.IsNullOrEmpty((string)parameters.Attribute("zombie"))) traits |= CreatureDamageTraits.Zombie;
                        if (!string.IsNullOrEmpty((string)parameters.Attribute("pony"))) traits |= CreatureDamageTraits.Pony;
                    }
                    source = (string)unit.Attribute("parent");
                }
                if (levitationTicks is float ticks && (!float.IsFinite(ticks) || ticks < 0))
                    throw new InvalidOperationException($"Некорректный предел удержания существа {creature.sourceId}: {ticks}.");
                if(wallDamage is float wall && (!float.IsFinite(wall) || wall<0f))
                    throw new InvalidOperationException($"Некорректный урон при столкновении {creature.sourceId}: {wall}.");
                if(dexterity is float value && !float.IsFinite(value))
                    throw new InvalidOperationException($"Некорректная ловкость существа {creature.sourceId}: {value}.");
                result[creature.actorType] = (traits, (levitationTicks ?? 0f) / 30f,dexterity??1f,creature.spawn?.InitialHealth??0f,observation??0f,wallDamage??0f);
            }
            return result;
        }

        public float DamageAgainstRobot(CharacterProgression progress)
            => progress != null && progress.perks.TryGetValue("robot", out int rank) && rank > 0
                ? damageAgainstRobots : 1f;

        public float DamageAgainstInsect(CharacterProgression progress)
            => progress != null && progress.perks.TryGetValue("entomolog", out int rank) && rank > 0
                ? damageAgainstInsects : 1f;

        public float RadiationDoseMultiplier(CharacterProgression progress)
        {
            float environmental=progress != null && progress.perks.TryGetValue("envir",out int rank) && rank>0
                ? environmentalRadiationDelta:0f;
            return Mathf.Max(0f,1f+environmental+ImmunityPotionRank(progress)*potionRadiationDelta+Stimulants.Add(progress,"radX"));
        }

        public float RadiationDoseLimitFraction(CharacterProgression progress)
            => progress.perks.TryGetValue("radchild", out int rank) && rank > 0
                ? 1f - radiationChildProtectedHealth : 1f;

        public float PerkDamageMultiplier(CharacterProgression progress, string type)
        {
            float resistance=typedResistances.TryGetValue(type,out var entry) &&
                progress.perks.TryGetValue(entry.perk,out int rank) && rank>0 ? entry.resistance:0f;
            if(type==DamageTypes.Poison) resistance+=ImmunityPotionRank(progress)*potionPoisonResistance;
            if(type==DamageTypes.Bleed) resistance+=ImmunityPotionRank(progress)*potionBleedResistance;
            if(progress.stimulants is {effects:{Count:>0}} || type is DamageTypes.Necrotic or DamageTypes.Pink)
                resistance+=ItemModifiers.Add(progress,"res:"+type);
            return Mathf.Max(0f,1f-resistance);
        }

        private int ImmunityPotionRank(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("potion_immun",out int rank)
                ? Mathf.Clamp(rank,0,perks["potion_immun"].MaxRank):0;

        public float SelfHealingMultiplier(CharacterProgression progress)
        {
            if (progress == null) return 1f;
            float value = baseHealing + healingPerPoint * Math.Min(20, progress.SkillPointsIn("medic"));
            if (progress.perks.TryGetValue("metabol", out int rank) && rank > 0) value += metabolismHealing;
            return (value+ItemModifiers.Add(progress,"healBonus")) / baseHealing*Stimulants.Scale(progress,"healMult");
        }

        public float MedicineFactor(CharacterProgression progress)=>baseHealing*SelfHealingMultiplier(progress);

        public float SelfHealingPerSecond(CharacterProgression progress)
        {
            float speed=progress!=null && progress.perks.TryGetValue("metabol",out int rank) && rank>0
                ? metabolismSpeed : 1f;
            return MedicineFactor(progress)*(speed+Stimulants.Add(progress,"metaMult"))*
                Stimulants.Scale(progress,"healingRateScale")*30f/5f;
        }

        public float TrapVisibilityMultiplier(CharacterProgression progress)
            => progress == null ? 1f : (1f + trapVisibilityPerRank * RequirementRank(progress, "explosives")) * Stimulants.Scale(progress,"visiTrap");

        public int MineDisarmRating(CharacterProgression progress)
            => (int)Stimulants.Add(progress,"remine")+baseMineDisarmRating + mineDisarmRatingPerRank *
                (progress == null ? 0 : RequirementRank(progress, "explosives"));

        public int RepairRating(CharacterProgression progress)
            => (int)Stimulants.Add(progress,"repair")+baseRepairRating + repairRatingPerRank * SkillRank(progress,"repair");

        public double WeaponRepairMultiplier(CharacterProgression progress)
            => baseRepairMultiplier+repairMultiplierPerPoint*Math.Clamp(progress?.SkillPointsIn("repair")??0,0,MaxSkillPoints("repair"));

        public float ArmorWearMultiplier(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("durable",out int rank) && rank>0
                ? durableArmorWearMultiplier : baseArmorWearMultiplier;

        public (float cost,float recovery) StaminaMultipliers(CharacterProgression progress)
        {
            if(progress==null) return (1,1);
            var result=staminaTrauma[Math.Clamp(progress.perks.GetValueOrDefault("trauma_tors"),0,3)];
            if(progress.perks.GetValueOrDefault("stamina")>0) result.cost*=staminaPerkCost;
            result.recovery*=Stimulants.Scale(progress,"stamRes");
            result.cost*=ItemModifiers.Scale(progress,"stamRun");
            result.cost*=1+staminaPotionPerRank*Math.Clamp(progress.perks.GetValueOrDefault("potion_speed"),0,5);
            return result;
        }

        public double WeaponJamMultiplier(CharacterProgression progress)
            => progress!=null && progress.perks.TryGetValue("remont",out int rank) && rank>0
                ? repairJamMultiplier : baseJamMultiplier;

        public int TrapActivation(ActorState actor)
            => actor.player && Stimulants.Scale(actor.progression,"activateTrap")==0 ? 0 :
                actor.player && actor.progression != null &&
                actor.progression.perks.TryGetValue("lightstep", out int rank) && rank > 0
                ? lightStepTrapActivation : ActorTypes.Get(actor.actorType).activateTrap;

        public float ReloadDurationMultiplier(CharacterProgression progress)
            => Stimulants.Scale(progress,"reloadMult")*(progress != null && progress.perks.TryGetValue("fastreload", out int rank) && rank > 0
                ? fastReloadMultiplier : 1f);

        private Dictionary<string,int> actorExperience;
        internal int DefeatExperience(ActorState actor)
        {
            // UnitSlime.activate suppresses XP only for the proximity detonation.
            if(ConcealedSlime.Detonated(actor))return 0;
            // Location.createUnit assigns zero XP to the units summoned during a fight.
            if(actor.player || actor.actorType==null || actor.id!=null &&
                (actor.id.Contains(":drone:") || actor.id.Contains(":reinforcement:") ||
                actor.id.EndsWith(":child0",StringComparison.Ordinal) || actor.id.EndsWith(":child1",StringComparison.Ordinal)))return 0;
            actorExperience??=CreatureCatalog.Load().Creatures.ToDictionary(c=>c.actorType,c=>DefeatExperience(c.sourceId),StringComparer.Ordinal);
            return actorExperience.GetValueOrDefault(actor.actorType)*(actor.factoryEnemy?.ActiveRank()>0?5:1);
        }

        internal bool TryDefeatExperience(string sourceId,out int amount)=>defeatExperience.TryGetValue(sourceId,out amount);
        public int DefeatExperience(string sourceId) => TryDefeatExperience(sourceId, out int amount) ? amount : 0;

        private Perk ReadPerk(XElement node)
        {
            int maxRank = (int?)node.Attribute("lvl") ?? 1;
            if (maxRank < 1) throw new InvalidOperationException($"Некорректный предел ранга перка {Id(node)}.");
            var requirements = node.Elements("req").Select(requirement =>
            {
                string id = Id(requirement);
                int rank = (int?)requirement.Attribute("lvl") ?? 1;
                int increment = (int?)requirement.Attribute("dlvl") ?? 0;
                if (id is not ("level" or "guns") && !skills.ContainsKey(id) || rank < 0 || increment < 0)
                    throw new InvalidOperationException($"Некорректное требование перка {Id(node)}: id={id}, ранг={rank}, шаг={increment}.");
                return new Requirement(id, rank, increment);
            }).ToArray();
            return new Perk((int?)node.Attribute("tip") == 1, maxRank, requirements);
        }

        public bool IncreaseSkill(CharacterProgression progress, string id, bool spendPoint)
            => id != null && skills.TryGetValue(id, out bool advanced) &&
                (!spendPoint || !advanced || progress.Level >= CharacterProgression.AdvancedLevel) &&
                progress.IncreaseSkill(id, advanced, spendPoint);

        public bool IsAdvancedSkill(string id) => skills[id];
        public IEnumerable<string> VisibleSkillIds(CharacterProgression progress)
        {
            foreach (var skill in skills)
                if (!skill.Value || progress.Level >= CharacterProgression.AdvancedLevel)
                    yield return skill.Key;
        }

        public bool TryAllocate(CharacterProgression progress, SkillAllocation[] changes)
        {
            if (progress == null || changes == null || changes.Length == 0 || changes.Length > skills.Count)
                return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int budget = progress.skillPoints;
            foreach (var change in changes)
            {
                if (string.IsNullOrEmpty(change.id) || !skills.TryGetValue(change.id, out bool advanced) ||
                    !seen.Add(change.id) || advanced && progress.Level < CharacterProgression.AdvancedLevel ||
                    progress.SkillPointsIn(change.id) != change.expected || change.amount <= 0 ||
                    change.amount > budget || change.amount > MaxSkillPoints(change.id) - change.expected)
                    return false;
                budget -= change.amount;
            }
            // Stage only the fields affected by IncreaseSkill, including the knowledge bonus.
            var result = new CharacterProgression
            {
                skills = new Dictionary<string, int>(progress.skills, StringComparer.Ordinal),
                skillPoints = progress.skillPoints, perkPoints = progress.perkPoints
            };
            foreach (var change in changes)
                for (int i = 0; i < change.amount; i++)
                    if (!result.IncreaseSkill(change.id, skills[change.id], true)) return false;
            progress.skills = result.skills;
            progress.skillPoints = result.skillPoints;
            progress.perkPoints = result.perkPoints;
            return true;
        }

        public IEnumerable<string> SkillIds => skills.Keys;
        public IEnumerable<string> VisiblePerkIds(CharacterProgression progress)
        {
            foreach (var pair in perks)
                if (pair.Value.Purchasable ||
                    pair.Key is (AlicornBookPerk or DiaryPerk or "life" or "spirit" or "potion_crit" or "potion_immun" or "potion_might" or "potion_speed" or "potion_elements"
                        or "potion_prec" or "potion_dexter" or "potion_dskel"
                        or "trauma_head" or "trauma_tors" or "trauma_legs" or "trauma_blood" or "trauma_mana") &&
                    progress.perks.TryGetValue(pair.Key, out int rank) && rank > 0)
                    yield return pair.Key;
        }
        public int SkillRank(CharacterProgression progress, string id) => progress?.SkillRank(id, skills[id]) ?? 0;
        public int MaxSkillPoints(string id) => CharacterProgression.Maximum(skills[id]);

        public string FormatDescription(string id, int rank, string description, Remains.Gameplay.KeyboardBindings keys)
        {
            description=DescriptionVariables.Controls(id,description,keys);
            if (!descriptionVariables.TryGetValue(id, out var variants)) return description;
            // Some source translations reference the penalties even at ranks
            // where the original modifiers are both neutral and textvar is empty.
            if(id=="trauma_mana" && rank<3)
                return description.Replace("#1","0%").Replace("#2","0%");
            return DescriptionVariables.Format(variants,rank,description);
        }

        private const string AlicornBook = "item:book_alicorn";
        private const string AlicornBookPerk = "dam_alicorn";
        public const string Diary = "item:diary";
        private const string DiaryPerk = "dam_zombie";
        public static bool IsSkillSphere(string definition) => definition is "item:sphera" or "sphera";
        public const int HologramPercent=10;
        public float OrganDamageScale(CharacterProgression p)
            =>1+organScalePerRank*Math.Clamp(p.perks.GetValueOrDefault("potion_dskel"),0,perks["potion_dskel"].MaxRank);

        // Only resolve short IDs in the personal item families. "energy" is already
        // a separate inventory definition, while "item:energy" is a skill book.
        public static string ItemKey(string id)
        {
            if(string.IsNullOrEmpty(id) || id=="energy" || id.IndexOf(':')>=0)return id;
            if(ExportedContentCatalog.Load().TryItem(id,out var entry) &&
               (entry.ItemType is "food" or "med" or "pot" or "him" or "book" or "note" or "sphera" ||
                entry.category=="item" && id=="stealth"))
                return entry.key;
            return id;
        }

        private static string PotionPerk(string definition)=>ItemKey(definition) switch
        {
            "item:potHP"=>"life",
            "item:potMP"=>"spirit",
            "item:potion_dskel"=>"potion_dskel",
            "item:potion_crit"=>"potion_crit",
            "item:potion_immun"=>"potion_immun",
            "item:potion_might"=>"potion_might",
            "item:potion_speed"=>"potion_speed",
            "item:potion_elements"=>"potion_elements",
            "item:potion_prec"=>"potion_prec",
            "item:potion_dexter"=>"potion_dexter",
            _=>null
        };

        public static bool IsProgressionPotion(string definition)=>PotionPerk(definition)!=null || Stimulants.Supports(definition) ||
            OrganTreatment.Supports(ItemKey(definition)) || Restorative.Find(definition)!=null || ManaHealth.Dose(definition)>0;

        public bool TryDrinkProgressionPotion(CharacterProgression progress,string definition,System.Random rolls=null)
        {
            int mana=ManaHealth.Dose(definition);
            if(Stimulants.Supports(definition))
            {
                if(!Stimulants.Use(progress,definition,rolls??throw new ArgumentNullException(nameof(rolls)))) return false;
                if(mana>0) ManaHealth.Restore(progress,mana);
                return true;
            }
            if(mana>0) return ManaHealth.Needed(definition,progress) && ManaHealth.Restore(progress,mana);
            string perk=PotionPerk(definition);
            if(perk==null) return false;
            progress.perks.TryGetValue(perk,out int rank);
            if(rank>=perks[perk].MaxRank) return false;
            progress.perks[perk]=rank+1;
            return true;
        }

        public bool IsProgressionBook(string definition)
            => ItemKey(definition) == Diary || IsSkillSphere(definition) || IsPrintedBook(definition);

        public bool IsPrintedBook(string definition)
            => ItemKey(definition) == AlicornBook || BookSkill(ItemKey(definition)) != null;

        public bool TryReadBook(CharacterProgression progress, string definition, System.Random random)
        {
            definition=ItemKey(definition);
            if (IsSkillSphere(definition))
            {
                progress.skillPoints = checked(progress.skillPoints + 1);
                return true;
            }
            if (definition is Diary or AlicornBook)
            {
                string perk = definition == Diary ? DiaryPerk : AlicornBookPerk;
                if (!perks.ContainsKey(perk))
                    throw new InvalidOperationException($"Для книги {definition} отсутствует перк {perk}.");
                if (progress.perks.TryGetValue(perk, out int rank) && rank > 0) return false;
                progress.perks[perk] = 1;
                return true;
            }

            string skill = BookSkill(definition);
            if (skill == null) return false;
            if (progress.SkillPointsIn(skill) >= MaxSkillPoints(skill))
                skill = random.Next(3) switch { 0 => "attack", 1 => "defense", _ => "knowl" };
            return IncreaseSkill(progress, skill, spendPoint: false);
        }

        private string BookSkill(string definition)
        {
            const string prefix="item:";
            if(definition==null || !definition.StartsWith(prefix,StringComparison.Ordinal)) return null;
            string id=definition.Substring(prefix.Length);
            return skills.TryGetValue(id,out bool advanced) && !advanced ? id : null;
        }

        // Только штатные перки без действующего эффекта. Полученные ранги остаются в профиле.
        public static bool IsPerkEffectPending(string id) => false;

        public const string VagueMemory="vague_memory", GoodMemory="good_memory", PerfectMemory="perfect_memory";
        static int MemoryStep(string id)=>id switch {VagueMemory=>1,GoodMemory=>2,PerfectMemory=>3,_=>0};
        public static bool IsMemoryPerk(string id)=>MemoryStep(id)!=0;
        public static int MemoryTier(CharacterProgression progress)
        {
            if(progress==null)return 0;
            if(progress.perks.GetValueOrDefault(PerfectMemory)>0)return MemoryStep(PerfectMemory);
            if(progress.perks.GetValueOrDefault(GoodMemory)>0)return MemoryStep(GoodMemory);
            return progress.perks.GetValueOrDefault(VagueMemory)>0?MemoryStep(VagueMemory):0;
        }

        // Старые профили уже купили старшие ступени. Не переписываем профиль и не списываем очки повторно.
        public static int PerkRank(CharacterProgression progress,string id)
            => IsMemoryPerk(id) ? (MemoryTier(progress)>=MemoryStep(id)?1:0) : progress.perks.GetValueOrDefault(id);

        public bool CanBuyPerk(CharacterProgression progress, string id)
        {
            if (progress.perkPoints <= 0 || id == null || IsPerkEffectPending(id) ||
                !perks.TryGetValue(id, out var perk) || !perk.Purchasable) return false;
            int rank=PerkRank(progress,id);
            return rank < perk.MaxRank && perk.Requirements.All(requirement =>
                RequirementRank(progress, requirement.Id) >= requirement.AtPerkRank(rank));
        }

        public IEnumerable<(string id, int current, long required)> NextPerkRequirements(CharacterProgression progress, string id)
        {
            if (!perks.TryGetValue(id, out var perk) || !perk.Purchasable) yield break;
            int rank=PerkRank(progress,id);
            if (rank >= perk.MaxRank) yield break;
            foreach (var requirement in perk.Requirements)
                yield return (requirement.Id, RequirementRank(progress, requirement.Id), requirement.AtPerkRank(rank));
        }

        public bool BuyPerk(CharacterProgression progress, string id)
        {
            if (!CanBuyPerk(progress, id)) return false;
            int rank=PerkRank(progress,id);
            progress.perks[id] = rank + 1;
            progress.perkPoints--;
            return true;
        }

        private int RequirementRank(CharacterProgression progress, string id) => id switch
        {
            "level" => progress.Level,
            "guns" => GunRank(progress),
            VagueMemory or GoodMemory => PerkRank(progress,id),
            _ => progress.SkillRank(id, skills[id])
        };

        public int GunRank(CharacterProgression progress)
            => Math.Max(RequirementRank(progress, "smallguns"), RequirementRank(progress, "energy"));

        private static string Id(XElement node) => (string)node.Attribute("id")
            ?? throw new InvalidOperationException($"В каталоге прогрессии отсутствует ID элемента {node.Name}.");
    }
}
