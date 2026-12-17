using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Remains.Serialization;
namespace Remains.Domain
{
    [Serializable] public class WeaponItemState : ExtensibleState
    {
        public long revision;
        public int rounds;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public string variant;
        // Unity serializes an unset string as "". Both spellings mean base ammunition,
        // including on weapons restored from old loot tables and saves.
        [Newtonsoft.Json.JsonIgnore]
        public string SelectedVariant=>string.IsNullOrEmpty(variant)?null:variant;
        public double? conditionFraction;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool jammed;
        public WeaponItemState Copy()=>StateJson.Copy(this);

        public void InitializeCondition(ItemStack item)
        {
            if(conditionFraction.HasValue) return;
            if(item.extensions!=null && item.extensions.TryGetValue("sourceConditionFraction",out var source))
            {
                if((source.Type!=JTokenType.Integer && source.Type!=JTokenType.Float) ||
                    !ValidCondition(source.Value<double>()))
                    throw new InvalidOperationException($"Некорректная исходная прочность оружия: item={item.id}, definition={item.definition}, value={source}.");
                conditionFraction=source.Value<double>();
                return;
            }
            if(string.IsNullOrWhiteSpace(item.id))
                throw new InvalidOperationException($"Нельзя определить прочность оружия без ID: definition={item.definition}.");
            // Stable between entry preview, host admission and recovery of an older snapshot.
            conditionFraction=.60+.25*EquippedArmorProtection.Roll("legacy-weapon-condition-v1",item.id,item.definition);
        }

        internal static bool ValidCondition(double value)=>value>=0 && value<=1;
    }

    // Item presence/quantity comes from coordinated grants/debits; only the surviving
    // instance's mutable state can be updated by its owner. Never resurrect an item.
    public static class WeaponItemReplication
    {
        public static void AcceptHostCondition(List<ItemStack> local,List<ItemStack> host)
        {
            foreach(var item in host)
            {
                if(item.armorRepairRevision>0)
                {
                    var armor=local.Find(candidate=>candidate.id==item.id && candidate.definition==item.definition);
                    if(armor!=null && armor.armorRepairRevision<item.armorRepairRevision)
                    {
                        armor.armorDurability=item.armorDurability;
                        armor.armorRepairRevision=item.armorRepairRevision;armor.armorGrade=item.armorGrade;
                    }
                }
                if(item.weaponState==null)continue;
                var existing=local.Find(candidate=>candidate.id==item.id && candidate.definition==item.definition);
                if(existing?.weaponState==null) continue;
                if(item.weaponState.revision>existing.weaponState.revision)
                    existing.weaponState=item.weaponState.Copy();
                else
                {
                    if(item.weaponState.conditionFraction.HasValue)existing.weaponState.conditionFraction=item.weaponState.conditionFraction;
                    existing.weaponState.jammed=item.weaponState.jammed;
                }
            }
        }

        public static bool Merge(List<ItemStack> inventory,List<ItemStack> ownerItems)
        {
            var incoming=new Dictionary<string,ItemStack>();
            foreach(var item in ownerItems)
            {
                if(item==null || string.IsNullOrEmpty(item.id) || !incoming.TryAdd(item.id,item)) return false;
            }
            foreach(var item in inventory)
            {
                if(item.weaponState!=null && !Valid(item)) return false;
                if(!incoming.TryGetValue(item.id,out var proposed)) continue;
                if(!EquippedArmorProtection.MergeWear(item,proposed)) return false;
                if(item.weaponState==null && proposed.weaponState==null) continue;
                if(item.definition!=proposed.definition || item.weaponState==null || !Valid(proposed)) return false;
                if(proposed.weaponState.revision<item.weaponState.revision) continue;
                if(proposed.weaponState.SelectedVariant!=item.weaponState.SelectedVariant)return false;
                if(proposed.weaponState.revision==item.weaponState.revision)
                {
                    if(proposed.weaponState.rounds!=item.weaponState.rounds) return false;
                    continue;
                }
                var next=proposed.weaponState.Copy();
                // The owner publishes reloads and recharge. Only the host changes wear.
                next.conditionFraction=item.weaponState.conditionFraction;
                next.jammed=item.weaponState.jammed;
                item.weaponState=next;
            }
            return true;
        }
        private static bool Valid(ItemStack item)=>item.count==1 && item.weaponState!=null &&
            item.weaponState.revision>=0 && item.weaponState.rounds>=0 &&
            (!item.weaponState.conditionFraction.HasValue || WeaponItemState.ValidCondition(item.weaponState.conditionFraction.Value));
    }
}
