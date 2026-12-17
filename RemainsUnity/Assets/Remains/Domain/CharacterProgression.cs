using System;
using System.Collections.Generic;
using Remains.Serialization;

namespace Remains.Domain
{
    public struct SkillAllocation
    {
        public string id;
        public int expected, amount;
    }

    [Serializable]
    public sealed class CharacterProgression : ExtensibleState
    {
        private static readonly int[] SkillThresholds = { 2, 5, 9, 14, 20 };
        private static readonly int[] AdvancedThresholds = { 5, 11, 18, 26, 35, 45, 56, 68, 82, 100 };
        public const int AdvancedLevel = 20;
        public static readonly IReadOnlyList<int> StandardRanks = Array.AsReadOnly(SkillThresholds);
        public static readonly IReadOnlyList<int> AdvancedRanks = Array.AsReadOnly(AdvancedThresholds);
        public static int RankForPoints(int points, bool advanced) =>
            RankAt(points, advanced ? AdvancedThresholds : SkillThresholds);
        public static int Maximum(bool advanced) => advanced ? AdvancedThresholds[^1] : SkillThresholds[^1];
        public const int CurrentVersion = 1;
        public int version = CurrentVersion;
        public int experience;
        public int skillPoints;
        public int perkPoints;
        public Stimulants stimulants;
        [NonSerialized] internal CarriedItems carried;
        public double reanimationRemaining;
        // A missing value belongs to a profile predating the reserve. Its old injury rank is retained.
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public double? manaHealthFraction;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public HubTradeRecord trade;
        public HashSet<string> learnedModels=new(StringComparer.Ordinal);
        public HashSet<string> installedModules=new(StringComparer.Ordinal);
        public Dictionary<string, int> skills = new(StringComparer.Ordinal);
        public Dictionary<string, int> perks = new(StringComparer.Ordinal);

        private int cachedExperience;
        private int cachedLevel = 1;
        public int Level
        {
            get
            {
                if (cachedExperience != experience)
                {
                    cachedLevel = LevelAt(experience);
                    cachedExperience = experience;
                }
                return cachedLevel;
            }
        }

        [System.Runtime.Serialization.OnDeserialized]
        private void ValidateAfterRead(System.Runtime.Serialization.StreamingContext context) => Validate();

        internal void Validate()
        {
            if (version != CurrentVersion || experience < 0 || skillPoints < 0 || perkPoints < 0)
                throw new InvalidOperationException($"Некорректная прогрессия персонажа: версия={version}, опыт={experience}, очки навыков={skillPoints}, очки перков={perkPoints}.");
            trade?.Validate();
            ValidateRanks(skills, "навык");
            ValidateRanks(perks, "перк");
            if(manaHealthFraction is double reserve && (!double.IsFinite(reserve) || reserve<0 || reserve>1))
                throw new InvalidOperationException($"Некорректная доля магической силы персонажа: {reserve}.");
            if(!double.IsFinite(reanimationRemaining) || reanimationRemaining<0)
                throw new InvalidOperationException("Некорректная перезарядка реанимационного модуля.");
            if(learnedModels==null || learnedModels.Contains(null) || learnedModels.Contains(string.Empty))
                throw new InvalidOperationException("Некорректный список изученных моделей.");
            if(installedModules==null || installedModules.Contains(null) || installedModules.Contains(string.Empty))
                throw new InvalidOperationException("Некорректный список установленных модулей.");
            stimulants?.Validate();
        }

        private static void ValidateRanks(Dictionary<string, int> ranks, string kind)
        {
            if (ranks == null) throw new InvalidOperationException($"Прогрессия персонажа: отсутствует таблица ({kind}).");
            foreach (var rank in ranks)
                if (string.IsNullOrWhiteSpace(rank.Key) || rank.Key.Trim() != rank.Key || rank.Value < 0)
                    throw new InvalidOperationException($"Прогрессия персонажа: недопустимая запись ({kind}), id={rank.Key}, значение={rank.Value}.");
        }

        public static long ExperienceForNextLevel(int level)
        {
            if (level < 1) throw new ArgumentOutOfRangeException(nameof(level));
            double scale = 1 + Math.Max(0, level - 10) / 30d;
            double thousands = 2.5 * level * (level + 1d) * scale * scale;
            return (long)Math.Min(long.MaxValue / 2, Math.Floor(thousands + 0.5) * 1000);
        }

        public void AwardExperience(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            int nextExperience = checked(experience + amount);
            int gainedLevels = LevelAt(nextExperience) - Level;
            int nextSkillPoints = checked(skillPoints + 5 * gainedLevels);
            int nextPerkPoints = checked(perkPoints + gainedLevels);
            experience = nextExperience;
            skillPoints = nextSkillPoints;
            perkPoints = nextPerkPoints;
        }

        public int SkillRank(string id, bool advanced)
        {
            return RankForPoints(SkillPointsIn(id), advanced);
        }

        public int SkillPointsIn(string id) => skills.TryGetValue(id, out int points) ? points : 0;

        // The host alone grants permanent ranks. An owner may have published a newer
        // motion/health revision while the purchase confirmation was in flight.
        public bool AcceptRankAdvance(CharacterProgression confirmed)
        {
            if(confirmed==null || confirmed.version!=version || confirmed.experience<experience)return false;
            static bool Covers(Dictionary<string,int> newer,Dictionary<string,int> older,bool perkRanks=false)
            {
                foreach(var pair in older)
                    if(!(perkRanks && pair.Key==ManaHealth.Trauma) && pair.Value>0 &&
                       (!newer.TryGetValue(pair.Key,out int value) || value<pair.Value))return false;
                return true;
            }
            if(!Covers(confirmed.skills,skills) || !Covers(confirmed.perks,perks,true) ||
                (Covers(skills,confirmed.skills) && Covers(perks,confirmed.perks,true)))return false;
            experience=confirmed.experience;
            skillPoints=confirmed.skillPoints;perkPoints=confirmed.perkPoints;
            skills=new Dictionary<string,int>(confirmed.skills,StringComparer.Ordinal);
            // A late rank confirmation cannot change the local reserve or its injury projection.
            int manaTrauma=perks.GetValueOrDefault(ManaHealth.Trauma);
            perks=new Dictionary<string,int>(confirmed.perks,StringComparer.Ordinal);
            if(manaTrauma>0) perks[ManaHealth.Trauma]=manaTrauma;
            else perks.Remove(ManaHealth.Trauma);
            return true;
        }

        public bool IncreaseSkill(string id, bool advanced, bool spendPoint)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Не указан ID навыка.", nameof(id));
            skills.TryGetValue(id, out int points);
            if (points >= Maximum(advanced) || spendPoint && skillPoints == 0) return false;
            int nextPerkPoints = perkPoints;
            if (id == "knowl" && advanced)
                nextPerkPoints = checked(perkPoints + RankAt(points + 1, AdvancedThresholds) - RankAt(points, AdvancedThresholds));
            skills[id] = points + 1;
            perkPoints = nextPerkPoints;
            if (spendPoint) skillPoints--;
            return true;
        }

        private static int LevelAt(int experience)
        {
            int level = 1;
            while (experience >= ExperienceForNextLevel(level)) level++;
            return level;
        }

        private static int RankAt(int points, int[] thresholds)
        {
            int rank = 0;
            while (rank < thresholds.Length && points >= thresholds[rank]) rank++;
            return rank;
        }
    }
}
