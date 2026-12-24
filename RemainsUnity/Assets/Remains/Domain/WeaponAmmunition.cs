using System;
using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    [Serializable] public sealed class WeaponMagazine : WeaponItemState { public string weapon; }

    public static class WeaponAmmunition
    {
        private const float NearFullMana=99f; // 99% of the current 0–100 availability scale.
        // Imported loot uses item:<id>; earlier loadouts used <id>. Both refer to the same ammunition,
        // and a single journal debit consumes available quantities atomically without replacing stack IDs.
        public static string CompatibleAmmo(string id)=>string.IsNullOrEmpty(id)?null:id.StartsWith("item:",StringComparison.Ordinal)?id.Substring(5):"item:"+id;
        public static HashSet<string> CatalogIds(IEnumerable<WeaponDefinition> weapons)
        {
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var weapon in weapons)
                if(!string.IsNullOrEmpty(weapon.ammo))
                {
                    ids.Add(weapon.ammo);
                    ids.Add(CompatibleAmmo(weapon.ammo));
                }
            AmmoVariants.Include(ids,true);
            return ids;
        }
        public static string Ammo(ActorState actor,WeaponDefinition definition)=>Magazine(actor,definition.id)?.SelectedVariant??definition.ammo;
        public static int Reserve(ActorState actor,WeaponDefinition definition)
        {
            if(string.IsNullOrEmpty(definition.ammo))return 0;
            string id=Ammo(actor,definition);
            return InventoryJournal.Count(actor,id,CompatibleAmmo(id));
        }
        public static WeaponItemState Magazine(ActorState actor,string weapon)
        {
            if(actor.weaponInventoryVersion==0) return actor.magazines.Find(m=>m.weapon==weapon);
            if(actor.weaponInventoryVersion!=1) throw new InvalidOperationException($"Неизвестная версия инвентаря оружия: actor={actor.id}, version={actor.weaponInventoryVersion}.");
            var selected=WeaponInventory.Selected(actor);
            return selected?.definition==weapon?selected.weaponState:null;
        }

        public static void Initialize(ActorState actor,bool starter)
        {
            if(actor.weaponInventoryVersion!=0) throw new InvalidOperationException("Старое оснащение нельзя выдавать поверх экземпляров оружия.");
            actor.magazines ??= new List<WeaponMagazine>();
            actor.inventoryUses ??= new List<InventoryUse>();
            foreach(var definition in WeaponCatalog.All)
            {
                // The legacy loadout covers the prototype's own weapons, not the original's arsenal connected as items.
                if(string.IsNullOrEmpty(definition.ammo) || Magazine(actor,definition.id)!=null || definition.id.StartsWith(ExportedWeaponItems.Prefix,StringComparison.Ordinal)) continue;
                actor.magazines.Add(new WeaponMagazine {weapon=definition.id,rounds=starter?definition.magazineSize:0});
                if(starter) InventoryStacks.Add(actor,SharedInventory.Create(definition.ammo,definition.magazineSize*3));
            }
            actor.loadoutVersion=1;
        }

        // After CanSpendShot. One outstanding parent reserves one volley, regardless of pellet count.
        // Only the host debits ammunition (a misfire or recycled charge can cost nothing).
        public static bool HasUnreservedShot(ActorState actor,WeaponDefinition definition,Dictionary<string,string> pendingShots)
        {
            if(!definition.UsesMagazine || pendingShots.Count==0)return true;
            int available=Magazine(actor,definition.id).rounds/definition.ammoPerShot;
            foreach(string item in pendingShots.Values)
                if(item==actor.equippedWeaponItem && --available<=0)return false;
            return available>0;
        }

        internal static bool CanPayMana(ActorState actor,WeaponDefinition definition,float available)
            =>available>=ShotManaCost(actor,definition) || actor.player && available>=NearFullMana &&
                ProgressionCatalog.Original.UsesOriginalMagicSkill(definition.id);

        public static bool CanSpendShot(ActorState actor,WeaponDefinition definition,out string reason)
        {
            reason=null;
            if(actor.weaponInventoryVersion!=0 && !WeaponInventory.Available(actor,definition.id))
            {reason="Выбранное оружие отсутствует или ожидает передачи.";return false;}
            if(actor.player)
            {
                reason=ProgressionCatalog.Original.WeaponRequirementRejection(actor.progression,definition.id,nameof(WeaponAmmunition));
                if(reason!=null) return false;
            }
            if((definition.CastFromHorn && (!actor.player || actor.progression==null ||
                ManaHealth.Current(actor.progression)<ShotMagicCost(actor,definition))) ||
                !CanPayMana(actor,definition,actor.mana))
            {
                reason=GameLocalization.Original("info:noMana[0]/n[0]");
                return false;
            }
            if(definition.UsesMagazine)
            {
                var magazine=Magazine(actor,definition.id);
                if(magazine==null) {reason=$"Нет магазина оружия {definition.id}. Проверьте сохранение и набор модов.";return false;}
                if(!AmmoVariants.Matches(magazine.SelectedVariant,definition.ammo))
                    throw new InvalidOperationException($"Несовместимый вариант предмета {magazine.SelectedVariant} у {definition.id}.");
                if(magazine.rounds<definition.ammoPerShot) {reason=definition.rechargeSeconds>0?"Оружие подзаряжается.":"Магазин пуст. Перезарядите оружие.";return false;}
                if(magazine.revision==long.MaxValue) throw new InvalidOperationException("Исчерпан номер состояния магазина.");
            }
            return true;
        }
        public static bool SpendShot(ActorState actor,WeaponDefinition definition,out string reason)
            => SpendShot(actor,definition,out reason,false);

        private static bool SpendShot(ActorState actor,WeaponDefinition definition,out string reason,bool training)
        {
            if(!CanSpendShot(actor,definition,out reason)) return false;
            if(definition.UsesMagazine)
            {
                var magazine=Magazine(actor,definition.id);
                if(!RecyclesEnergyAmmo(actor,definition.ammo)) magazine.rounds-=definition.ammoPerShot;
                magazine.revision++;
            }
            actor.mana=Math.Max(0f,actor.mana-ShotManaCost(actor,definition));
            if(definition.CastFromHorn && !training)
                ManaHealth.Spend(actor.progression,ShotMagicCost(actor,definition));
            return true;
        }

        public static bool SpendHostShot(ActorState actor,WeaponDefinition definition,out string reason,bool training=false)
        {
            float before=actor.mana;
            if(!SpendShot(actor,definition,out reason,training)) return false;
            // Same cumulative coordinator debit used by telekinetic throws. Keep its saved key.
            actor.telekineticThrowManaSpent+=before-actor.mana;
            return true;
        }

        public static float ManaAfterHostDebits(ActorState local,double authoritativeSpent)
            =>ManaAfterHostDebits(local.mana,local.telekineticThrowManaSpent,authoritativeSpent);

        internal static float ManaAfterHostDebits(float mana,double acknowledged,double authoritativeSpent)
            =>Math.Max(0,mana-(float)Math.Max(0,authoritativeSpent-acknowledged));

        private static bool RecyclesEnergyAmmo(ActorState actor,string ammo)
        {
            if(!actor.player || actor.progression==null ||
                ammo is not ("batt" or "energ" or "crystal" or "item:batt" or "item:energ" or "item:crystal")) return false;
            float chance=ProgressionCatalog.Original.EnergyAmmoRecycleChance(actor.progression);
            return chance>0f && UnityEngine.Random.value<chance;
        }

        public static float ShotMagicCost(ActorState actor,WeaponDefinition definition)
            => definition.manaHealthCost*ProgressionCatalog.Original.WeaponManaMultiplier(actor.progression,definition.id)*CampaignSuit.Factor(actor,"allDManaMult");

        public static float ShotManaCost(ActorState actor,WeaponDefinition definition)
            => definition.manaCost>0 && actor is {player:true,progression:not null}
                ? definition.manaCost*ProgressionCatalog.Original.WeaponManaMultiplier(actor.progression,definition.id)*CampaignSuit.Factor(actor,"allDManaMult")
                : definition.manaCost;

        public static int ReloadAmount(ActorState actor,WeaponDefinition definition)
        {
            if(actor.weaponInventoryVersion!=0 && !WeaponInventory.Available(actor,definition.id)) return 0;
            var magazine=Magazine(actor,definition.id);
            if(magazine==null || !definition.UsesMagazine || definition.rechargeSeconds>0) return 0;
            if(definition.unlimitedReserve || EnclaveWing.Supplies(actor,definition.id)) return Math.Max(0,definition.magazineSize-magazine.rounds);
            return Math.Max(0,Math.Min(definition.magazineSize-magazine.rounds,Reserve(actor,definition)));
        }

        // The host can advance the actor revision (e.g. combat XP) while the owner
        // finishes reloading. Replay just this transaction, never the older actor.
        public static bool AcceptLateReload(ActorState host,ActorState owner)
        {
            if(!host.player || host.down || !owner.player || owner.down || host.id!=owner.id || host.level!=owner.level ||
                host.generation!=owner.generation || host.lifecycleSequence!=owner.lifecycleSequence ||
                host.weaponInventoryVersion!=1 || owner.weaponInventoryVersion!=1 ||
                host.weaponSelectionRevision!=owner.weaponSelectionRevision || host.equippedWeaponItem!=owner.equippedWeaponItem ||
                WeaponInventory.Selected(host) is not {weaponState:{} current} item ||
                WeaponInventory.Selected(owner) is not {weaponState:{} next} proposed ||
                item.definition!=proposed.definition || next.rounds<=current.rounds ||
                current.revision==long.MaxValue || next.revision!=current.revision+1 ||
                next.SelectedVariant!=current.SelectedVariant || owner.inventoryUses is not {Count:>0} ledger ||
                ledger[ledger.Count-1] is not {} receipt)return false;
            var definition=WeaponCatalog.Get(item.definition);
            if(definition.unlimitedReserve || EnclaveWing.Supplies(host,item.definition) ||
                next.rounds-current.rounds!=ReloadAmount(host,definition))return false;
            return CompleteReload(host,definition,receipt);
        }

        public static bool CompleteReload(ActorState actor,WeaponDefinition definition)=>CompleteReload(actor,definition,null);
        private static bool CompleteReload(ActorState actor,WeaponDefinition definition,InventoryUse expected)
        {
            int count=ReloadAmount(actor,definition);
            if(count==0) return false;
            var magazine=Magazine(actor,definition.id);
            if(magazine.revision==long.MaxValue) throw new InvalidOperationException("Исчерпан номер состояния магазина.");
            string id=magazine.SelectedVariant??definition.ammo;
            if(!AmmoVariants.Matches(magazine.SelectedVariant,definition.ammo) || !definition.unlimitedReserve && !EnclaveWing.Supplies(actor,definition.id) && !InventoryJournal.Consume(actor,id,count,CompatibleAmmo(id),expected)) return false;
            magazine.rounds+=count;magazine.revision++;
            actor.revision++;
            return true;
        }

        // Weapon.actions: t_rech counts only while below holder and t_attack == 0; each interval adds one round.
        public static bool AdvanceRecharge(WeaponItemState magazine,WeaponDefinition definition,ref float remaining,float dt)
        {
            if(!float.IsFinite(dt) || dt<0) throw new InvalidOperationException("Некорректный шаг самоподзарядки: "+dt);
            if(definition.rechargeSeconds<=0 || magazine.rounds>=definition.magazineSize || dt==0) return false;
            if(!float.IsFinite(remaining) || remaining<=0 || remaining>definition.rechargeSeconds)
                throw new InvalidOperationException($"Некорректный таймер самоподзарядки: weapon={definition.id}, remaining={remaining}.");
            remaining-=dt;
            if(remaining>0) return false;
            int count=Math.Min(definition.magazineSize-magazine.rounds,1+(int)Math.Floor(-remaining/definition.rechargeSeconds));
            if(magazine.revision==long.MaxValue) throw new InvalidOperationException("Исчерпан номер состояния магазина.");
            magazine.rounds+=count;magazine.revision++;
            remaining=magazine.rounds==definition.magazineSize?definition.rechargeSeconds:remaining+count*definition.rechargeSeconds;
            return true;
        }
    }
}
