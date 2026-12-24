using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    internal static class DemolitionTradeChecks
    {
        static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Торговля у подрывника. "+context);
        }

        public static void Run()
        {
            CampRoomChecks.Run();
            CryoChecks.Run();
            CampaignOrderChecks.Run();
            HuntChecks.Run();
            DeliveryChecks.Run();
            HubTradeChecks.Run();
            Debug.Log("DemolitionTradeChecks PASS");
        }

        internal static void Verify(WorldState world,RoomLayout room,ActorState player)
        {
            var shop=room.stations.Single(p=>p.kind==CampDialogue.Demolitions);
            var bench=room.stations.First(p=>p.kind=="work");
            player.Position=new Vector2(shop.x,shop.y);
            player.weaponInventoryVersion=1;
            world.actors.Add(player);
            HubTrade.Quote[] Goods()=>HubTrade.Offers(player,TradePage.Buy,world,shop).ToArray();
            var initial=Goods();
            Check(initial.Length==18 && initial.Single(q=>q.id=="item:gren40") is {stock:33,caps:25} &&
                initial.Single(q=>q.id=="weapon:glau1:grade:0") is {stock:1,weaponCondition:>=.6 and <=.85},
                "Начальные товары "+string.Join(",",initial.Select(q=>q.id)));
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(25);
            player.progression.skills["barter"]=20;
            player.progression.skills["explosives"]=14;
            InventoryStacks.Add(player,SharedInventory.Create("item:money",30000));
            var goods=Goods();
            Check(goods.Length==40 && goods.Count(q=>q.weaponCondition.HasValue)==6 &&
                goods.Count(q=>q.weaponCondition==1)==2 && goods.All(q=>!CryoTrial.Supply(q.id)) &&
                goods.Single(q=>q.id=="item:mworkexpl") is {stock:1,caps:1000},
                "Ассортимент до криоиспытания "+string.Join(",",goods.Select(q=>q.id)));
            var tasks=HubTrade.Offers(player,TradePage.Orders,world,shop).Select(q=>q.quest).ToHashSet();
            Check(tasks.SetEquals(new[]{"collectNitro","collectSmoke",CampaignHunts.Ants,CryoTrial.Id,"collectSpgren"}) &&
                !HubTrade.Offers(player,TradePage.Orders,world,bench).Any(q=>tasks.Contains(q.quest)),
                "Поручения "+string.Join(",",tasks));
            Check(!HubTrade.Offers(player,TradePage.Buy,world,bench).Any(q=>goods.Any(g=>g.id==q.id)) &&
                HubTrade.Offers(player,TradePage.Buy).Any(q=>q.id=="item:mworkexpl"),"Верстак свободной игры");
            var names=ItemTextCatalog.Load();
            var art=new Remains.Presentation.InventoryArtwork();
            var missing=goods.Where(q=>!names.Contains(q.id) || !art.TryGet(q.id,out var icon) || icon==null)
                .Select(q=>q.id).ToArray();
            Check(missing.Length==0,"Нет названий или значков "+string.Join(",",missing));
            var schemes=goods.Where(q=>q.id.StartsWith("item:s_",StringComparison.Ordinal)).ToArray();
            Check(schemes.Length==6 && schemes.All(q=>CraftingCatalog.Load().Find(q.id)!=null),"Схемы");
            var unused=goods.Where(q=>q.weaponCondition==null && !schemes.Contains(q) && q.id!="item:mworkexpl" &&
                !CraftingCatalog.Load().IsIngredient(q.id) && !WeaponCatalog.IsGrenade(q.id) &&
                MineRules.PlacedWeapon(q.id)==null && !WeaponCatalog.UsesAmmo(q.id)).Select(q=>q.id).ToArray();
            Check(unused.Length==0,"Нет применения у "+string.Join(",",unused));
            var replica=new WorldReplicaCheck(world);
            void Buy(string id)
            {
                var row=Goods().Single(q=>q.id==id);
                long before=HubTrade.Caps(player);
                Check(HubTrade.TryCommit(world,player,shop,room,row.key,"buy-"+id) &&
                    !HubTrade.TryCommit(world,player,shop,room,row.key,"stale-"+id) &&
                    HubTrade.Caps(player)==before-row.caps,"Оплата "+id);
                replica.SendProgression(player,"Покупка "+id);
            }
            const string launcher="weapon:glau:grade:1",mine="weapon:hmine:grade:0",variant="item:gren40_8";
            foreach(string item in new[]{launcher,variant,mine,"grenade","item:dinamit","item:mworkexpl"})Buy(item);
            world=replica.Restore();player=world.Find(player.id);
            ItemStack Item(string id)=>player.inventory.Single(i=>i.definition==id);
            Check(!Goods().Any(q=>q.id is launcher or "weapon:glau:grade:0" or "item:mworkexpl") &&
                Goods().Single(q=>q.id==mine).held==1 && Goods().Single(q=>q.id==variant).held==1,"Загрузка покупок");
            var weapon=WeaponCatalog.Get(launcher);
            Check(WeaponInventory.Select(player,Item(launcher).id,out _) && AmmoVariants.Select(player,Item(variant)) &&
                WeaponAmmunition.Reserve(player,weapon)==1 && WeaponAmmunition.CompleteReload(player,weapon) &&
                WeaponAmmunition.Magazine(player,launcher) is {rounds:1,SelectedVariant:variant},"Зарядка гранатомёта");
            Check(WeaponInventory.Select(player,Item("grenade").id,out _) &&
                WeaponInventory.Select(player,Item("item:dinamit").id,out _),"Выбор гранаты и динамита");
            Check(HeldItemSelection.Select(player,Item(mine).id,out _) && SessionMines.HoldsMine(player) &&
                MineRules.TryDrop(room,player.Position+Vector2.up*.5f,WeaponCatalog.Get("hmine").mine,out var ground) &&
                Mathf.Abs(ground.y-player.y)<.1f,"Установка мины у продавца");
            const string kit="item:mworkexpl";
            Check(CraftingStation.ForKit(Item(kit).definition,"hub").HasKit(player) &&
                DroppedItemShapeCatalog.Require(kit).sprite==art.Require(kit),"Набор подрывника");
            int Count(string id)=>Goods().Single(q=>q.id==id).stock;
            Check(Count("item:gren40")==33 && Count(variant)==15,"Начальный запас после покупки");
            CampaignSupply.Refill(world.campaign);
            Check(Count("item:gren40")==50 && Count(variant)==24,"Первая поставка");
            CampaignSupply.Refill(world.campaign);
            Check(Count("item:gren40")==67 && Count(variant)==33,"Вторая поставка");
            CampaignSupply.Refill(world.campaign);
            Check(Count("item:gren40")==67 && Count(variant)==34,"Предел после третьей поставки");
            Debug.Log("DemolitionTrade PASS, 18/40 товаров до криоиспытания, 5 поручений, восстановление и зарядка.");
        }
    }
}
