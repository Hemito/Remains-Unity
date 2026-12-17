using System;

namespace Remains.Domain
{
    public enum WeaponFireCondition { Ready, Broken, Jammed, Misfire }

    public readonly struct WeaponWear
    {
        private readonly int maximumHealth, wearPerShot;
        private readonly double repairEfficiency;

        public WeaponWear(int maximumHealth,int ammoWear,double repairEfficiency=1)
        {
            if(maximumHealth<=0 || ammoWear<0 || ammoWear==int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(maximumHealth),
                    $"Некорректные параметры прочности: maxhp={maximumHealth}, det={ammoWear}.");
            this.maximumHealth=maximumHealth;
            wearPerShot=1+ammoWear;
            if(!double.IsFinite(repairEfficiency)) throw new ArgumentOutOfRangeException(nameof(repairEfficiency));
            this.repairEfficiency=repairEfficiency;
        }

        public bool CanRepair=>repairEfficiency>0;

        public double AfterRepair(double condition,double repairMultiplier)
        {
            if(!WeaponItemState.ValidCondition(condition)) throw new ArgumentOutOfRangeException(nameof(condition));
            if(!double.IsFinite(repairMultiplier) || repairMultiplier<0)
                throw new ArgumentOutOfRangeException(nameof(repairMultiplier));
            if(!CanRepair) return condition;
            double restored=Math.Floor(maximumHealth*repairMultiplier*repairEfficiency+1e-9);
            return Math.Min(1,condition+restored/maximumHealth);
        }

        public WeaponFireCondition Check(double condition,bool jammed,int magazineSize,double jamMultiplier,double roll)
        {
            if(!WeaponItemState.ValidCondition(condition) || !double.IsFinite(jamMultiplier) ||
                jamMultiplier<0 || !(roll>=0 && roll<1) || magazineSize<0)
                throw new ArgumentException("Недопустимые параметры проверки состояния оружия.");
            if(condition==0) return WeaponFireCondition.Broken;
            if(jammed) return WeaponFireCondition.Jammed;
            double failure=WearPenalty(condition)*jamMultiplier;
            if(roll<failure/Math.Max(20,magazineSize)) return WeaponFireCondition.Jammed;
            return roll<failure/5 ? WeaponFireCondition.Misfire : WeaponFireCondition.Ready;
        }

        public static float MeleeDamageScale(double condition)=>(float)(1-.6*WearPenalty(condition));

        private static double WearPenalty(double condition)
        {
            if(!WeaponItemState.ValidCondition(condition)) throw new ArgumentOutOfRangeException(nameof(condition));
            return Math.Max(0,1-2*condition);
        }

        public double AfterShot(double condition)=>AfterContact(condition,1);

        public double AfterContact(double condition,int contactWear)
        {
            if(!WeaponItemState.ValidCondition(condition)) throw new ArgumentOutOfRangeException(nameof(condition));
            if(contactWear<1) throw new ArgumentOutOfRangeException(nameof(contactWear));
            double remaining=condition*maximumHealth-wearPerShot-(contactWear-1);
            return remaining<=1e-9 ? 0 : remaining/maximumHealth;
        }
    }
}
