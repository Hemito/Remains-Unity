using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AmuletChecks
    {
        public static void Run(ActorState player)
        {
            InventoryIconRegistration.CheckAuthored(AmuletAuthoring.Manifest,"reward-");
            var rules=new TypeHitProtectionRule();
            player.anatomy="pony";
            ItemStack Item(string id)=>player.inventory.Single(i=>i.definition=="armor."+id);
            void Equip(string id)
            {
                if(!CosmeticEquipment.TryEquip(player,Item(id).id,true,out var reason))
                    throw new InvalidOperationException("Выбор "+id+" "+reason);
            }
            void Hit(int channel,float expected)
            {
                string type=DamageTypes.FromOriginal(channel);
                float received=rules.ResolveContact(player,type,100,"amulet-"+type);
                if(!Mathf.Approximately(received,expected))throw new InvalidOperationException(
                    $"Амулет, {type}, ожидали {expected}, получено {received}.");
            }
            Equip("socks");Equip("amul_expl");
            player=StateJson.Copy(player);
            Hit(4,75);Hit(3,90);Hit(5,100);Hit(19,150);
            Equip("amul_fire");
            if(CosmeticEquipment.IsEquipped(player,Item("amul_expl").id) ||
                !CosmeticEquipment.IsEquipped(player,Item("socks").id))
                throw new InvalidOperationException("Смена амулета нарушила выбор снаряжения.");
            Hit(3,80);Hit(5,90);Hit(4,100);
            if(!Mathf.Approximately(EquippedArmorProtection.AmuletMultiplier(player,DamageTypes.Electric),.9f))
                throw new InvalidOperationException("Сопротивление электричеству.");
            player.level="thunder";
            if(EquippedArmorProtection.AmuletMultiplier(player,DamageTypes.FromOriginal(3))!=1)
                throw new InvalidOperationException("Амулет действует при превращении.");
            player.level="hub";
            Equip("amul_fire");Hit(3,100);
            foreach(string suffix in new[]{"bul","phis","dark","energ","war"})
                InventoryStacks.Add(player,SharedInventory.Create("armor.amul_"+suffix,1));
            Equip("amul_bul");Hit(0,85);Hit(2,100);
            Equip("amul_phis");Hit(1,85);Hit(2,85);Hit(0,100);
            Equip("amul_dark");Hit(16,70);Hit(11,90);
            Equip("amul_energ");Hit(5,85);Hit(6,85);Hit(16,100);
            Equip("amul_fang");Hit(14,70);Hit(10,85);Hit(0,100);
            Equip("amul_war");Hit(0,85);Hit(1,85);Hit(2,85);Hit(4,85);Hit(3,100);Hit(5,100);
            Debug.Log("AmuletChecks PASS, два слота, восемь амулетов, смена, загрузка и снятие.");
        }
    }
}
