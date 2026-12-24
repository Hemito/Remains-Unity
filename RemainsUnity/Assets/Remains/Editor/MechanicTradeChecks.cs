using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    internal static class MechanicTradeChecks
    {
        static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Торговля у механика. "+context);
        }

        public static void Run()
        {
            CampRoomChecks.Run();
            ItemTextChecks.Run();
            HubTradeChecks.Run();
            PlantSupplyChecks.Run();
            CampaignDataChecks.Run();
            CampaignOrderChecks.Run();
            Debug.Log("MechanicTradeChecks PASS");
        }

        internal static void Verify(WorldState world,RoomLayout room,ActorState player)
        {
            var shop=room.stations.Single(p=>p.kind==CampDialogue.Mechanic);
            var bench=room.stations.First(p=>p.kind=="work");
            player.Position=new Vector2(shop.x,shop.y);
            player.weaponInventoryVersion=1;
            world.actors.Add(player);
            HubTrade.Quote[] Goods()=>HubTrade.Offers(player,TradePage.Buy,world,shop).ToArray();
            var initial=Goods();
            Check(initial.Length==17 && initial.Single(q=>q.id=="item:acid") is {stock:30,caps:10} &&
                initial.Single(q=>q.id=="spear") is {stock:1,weaponCondition:>=.6 and <=.85},
                "Начальные товары "+string.Join(",",initial.Select(q=>q.id)));
            Check(!RoomLayout.Load("hub").stations.Any(s=>s.kind==shop.kind) &&
                HubTrade.Offers(player,TradePage.Buy).Any(q=>q.id=="item:acid"),"Верстак свободной игры");
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(25);
            player.progression.skills["barter"]=20;
            player.progression.skills["science"]=9;
            InventoryStacks.Add(player,SharedInventory.Create("item:money",30000));
            var goods=Goods();
            Check(goods.Length==65 && goods.Count(q=>q.weaponCondition.HasValue)==20 &&
                goods.Count(q=>q.weaponCondition==1)==8 &&
                goods.Single(q=>q.id=="armor.amul_berserk") is {stock:1,caps:2000} &&
                !HubTrade.Offers(player,TradePage.Buy,world,bench).Any(q=>goods.Any(g=>g.id==q.id)),
                "Полный ассортимент "+string.Join(",",goods.Select(q=>q.id)));
            var names=ItemTextCatalog.Load();
            var art=new Remains.Presentation.InventoryArtwork();
            var missing=goods.Where(q=>!names.Contains(q.id) || !art.TryGet(q.id,out var icon) || icon==null)
                .Select(q=>q.id).ToArray();
            Check(missing.Length==0,"Нет названий или значков "+string.Join(",",missing));
            var schemes=goods.Where(q=>q.id.StartsWith("item:s_",StringComparison.Ordinal)).ToArray();
            Check(schemes.Length==14 && !goods.Any(q=>q.id is "item:c_owl" or "item:s_owl") &&
                schemes.All(q=>CraftingCatalog.Load().Find(q.id)!=null),"Не подключены схемы "+
                string.Join(",",schemes.Where(q=>CraftingCatalog.Load().Find(q.id)==null).Select(q=>q.id)));
            var tasks=HubTrade.Offers(player,TradePage.Orders,world,shop).Select(q=>q.quest).ToHashSet();
            Check(tasks.SetEquals(new[]{"collectScrew","collectTools","collectFans","collectMolefat","collectCol2",CampaignOrders.DataQuest}) &&
                !HubTrade.Offers(player,TradePage.Orders,world,bench).Any(q=>tasks.Contains(q.quest)),
                "Поручения "+string.Join(",",tasks));
            const string basic="weapon:ripper:grade:0", upgraded="weapon:ripper:grade:1";
            var offer=goods.Single(q=>q.id==basic);
            Check(offer.weaponCondition is >=.60 and <=.85 && offer.caps==Math.Ceiling(1200*.4*offer.weaponCondition.Value),
                "Цена поношенного оружия "+offer.caps);
            var owner=player.Copy();
            var weapon=SharedInventory.Create(upgraded,1);
            weapon.weaponState=new WeaponItemState{conditionFraction=1};
            owner.inventory.Add(weapon);
            Check(!HubTrade.Offers(owner,TradePage.Buy,world,shop).Any(q=>q.id is basic or upgraded),
                "Предлагается вариант не лучше имеющегося");
            var replica=new WorldReplicaCheck(world);
            bool Buy(HubTrade.Quote q,string op)=>HubTrade.TryCommit(world,player,shop,room,q.key,op);
            Check(Buy(offer,"worn") && !Buy(offer,"again") && !Goods().Any(q=>q.id==basic),"Повторная продажа");
            replica.SendProgression(player,"Поношенное оружие");
            var better=Goods().Single(q=>q.id==upgraded);
            Check(better is {stock:1,caps:1440,weaponCondition:1} && Buy(better,"upgrade"),"Улучшенный вариант "+better.caps);
            replica.SendProgression(player,"Улучшенное оружие");
            world=replica.Restore();
            player=world.Find(player.id);
            var first=player.inventory.Single(i=>i.definition==basic);
            var second=player.inventory.Single(i=>i.definition==upgraded);
            Check(first.weaponState?.conditionFraction==offer.weaponCondition && second.weaponState?.conditionFraction==1 &&
                first.id!=second.id && HubTrade.Caps(player)==30000-offer.caps-better.caps &&
                WeaponInventory.Select(player,second.id,out _) && WeaponInventory.Selected(player)==second,
                "Состояние и выбор после восстановления");
            var progress=ProgressionCatalog.Original;
            float Damage(string id)=>progress.ActorWeaponMultiplier(player,id);
            float melee=Damage(upgraded),bullet=Damage("pistol");
            const string amulet="armor.amul_berserk";
            Check(Buy(Goods().Single(q=>q.id==amulet),"amulet"),"Покупка амулета берсерка");
            string amuletId=player.inventory.Single(i=>i.definition==amulet).id;
            Check(CosmeticEquipment.TryEquip(player,amuletId,true,out _) &&
                Mathf.Approximately(Damage(upgraded),melee*1.16f) && Mathf.Approximately(Damage("pistol"),bullet) &&
                !Goods().Any(q=>q.id==amulet),"Применение амулета берсерка");
            Check(CosmeticEquipment.TryEquip(player,amuletId,true,out _) && Mathf.Approximately(Damage(upgraded),melee),
                "Снятие амулета берсерка");
            CampaignSupply.Refill(world.campaign);
            Check(!Goods().Any(q=>q.id is basic or upgraded),"Пополнение оружия");
            Debug.Log("MechanicTrade PASS, 17/65 товаров, 20 вариантов оружия, 6 поручений, восстановление.");
        }
    }
}
