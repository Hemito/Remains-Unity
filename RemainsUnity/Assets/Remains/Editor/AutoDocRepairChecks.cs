using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class AutoDocRepairChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Ремонт АвтоДока. "+detail);
        }

        public static void Run()
        {
            CosmeticCatalog.Load();Anatomy.Load();WeaponCatalog.Load();
            foreach(int points in new[]{5,19,20})RunRoute(points);
            Debug.Log("AutoDocRepairChecks PASS, 11 деталей, ранги 1, 2, 4, 5, загрузка, лечение и свободная игра");
        }

        static void RunRoute(int points)
        {
            var catalog=CampaignCatalog.Load();
            var parts=catalog.quests[AutoDocRepair.Id].parts;
            var hub=RoomLayout.Load("hub");
            var point=hub.stations.Single(s=>AutoDoc.Available(s,null));
            var vendor=hub.stations.First(HubTrade.Available);
            var world=new WorldState();
            var actor=new ActorState{id="mechanic",owner="mechanic",player=true,connected=true,anatomy="pony",
                health=50,level="hub",weaponInventoryVersion=1,progression=new CharacterProgression()};
            world.actors.Add(actor);
            void Reload()
            {
                world=StateJson.Copy(world);
                actor=world.Find("mechanic");
                world.campaign.Validate();
            }
            HubTrade.Quote Row()=>HubTrade.Offers(actor,TradePage.Orders,world,vendor).SingleOrDefault(q=>q.quest==AutoDocRepair.Id);
            bool Give(string key,string op)
            {
                actor.Position=new Vector2(vendor.x,vendor.y);
                return HubTrade.TryCommit(world,actor,vendor,hub,key,op);
            }
            bool Use(string service,string op)
            {
                actor.Position=new Vector2(point.x,point.y);
                return AutoDoc.TryCommit(world,actor,point,hub,AutoDoc.Prefix+service,op);
            }
            void Finish(string id)
            {
                Reload();
                Check(CampaignProgress.Finish(world.campaign,"hub",id,catalog,out _) &&
                    !CampaignProgress.Finish(world.campaign,"hub",id,catalog,out _),id);
            }
            void Attempt(string op,string expected)
            {
                Check(Use(AutoDocRepair.Service,op) && !Use(AutoDocRepair.Service,op) &&
                    !Use(AutoDocRepair.Service,op+"-pending"),op);
                Finish(expected);
            }
            InventoryStacks.Add(actor,SharedInventory.Create(AutoDoc.Gel,100));
            Check(Row()==null && !Use(AutoDocRepair.Service,"no-story") && Use("hp","free"),"Свободная игра");
            actor.health=50;
            int gel=AutoDoc.Stock(actor);
            world.campaign=new CampaignState();
            hub=RoomLayout.Load("hub",world);
            vendor=hub.stations.Single(s=>s.kind==CampDialogue.Doctor);
            point=hub.stations.Single(s=>s.kind=="himlab");
            Check(!Use(AutoDocRepair.Service,"wrong-site") && !world.campaign.objectives.ContainsKey(AutoDocRepair.Id),
                "В кампании лаборатория не заменяет аппарат");
            point=hub.stations.Single(s=>AutoDoc.Available(s,world.campaign));
            actor.Position=new Vector2(point.x,point.y);
            Check(point.id=="hub:resident:o7IUaFcyVUFTA5YL" && AutoDoc.Machine==point.kind &&
                ActorTerrainMotion.SupportedByStaticSurface(hub,Anatomy.Movement(actor),actor.Position) &&
                ActorTerrainMotion.IsClear(hub,Anatomy.Movement(actor),actor.Position) &&
                InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),point.Bounds.center,room:hub).station==point &&
                CampaignCast.Portrait(point.kind)?.sprite!=null,"Положение, изображение и наведение на АвтоДок");
            Check(!Use("hp","broken") && AutoDoc.Stock(actor)==gel,"Лечение сломанным аппаратом");
            if(points==5)
            {
                Check(Give(Row().key,"accept"),"У врача");
                Finish(AutoDocRepair.Offer);
            }
            else Attempt("machine",AutoDocRepair.Offer);
            Check(!Row().allowed && !Give(Row().key,"early"),"Сдача до ремонта");
            actor.progression.skills["repair"]=4;
            Attempt("novice",AutoDocRepair.Novice);
            Attempt("novice-again",AutoDocRepair.Novice);
            actor.progression.skills["repair"]=points;
            if(points<20)
            {
                Attempt("inspect",AutoDocRepair.Inspect);
                Attempt("missing",AutoDocRepair.Missing);
                foreach(var part in parts)
                    InventoryStacks.Add(actor,SharedInventory.Create(CampaignOrders.Definition(part),part.count));
                var laser=actor.inventory.Single(i=>i.definition=="item:tlaser");
                actor.inventoryReservations[laser.id]=1;
                Attempt("reserved",AutoDocRepair.Missing);
                actor.inventoryReservations.Clear();
                Check(parts.All(p=>CampaignOrders.Available(actor,p)==p.count),"Частичное списание");
                Attempt("parts",AutoDocRepair.Repaired);
                Check(parts.All(p=>CampaignOrders.Available(actor,p)==0),"Расход деталей");
            }
            else Attempt("expert",AutoDocRepair.Expert);
            Check(!Use(AutoDocRepair.Service,"again") && Row().allowed,"Повторный ремонт");
            string key=Row().key;
            Check(Give(key,"report") && !Give(key,"duplicate") && AutoDoc.Stock(actor)==gel+5000,"Гель");
            Finish(AutoDocRepair.Report);
            Reload();
            Check(world.campaign.completed.Contains(AutoDocRepair.Id) && world.campaign.reputation==2 &&
                Row()==null && Use("hp","treat") && actor.health>50 && AutoDoc.Stock(actor)<gel+5000,"Доступ к лечению");
        }
    }
}
