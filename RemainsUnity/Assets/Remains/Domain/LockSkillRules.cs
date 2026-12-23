using System;

namespace Remains.Domain
{
    public static class LockSkillRules
    {
        public static bool HasTool(ActorState actor,int kind)=>kind!=Mechanical ||
            InventoryJournal.Count(actor,"item:screwdriver","screwdriver")>0;
        public static string ToolNotice()=>Content.GameLocalization.UiText("items.needtool","Для механического замка нужна отвёртка.",nameof(LockSkillRules));
        public const int Mechanical = 1, Electronic = 2, Panel = 4, Repair = 5;
        public const float DefaultIntegrity = 10;
        public const int HackerModuleBonus=2;

        public static int RemainingAfterHackFailure(CharacterProgression progress, int? remaining)
            => Math.Max(0, (remaining ?? Remains.Content.ProgressionCatalog.Original.ElectronicLockAttempts(progress)) - 1);

        public static int RolledDifficulty(double basis,int type,double level,double roll)=>
            (int)Math.Floor(basis+(type is Mechanical or Electronic?(.3+roll)*level*.7:roll*level/4));

        public static float FailedMechanicalWear(int difficulty,CharacterProgression progress,bool hasPin,float wearMultiplier,double roll)
        {
            int gap=difficulty-AttemptRating(Mechanical,progress);
            int severity=Math.Clamp(gap,0,2);
            return (float)((severity+(hasPin?0:2)+roll*(2+severity))*wearMultiplier);
        }
        private static readonly double[] StandardChances = { .90, .75, .50, .30, .15, .05, .01 };
        private static readonly double[] ImprovedChances = { .95, .80, .55, .35, .20, .08, .03 };

        public static int Type(ContainerState container)
            => ReadSourceInt(container,"sourceLockType");
        public static int MasterRank(ContainerState container)
            => ReadSourceInt(container,"sourceLockTier");
        public static bool IsLocked(ContainerState container)
            => container.lockLevel>0 && Supported(Type(container));
        public static double ContainerChance(ContainerState box,CharacterProgression progress)
        {
            if(box.trialSealed || box.AlarmArmed || !IsLocked(box) || box.lockHealth==0 || box.hackAttemptsRemaining==0)return 0;
            return SuccessChance(Type(box),box.lockLevel,MasterRank(box),progress);
        }

        public static bool Supported(int kind) => kind is Mechanical or Electronic or Panel or Repair;

        private static int ReadSourceInt(ContainerState container,string key)
            => container.extensions!=null && container.extensions.TryGetValue(key,out var value) &&
                value.Type==Newtonsoft.Json.Linq.JTokenType.Integer ? (int)value : 0;

        public static string SkillId(int kind) => kind switch
        {
            Mechanical => "lockpick",
            Electronic => "science",
            Panel or Repair => "repair",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Неизвестный тип замка.")
        };

        public static double SuccessChance(int kind, int difficulty, int masterRank, CharacterProgression progress,
            bool improvedChance = false)
        {
            _=SkillId(kind);
            if ((kind is Mechanical or Electronic) &&
                Mastery(kind,progress)<masterRank) return 0;
            int gap = difficulty - AttemptRating(kind,progress);
            if (kind == Panel)
                return gap switch { < 0 => .90, 0 => .75, 1 => .40, 2 => .15, _ => 0 };
            if (gap < -2) return 1;
            if (gap > 4) return 0;
            if(kind is Mechanical or Electronic && CarriedItems.Bonus(progress,"upChance")>0)improvedChance=true;
            return (improvedChance ? ImprovedChances : StandardChances)[gap + 2];
        }

        internal static float Mastery(int kind,CharacterProgression progress)=>
            Remains.Content.ProgressionCatalog.Original.SkillRank(progress,SkillId(kind))+
            Stimulants.Add(progress,kind==Mechanical?"unlockMaster":"hackerMaster");

        internal static int AttemptRating(int kind,CharacterProgression progress)
        {
            string skill=SkillId(kind);
            int module=kind==Electronic && progress?.installedModules.Contains("item:mod_hacker")==true?HackerModuleBonus:0;
            return kind is Mechanical or Electronic
                ?module+Math.Clamp(progress?.SkillPointsIn(skill)??0,0,20)+(int)ItemModifiers.Add(progress,kind==Mechanical?"lockPick":"hacker")
                :Remains.Content.ProgressionCatalog.Original.RepairRating(progress);
        }
    }
}
