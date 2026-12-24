using System;
using Remains.Content;

namespace Remains.Domain
{
    public static class EquippedArmorProtection
    {
        public const string Slot="armor.body";
        public const string AmuletSlot="armor.amulet";

        // Pers.armorParameters applies the visibility multiplier once for each worn slot.
        internal static float Visibility(ActorState actor)=>
            (1f-(Profile(actor)?.Sneak??0f))*(1f-(Amulet(actor)?.Sneak??0f));

        public static float AmuletMultiplier(ActorState actor,string type)
            =>1-(Amulet(actor)?.Resistance(type)??0f);

        internal static ArmorProtectionProfile Amulet(ActorState actor)
        {
            if(actor.cosmeticEquipment is not {version:CosmeticEquipment.Version} gear || CampaignSuit.Active(actor))return null;
            foreach(var selection in gear.entries)
            {
                if(selection.slot!=AmuletSlot || selection.item==null)continue;
                if(!CosmeticEquipment.TryResolve(actor,selection,out var definition,out _))return null;
                return ArmorProtectionCatalog.Current.Get(definition.Id);
            }
            return null;
        }
        public static float ConditionProtection(float condition)
        {
            if(!float.IsFinite(condition) || condition<0 || condition>1) throw new ArgumentOutOfRangeException(nameof(condition));
            return Math.Min(1,.5f+condition);
        }

        public static int DurabilityAfterHit(ArmorProtectionProfile armor,int durability,string damageType,
            float incomingDamage,float wearMultiplier,out bool broken)
        {
            if(armor==null) throw new ArgumentNullException(nameof(armor));
            if(durability<0 || durability>armor.MaximumDurability || !float.IsFinite(incomingDamage) ||
                incomingDamage<0 || !float.IsFinite(wearMultiplier) || wearMultiplier<0)
                throw new ArgumentOutOfRangeException(nameof(durability));
            broken=false;
            if(armor.Indestructible || armor.MaximumDurability==0 ||
                damageType is DamageTypes.Venom or DamageTypes.Emp or DamageTypes.Poison or DamageTypes.Bleed or DamageTypes.Internal)
                return durability;
            float materialWear=damageType switch {DamageTypes.Acid=>2,DamageTypes.Pink=>3,_=>1};
            float remaining=durability-incomingDamage*wearMultiplier*(1-armor.Resistance(damageType))*materialWear;
            // Armor.hp in the original is an int. A fractional remainder between -1 and 0 becomes zero.
            broken=remaining<=-1;
            return remaining<=0?0:(int)remaining;
        }
        // Resolve the same canonical selection as the renderer. No cached copy of equipment statistics on the actor.
        public static ArmorProtectionProfile Profile(ActorState actor,ArmorProtectionCatalog armors=null,CosmeticCatalog cosmetics=null)
            =>Profile(actor,out _,armors,cosmetics);

        private static ArmorProtectionProfile Profile(ActorState actor,out ItemStack piece,
            ArmorProtectionCatalog armors=null,CosmeticCatalog cosmetics=null)
        {
            piece=null;
            if(actor==null) throw new ArgumentNullException(nameof(actor));
            if(CampaignSuit.Active(actor))return null;
            var state=actor.cosmeticEquipment;
            if(state==null) return null;
            CosmeticEquipment.Validate(actor);
            if(state.version!=CosmeticEquipment.Version) return null; // Validate reports the unsupported format.
            foreach(var selection in state.entries)
            {
                if(selection.slot!=Slot || selection.item==null) continue;
                if(!CosmeticEquipment.TryResolve(actor,selection,out var definition,out _,cosmetics)) return null;
                // A visual capability need not declare gameplay protection (for example a modded costume).
                (armors??ArmorProtectionCatalog.Current).TryGet(definition.Id,out var profile);
                piece=InventoryStacks.Find(actor,selection.item);
                return piece?.armorGrade>0?(armors??ArmorProtectionCatalog.Current).Get(ArmorProtectionCatalog.Key(definition.Id,piece.armorGrade)):profile;
            }
            return null;
        }
        public static ArmorProtectionProfile DamageEquippedPiece(ActorState actor,string type,float incoming,out float protectionScale)
        {
            protectionScale=1;
            var armor=Profile(actor,out var piece);
            if(armor==null || armor.MaximumDurability==0 || armor.Indestructible) return armor;
            int current=piece.armorDurability??armor.MaximumDurability;
            int remaining=DurabilityAfterHit(armor,current,type,incoming,ProgressionCatalog.Original.ArmorWearMultiplier(actor.progression),out bool broken);
            if(broken)
            {
                piece.armorDurability=-1;
                CosmeticEquipment.ReconcileInventory(actor);
                return null;
            }
            if(remaining!=current) piece.armorDurability=remaining;
            protectionScale=ConditionProtection((float)remaining/armor.MaximumDurability);
            return armor;
        }
        public static ArmorProtectionProfile ReadEquippedPiece(ActorState actor,out float protectionScale)
        {
            var armor=Profile(actor,out var piece);
            protectionScale=armor is {MaximumDurability:>0} && piece.armorDurability is int durability
                ? ConditionProtection((float)durability/armor.MaximumDurability):1;
            return armor;
        }

        internal static bool MergeWear(ItemStack canonical,ItemStack owner)
        {
            if(owner.armorRepairRevision>canonical.armorRepairRevision) return false;
            if(owner.armorRepairRevision<canonical.armorRepairRevision || !owner.armorDurability.HasValue) return true;
            if(owner.definition!=canonical.definition || owner.armorDurability< -1 ||
                !ArmorProtectionCatalog.Current.TryGet(ArmorProtectionCatalog.Key(canonical.definition,canonical.armorGrade),out var profile) ||
                owner.armorDurability>profile.MaximumDurability) return false;
            // Host grants can carry full durability even for clothing that never wears out.
            if(profile.Indestructible)
                return owner.armorDurability==canonical.armorDurability;
            if(profile.MaximumDurability==0) return false;
            if(!canonical.armorDurability.HasValue || owner.armorDurability<canonical.armorDurability)
                canonical.armorDurability=owner.armorDurability;
            return true;
        }
        public static float Resolve(ArmorProtectionProfile armor,string type,float incoming,float intrinsic,string attackId,string targetId)
            =>Resolve(armor,type,incoming,intrinsic,attackId,targetId,0f);

        public static float Resolve(ArmorProtectionProfile armor,string type,float incoming,float intrinsic,string attackId,string targetId,float armorPiercing,
            float conditionProtection=1,float armorScale=1)
        {
            if(!float.IsFinite(incoming) || incoming<0 || !float.IsFinite(intrinsic) || intrinsic<0 ||
                !float.IsFinite(armorPiercing) || armorPiercing<0)
                throw new InvalidOperationException($"Некорректный расчёт защиты: actor={targetId}, attack={attackId}, damage={incoming}, intrinsic={intrinsic}.");
            var channel=DamageTypes.Channel(type);
            float damage=incoming*(1-(armor?.Resistance(type)??0));
            if(channel==DamageArmorChannel.None) return damage;
            float protection=intrinsic;
            if(armor!=null && Covered(armor.Quality*conditionProtection,attackId,targetId))
                protection+=conditionProtection*(channel==DamageArmorChannel.Physical?armor.Physical:armor.Energy);
            return Math.Max(0,damage-Math.Max(0,protection*armorScale-armorPiercing));
        }
        // Source qual is a per-hit probability. A local stable roll survives duplicate delivery, reload and owner change;
        // it neither consumes gameplay RNG nor depends on frame/time, string.GetHashCode or process hash seeds.
        public static bool Covered(float quality,string attackId,string targetId)
        {
            if(!float.IsFinite(quality) || quality<0 || quality>1) throw new ArgumentOutOfRangeException(nameof(quality));
            return Roll("armor-coverage-v1",attackId,targetId)<quality;
        }

        internal static double Roll(string domain,string attackId,string targetId)
        {
            if(string.IsNullOrWhiteSpace(attackId) || string.IsNullOrWhiteSpace(targetId))
                throw new InvalidOperationException("Для расчёта вероятности попадания нужны ID атаки и цели.");
            uint hash=2166136261;
            Add(domain);Add(attackId);Add(targetId);
            // Avalanche the sequential IDs used by melee contacts and projectile pellets.
            unchecked {hash^=hash>>16;hash*=0x7feb352d;hash^=hash>>15;hash*=0x846ca68b;hash^=hash>>16;}
            return (hash>>8)*(1d/16777216d);
            void Add(string text)
            {
                unchecked
                {
                    // Length prefix prevents concatenation ambiguities even for mod IDs containing separators.
                    hash=(hash^(uint)text.Length)*16777619;
                    foreach(char value in text) hash=(hash^value)*16777619;
                }
            }
        }
    }
}
