using System;
using System.Text;
using Remains.Domain;
using Remains.Gameplay;

namespace Remains.Content
{
    // Descriptions follow the same recipe, repair and progression catalogs as the host.
    public static class ItemUseDetails
    {
        public static bool IsCarried(string id)=>CarriedItemCatalog.Original.Find(id)!=null;
        public static string FormatCarried(string id,string text)=>CarriedItemCatalog.Original.Find(id).Describe(text);

        // A mission object is useful even if its only inventory action is the telekinetic grip.
        // Leave the two collection counters on the more specific HubTrade route.
        internal static string MissionInfo(ExportedItemEntry entry)
        {
            if(entry.key=="item:rollup")return "unity/items/smoke_order";
            if(entry.ItemType=="spec" || entry.key is HubTrade.PulseBomb or CampaignKeys.CellarItem or CampaignOrders.PaintKey or
                "item:key_raiders" or "item:key_sewer" or "item:key_cat" or "item:key_gruz" or "item:key_necr" or
                "item:key_zebra" or "item:key_encl" or "item:key_ranger")return entry.key+"[0]/info[0]";
            return null;
        }

        public static string InfoKey(string id)
        {
            id=StimulantCatalog.Canonical(id);
            if(id is LostPistol.Pistol or LostPistol.TextId)return LostPistol.TextId+"[0]/info[0]";
            if(id is PhoenixFriendship.Whistle or PhoenixFriendship.Cookie)return id+"[0]/info[0]";
            if(ReturnRune.IsRune(id))return "unity/items/return";
            if(id=="item:potMP" || id!="item:potion_mage" && ManaHealth.Dose(id)>0)return id+"[0]/info[0]";
            if(id=="item:screwdriver")return "unity/items/tool";
            if(AmmoVariants.Find(id)!=null)return "unity/items/ammo_variant";
            if(id=="item:x37")return "unity/items/remote";
            if(id=="item:gel")return "unity/items/gel";
            if(HubTradeCatalog.InfoKey(id) is {} tradeKey)return tradeKey;
            if(id.StartsWith(ExportedWeaponItems.Prefix,StringComparison.Ordinal) && !WeaponCatalog.Contains(id))
                return "unity/items/model_pending";
            if(id.StartsWith("item:",StringComparison.Ordinal) && ExportedContentCatalog.Load().TryItem(id,out var entry))
            {
                if(entry.ItemType=="scheme" && CraftingCatalog.Load().Find(id)==null)return "unity/items/scheme_pending";
                if(MissionInfo(entry) is {} mission)return mission;
                if(entry.ItemType=="key")return "unity/items/key_pending";
                if(entry.ItemType=="paint")return "unity/items/paint";
                if(entry.ItemType=="spell")return "unity/items/spell_pending";

            }
            if(InventoryNotes.Key(id) is {} note)return note+"[0]/info[0]";
            if(id=="armor.antirad")return "armor:antirad[0]/info[0]";
            if(id is "item:dart" or "item:spikenail" or "item:saw")return id+"[0]/info[0]";
            if(id is "item:gren40" or "item:rocket" or "item:p5" or "item:recharg")
                return WeaponCatalog.UsesAmmo(id)?null:"unity/items/ammo_pending";
            if(id.StartsWith(ExportedWeaponItems.Prefix,StringComparison.Ordinal) && WeaponCatalog.Contains(id) &&
                OriginalWeaponIds.SourceId(id) is "arson" or "flamer" or "bfg")
                return "weapon:"+OriginalWeaponIds.SourceId(id)+"[0]/info[0]";
            if(WeaponCatalog.UsesAmmo(id) && CraftingCatalog.Load().IsIngredient(id))return "unity/items/ammo_material";
            if(id=="item:potion_chance")return id+"[0]/info[0]";
            if(id==RatForm.Item)return "item:potion_rat[0]/info[0]";
            if(id=="item:potion_fly")return "unity/items/flight";
            if(id=="item:potion_infra")return "unity/items/infra";
            if(id=="item:stealth")return "unity/items/stealth";
            int kind=LockTools.Kind(id);
            if(kind!=0)return kind==LockSkillRules.Mechanical?"unity/items/runa":"unity/items/reboot";
            if(CarriedItemCatalog.Original.Find(id) is {} passive)
                return passive.id.StartsWith("item:stat_",StringComparison.Ordinal) || passive.id is "item:blackbook" or "item:impl_regen"
                    ?"unity/items/"+passive.id.Substring(5):passive.id+"[0]/info[0]";
            if(Restorative.Find(id)!=null)return null;
            if(id=="rep" || id=="pin")id="item:"+id;
            if(id.StartsWith("item:",StringComparison.Ordinal))
            {
                if(id=="item:detoxin")return null;
                if(StimulantCatalog.Original.Find(id,out var effect))return effect.Alcohol?id+"[0]/info[0]":effect.InfoKey;
                if(id is "item:rep" or "item:pin" || CraftingStation.PortableKind(id)!=null || ProgressionCatalog.Original.IsProgressionBook(id) ||
                    ProgressionCatalog.IsProgressionPotion(id) || ItemRadiationCures.Amount(id)>0 ||
                    ArmorProtectionCatalog.Current.IsRepairPart(id) || CraftingCatalog.Load().IsInstalledOutput(id))
                    return id+"[0]/info[0]";
            }
            string mine=MineRules.PlacedWeapon(id);
            if(mine!=null)return "weapon:"+mine+"[0]/info[0]";
            if(id.StartsWith("item:",StringComparison.Ordinal) && WeaponCatalog.IsGrenade(id) && !LightTestItems.IsLight(id))
                return "weapon:"+id.Substring(5)+"[0]/info[0]";
            return null;
        }

        public static string Describe(ItemTextCatalog texts,string id,string russian,string context,CharacterProgression progress,KeyboardBindings keys)
        {
            var catalog=CraftingCatalog.Load();
            if(!catalog.IsIngredient(id))return PrimaryDescription(texts,id,russian,context,progress,keys);
            var result=new StringBuilder();
            if(InfoKey(id)!=null || Restorative.Find(id)!=null || id=="item:detoxin")
                result.Append(PrimaryDescription(texts,id,russian,context,progress,keys)).Append('\n');
            result.Append(GameLocalization.Ui("items.ingredient"));
            foreach(var use in catalog.Uses(id))
                result.Append('\n').Append(texts.Name(use.output,context)).Append(" · × ").Append(use.needs[id]);
            return result.ToString();
        }

        private static string PrimaryDescription(ItemTextCatalog texts,string id,string russian,string context,CharacterProgression progress,KeyboardBindings keys)
        {
            if(Restorative.Find(id) is {} dose)
            {
                var lines=new StringBuilder();
                float scale=ProgressionCatalog.Original.MedicineFactor(progress);
                if(dose.instant+dose.gradual>0)
                    lines.Append(GameLocalization.Original("pip:hp[0]/n[0]")).Append($" +{(dose.instant+dose.gradual)*scale:0.##}");
                if(dose.radiation>0) lines.Append(GameLocalization.Original("pip:rad[0]/n[0]")).Append($" −{dose.radiation*scale:0.##}");
                if(dose.poison!=0)
                {
                    if(lines.Length>0)lines.Append('\n');
                    lines.Append(GameLocalization.Original("pip:poison[0]/n[0]")).Append(dose.poison>0?" −":" +").Append(Math.Abs(dose.poison));
                    if(StimulantCatalog.Original.Find(dose.key,out var antidote))
                        lines.Append('\n').Append(antidote.FormatDescription(1,GameLocalization.Text(antidote.InfoKey,russian,context),keys));
                }
                return lines.ToString();
            }
            var recipes=CraftingCatalog.Load();
            var recipe=recipes.Find(id);
            if(recipe!=null)
            {
                var result=new StringBuilder(CraftingStation.TitleFor(recipe.station));
                result.Append(" · ").Append(texts.Name(recipe.output,context)).Append(" × ").Append(recipe.amount);
                foreach(var pair in recipe.needs)
                    result.Append('\n').Append(texts.Name(pair.Key,context)).Append(" × ").Append(pair.Value);
                return result.ToString();
            }
            if(id=="item:detoxin")
                return GameLocalization.Ui("items.detoxin")+
                    "\n"+GameLocalization.Original("pip:poison[0]/n[0]")+" −"+StimulantCatalog.Original.poisonCure;
            string key=InfoKey(id);
            if(key!=null)
            {
                if(key=="unity/items/remote")return GameLocalization.Ui("unity/items/remote",keys.Label(PlayerBinding.Reload));
                if(key=="unity/items/ammo_variant")return GameLocalization.Ui("unity/items/ammo_variant",keys.Label(PlayerBinding.Reload));
                if(key=="unity/items/flight")return GameLocalization.Ui("unity/items/flight",keys.Label(PlayerBinding.Jump),
                    keys.Label(PlayerBinding.Up),keys.Label(PlayerBinding.Down));
                string text=GameLocalization.Text(key,russian,context).Replace("[br]","\n");
                if(ManaHealth.Dose(id)>0 || id=="item:potMP")text+=ManaHealth.Summary(id,progress,context);
                if(IsCarried(id))return FormatCarried(id,text);
                if(StimulantCatalog.Original.Find(id,out var effect))
                {
                    if(id==RatForm.Item)return text+"\n"+effect.FormatDescription(1,GameLocalization.Text(effect.InfoKey,russian,context),keys);
                    if(effect.Alcohol)
                    {
                        double previous=progress?.stimulants?.effects.Find(active=>active.id==effect.id)?.seconds??0;
                        int rank=effect.RankAt(previous+StimulantCatalog.Original.AlcoholSeconds(id));
                        return text+"\n"+effect.FormatDescription(rank,GameLocalization.Text(effect.DescriptionKey(rank),russian,context),keys);
                    }
                    return effect.FormatDescription(progress==null || effect.TimedOnly?1:ProgressionCatalog.Original.StimulantModifiers(progress).level,text,keys);
                }
                if(id=="item:mod_hacker")return text.Replace("#1",LockSkillRules.HackerModuleBonus.ToString());
                if(id=="item:mod_holo")return text.Replace("#1",ProgressionCatalog.HologramPercent+"%");
                return text;
            }
            string description=GameLocalization.ItemDescription(id,russian,context);
            if(id is "p10" or "batt")
                description+="\n"+GameLocalization.Ui("source.SelectedItemHudPresentation.5423b10df68783af",keys.Label(PlayerBinding.Reload));
            return description;
        }
    }
}
