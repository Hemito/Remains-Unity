using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Editor
{
    public static class ClinicChecks
    {
        private static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Проверка лагеря. "+context);
        }
        public static void Run()
        {
            CampRoomChecks.Run();
            HubTradeChecks.Run();
            CampaignOrderChecks.Run();
            AutoDocRepairChecks.Run();
            CampaignPatientChecks.Run();
            FishChecks.Run();
            Debug.Log("ClinicChecks PASS");
        }

        internal static void CheckDoctor(WorldState world,RoomLayout room,ActorState player)
        {
            var shop=room.stations.Single(p=>p.kind==CampDialogue.Doctor);
            var bench=room.stations.First(p=>p.kind=="work");
            player.Position=new Vector2(shop.x,shop.y);
            world.actors.Add(player);
            HubTrade.Quote[] Goods()=>HubTrade.Offers(player,TradePage.Buy,world,shop).ToArray();
            var initial=Goods();
            Check(initial.Length==16 && initial.Single(q=>q.id=="item:pot1") is {stock:25,caps:50},
                "Начальные товары врача "+string.Join(",",initial.Select(q=>q.id)));
            Check(!RoomLayout.Load("hub").stations.Any(s=>s.kind==shop.kind) &&
                HubTrade.Offers(player,TradePage.Buy).Any(q=>q.id=="item:pot1"),"Верстак свободной игры");
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(21);
            player.progression.skills["barter"]=20;
            InventoryStacks.Add(player,SharedInventory.Create("item:money",30000));
            var goods=Goods();
            Check(goods.Length==26 && goods.All(q=>q.id!=CampaignPatient.Vaccine) &&
                !HubTrade.Offers(player,TradePage.Buy,world,bench).Any(q=>goods.Any(g=>g.id==q.id)),
                "Товары до диагноза "+string.Join(",",goods.Select(q=>q.id)));
            var tasks=HubTrade.Offers(player,TradePage.Orders,world,shop).Select(q=>q.quest).ToHashSet();
            Check(tasks.SetEquals(new[]{AutoDocRepair.Id,"collectFishfat","collectTmed","collectRecipes"}) &&
                !HubTrade.Offers(player,TradePage.Orders,world,bench).Any(q=>tasks.Contains(q.quest)),
                "Поручения врача "+string.Join(",",tasks));
            const string implant="item:impl_skin";
            var offer=goods.Single(q=>q.id==implant);
            var other=player.Copy();
            InventoryStacks.Add(other,SharedInventory.Create(implant,1));
            Check(!HubTrade.Offers(other,TradePage.Buy,world,shop).Any(q=>q.id==implant),"Продажа уже имеющегося импланта");
            player.Position=Vector2.zero;
            Check(!HubTrade.TryCommit(world,player,shop,room,offer.key,"remote"),"Покупка издалека");
            player.Position=new Vector2(shop.x,shop.y);
            var replica=new WorldReplicaCheck(world);
            Check(offer is {stock:1,caps:10000} && HubTrade.TryCommit(world,player,shop,room,offer.key,"implant") &&
                HubTrade.Caps(player)==20000 && InventoryJournal.Count(player,implant)==1 &&
                !Goods().Any(q=>q.id==implant),"Цена и получение импланта");
            replica.SendProgression(player,"Покупка импланта");
            var zebra=new CraftingStation{level=CraftingStation.ZambeziLevel,kind=CraftingStation.Zambezi};
            const string drug="item:mint";
            int Stock(CraftingStation vendor)=>HubTrade.Offers(player,TradePage.Buy,world,vendor).Single(q=>q.id==drug).stock;
            int local=Stock(shop),remote=Stock(zebra);
            var mint=Goods().Single(q=>q.id==drug);
            Check(HubTrade.TryCommit(world,player,shop,room,mint.key,"mint") &&
                !HubTrade.TryCommit(world,player,shop,room,mint.key,"stale"),"Покупка у врача по старой цене");
            replica.SendProgression(player,"Лекарства врача");
            world=replica.Restore();
            player=world.Find(player.id);
            Check(Stock(shop)==local-1 && Stock(zebra)==remote,"Остатки у врача и Замбези после загрузки");
            CampaignSupply.Refill(world.campaign);
            Check(local==5 && remote==5 && Stock(shop)==7 && Stock(zebra)==8 &&
                !Goods().Any(q=>q.id==implant),"Пополнение у врача и Замбези");
            Debug.Log("DoctorTrade PASS, 16/26 товаров до диагноза, 4 поручения, импланты и пополнение.");
        }
    }
}
