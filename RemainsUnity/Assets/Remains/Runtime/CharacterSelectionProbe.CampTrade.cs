using System.Collections;
using System.Linq;
using Remains.Domain;
using Remains.Content;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        const string CampSaw="weapon:ripper:grade:0";
        const string CampLauncher="weapon:glau1:grade:0",CampRound="item:gren40_8",CampMine="weapon:hmine:grade:0";
        const string CampSilenced="weapon:p10s:grade:0",CampMagic="weapon:mbul:grade:0";
        const string CampBullet="weapon:telebul:grade:0",CampVolley="weapon:udar:grade:0";
        const string CampBlades="weapon:blades:grade:0",CampFireball="weapon:fireball:grade:0";
        const string CampMedicine="item:pot1";
        string campSawId,campVaccineId;
        double campWear;

        IEnumerator GuestCampShops()
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            var room=RoomLayout.Load("hub",session.World);
            IEnumerator Visit(string vendor,string item,params string[] topics)
            {
                evidence.stage="camp-"+vendor;
                var seller=room.stations.Single(p=>p.kind==vendor);
                var contact=CampResidents.Load(session.World).Find(seller.id);
                PlacePairPlayer(new Vector2(seller.x,seller.y));
                InteractionTarget Target()=>InteractionSelection.Select(session.World,session.LocalActor,session.Rules,seller.Bounds.center,
                    mechanismPoints:new[]{new MechanismInteractionPoint(contact)},room:room);
                foreach(var topic in topics)
                {
                    yield return Until(()=>!hud.Dialogue.IsOpen && Target().panel==contact);
                    Require(CampDialogue.Next(session.World.campaign,vendor,session.LocalActor)==topic,"Нет темы "+topic);
                    session.RequestPanel(seller.id,0);
                    yield return ReadPairLines(topic,"CampTradeDialogue");
                }
                yield return Until(()=>!hud.Dialogue.IsOpen && Target().station==seller);
                var goods=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,seller);
                int row=goods.FindIndex(q=>q.id==item);
                Require(row>=0 && row<hud.PersonalPageSize && goods[row].allowed,"Отсутствует товар "+item);
                var offer=goods[row];
                if(item is CampSaw or CampLauncher or CampSilenced)
                {
                    int price=item switch{CampSaw=>1200,CampLauncher=>800,_=>360};
                    Require(offer.weaponCondition is >=.60 and <=.85 && offer.caps==System.Math.Ceiling(price*.58*offer.weaponCondition.Value),
                        "Предложение "+vendor+" "+offer.key);
                    if(item==CampSaw)campWear=offer.weaponCondition.Value;
                }
                else if(item==CampMagic)Require(offer is {caps:116,weaponCondition:1},"Цена заклинания "+offer.key);
                else Require(offer.caps==29,"Цена зелья "+offer.key);
                long before=HubTrade.Caps(session.LocalActor);
                int count=InventoryJournal.Count(session.LocalActor,item);
                hud.OpenCrafting(seller);
                yield return Until(()=>hud.InventoryOpen);
                yield return UiPointerProbe.Click(hud.DepositRowRect(row));
                var view=hud.DepositRowRect(row).GetComponentInParent<Remains.Presentation.PersonalInventoryView>();
                var device=view.Device;
                string detail=view.Description.Content.text;
                Require(device.Section.text==seller.Title && device.Headers[1].isActiveAndEnabled && device.Headers[3].isActiveAndEnabled &&
                    device.Headers[2].isActiveAndEnabled==offer.weaponCondition.HasValue && device.Headers[0].isActiveAndEnabled &&
                    device.Headers[0].text==GameLocalization.Original("pip:iv4[0]/n[0]") &&
                    device.Keys[row].text==offer.stock.ToString() && device.Ammo[row].text==offer.caps.ToString() &&
                    device.Condition[row].text==(offer.weaponCondition is double wear?System.Math.Round(wear*100)+"%":"") &&
                    detail.Contains(GameLocalization.Original("pip:iv6[0]/n[0]")+" · "+count) &&
                    detail.Contains(GameLocalization.Ui("trade.stock")+" · "+offer.stock),
                    $"Колонки магазина {vendor}, {row}, {device.Section.text}, {detail}");
                if(item==CampLauncher)
                {
                    float blast=120f*ProgressionCatalog.Original.ActorWeaponMultiplier(session.LocalActor,item);
                    Require(detail.Contains(GameLocalization.Ui("source.PersonalInventoryPanel.e1e4a78334833074",
                        blast,DamageTypes.Name(DamageTypes.Explosion),WeaponCatalog.Get(item).cooldown)),
                        "Урон гранатомёта в магазине "+detail);
                }
                Capture("camp-"+vendor);
                yield return UiPointerProbe.Click(hud.UseItemRect);
                yield return Until(()=>InventoryJournal.Count(session.LocalActor,item)==count+1);
                Require(HubTrade.Caps(session.LocalActor)==before-offer.caps,"Стоимость "+item);
                hud.ToggleInventory();
                Debug.Log($"CampGoods PASS {vendor} {item} {before} -> {HubTrade.Caps(session.LocalActor)}");
            }

            yield return Visit(CampDialogue.Mechanic,CampSaw,"vendor_mech_hi");
            campSawId=session.LocalActor.inventory.Single(i=>i.definition==CampSaw).id;
            yield return Visit(CampDialogue.Demolitions,CampLauncher,"vendor_expl_hi","vendor_expl_new1","vendor_expl_new2");
            var explosives=room.stations.Single(p=>p.kind==CampDialogue.Demolitions);
            foreach(string item in new[]{CampRound,CampMine})
            {
                var quote=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,explosives).Single(q=>q.id==item);
                long before=HubTrade.Caps(session.LocalActor);
                Require(quote is {allowed:true,caps:23,held:0},"Предложение "+quote.key);
                session.RequestCraft(explosives,quote.key);
                yield return Until(()=>InventoryJournal.Count(session.LocalActor,item)==1);
                Require(HubTrade.Caps(session.LocalActor)==before-23,"Оплата "+item);
            }
            Debug.Log("CampDemolitions PASS "+session.LocalActor.inventory.Single(i=>i.definition==CampLauncher).id);
            yield return Visit(CampDialogue.Gunsmith,CampSilenced,"vendor_weap_hi","vendor_weap_new1");
            yield return Visit(CampDialogue.Mage,CampMagic,"vendor_mage_hi");
            var mage=room.stations.Single(p=>p.kind==CampDialogue.Mage);
            foreach(var (item,price) in new[]{(CampBullet,58),(CampVolley,3480),(CampBlades,638),(CampFireball,1160)})
            {
                var quote=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,mage).Single(q=>q.id==item);
                long before=HubTrade.Caps(session.LocalActor);
                Require(quote is {allowed:true,weaponCondition:1,held:0} && quote.caps==price,
                    $"Предложение {quote.key} за {quote.caps}");
                session.RequestCraft(mage,quote.key);
                yield return Until(()=>InventoryJournal.Count(session.LocalActor,item)==1);
                Require(HubTrade.Caps(session.LocalActor)==before-quote.caps,"Оплата "+item);
            }
            string Id(string key)=>session.LocalActor.inventory.Single(i=>i.definition==key).id;
            Debug.Log($"CampArsenalBuyer PASS {Id(CampSilenced)} {Id(CampMagic)} {Id(CampBullet)} {Id(CampVolley)} {Id(CampBlades)} {Id(CampFireball)}");
            yield return Visit(CampDialogue.Doctor,CampMedicine,CampaignPatient.Doctor,"vendor_medic_hi","vendor_medic_new1");
            evidence.stage="camp-vaccine";
            var doctor=room.stations.Single(p=>p.kind==CampDialogue.Doctor);
            var vaccine=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,doctor).Single(q=>q.id==CampaignPatient.Vaccine);
            Require(vaccine is {allowed:true,caps:5000,stock:1},"Нет вакцины после диагноза.");
            long start=HubTrade.Caps(session.LocalActor);
            session.RequestCraft(doctor,vaccine.key);
            yield return Until(()=>session.World.campaign.Done(CampaignPatient.Id,2) &&
                InventoryJournal.Count(session.LocalActor,CampaignPatient.Vaccine)==1);
            campVaccineId=session.LocalActor.inventory.Single(i=>i.definition==CampaignPatient.Vaccine).id;
            Require(HubTrade.Caps(session.LocalActor)==start-5000,"Оплата вакцины.");
            Debug.Log($"CampVaccine PASS {campVaccineId} {start} -> {HubTrade.Caps(session.LocalActor)}");
        }

        IEnumerator HostCampShops()
        {
            evidence.stage="camp-host-vaccine";
            var session=runtime.Session;
            var room=RoomLayout.Load("hub",session.World);
            var doctor=room.stations.Single(p=>p.kind==CampDialogue.Doctor);
            PlacePairPlayer(new Vector2(doctor.x,doctor.y));
            var goods=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,doctor);
            var old=goods.Single(q=>q.id==CampaignPatient.Vaccine);
            Require(old is {allowed:true,caps:5000,stock:1},"Хост не получил исходное предложение врача.");
            yield return Until(()=>session.World.campaign.Done(CampaignPatient.Id,2));
            long start=HubTrade.Caps(session.LocalActor);
            // Send a stale quote followed by a valid one at the same counter on the reliable channel.
            session.RequestCraft(doctor,old.key);
            var medicine=goods.Single(q=>q.id==CampMedicine);
            int held=InventoryJournal.Count(session.LocalActor,CampMedicine);
            session.RequestCraft(doctor,medicine.key);
            yield return Until(()=>InventoryJournal.Count(session.LocalActor,CampMedicine)==held+1);
            Require(medicine.caps==50 && HubTrade.Caps(session.LocalActor)==start-50 &&
                InventoryJournal.Count(session.LocalActor,CampaignPatient.Vaccine)==0,"Повторная покупка вакцины хостом.");
            evidence.stage="camp-host-saw";
            var mechanic=room.stations.Single(p=>p.kind==CampDialogue.Mechanic);
            PlacePairPlayer(new Vector2(mechanic.x,mechanic.y));
            var saw=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,mechanic).Single(q=>q.id==CampSaw);
            Require(saw.weaponCondition is >=.60 and <=.85 && saw.caps==System.Math.Ceiling(1200*saw.weaponCondition.Value),
                "Предложение Винри хосту "+saw.key);
            session.RequestCraft(mechanic,saw.key);
            yield return Until(()=>InventoryJournal.Count(session.LocalActor,CampSaw)==1);
            Require(HubTrade.Caps(session.LocalActor)==start-50-saw.caps,"Оплата второго экземпляра оружия.");
            CheckCampShops(session.ServerWorld);
            Debug.Log($"CampHostGoods PASS {start} -> {HubTrade.Caps(session.LocalActor)}");
        }

        void CheckCampShops(WorldState world)
        {
            var buyer=CellarBuyer(world);
            var players=world.actors.Where(a=>a.player).ToArray();
            foreach(var (shop,item) in new[]{(CampDialogue.Gunsmith,CampSilenced),(CampDialogue.Mage,CampMagic),
                (CampDialogue.Mage,CampBullet),(CampDialogue.Mage,CampVolley),
                (CampDialogue.Mage,CampBlades),(CampDialogue.Mage,CampFireball)})
                Require(InventoryJournal.Count(buyer,item)==1 && buyer.progression.trade.bought[shop+"/"+item].count==1 &&
                    players.Single(a=>a!=buyer).inventory.All(i=>i.definition!=item),"Покупка "+shop+" "+item);
            foreach(string id in new[]{CampLauncher,CampRound,CampMine})
                Require(InventoryJournal.Count(buyer,id)==1 &&
                    buyer.progression.trade.bought[CampDialogue.Demolitions+"/"+id].count==1 &&
                    players.Single(a=>a!=buyer).inventory.All(i=>i.definition!=id),"Покупка подрывника "+id);
            var weapons=players.Select(a=>a.inventory.Single(i=>i.definition==CampSaw)).ToArray();
            var vaccine=players.SelectMany(a=>a.inventory).Single(i=>i.definition==CampaignPatient.Vaccine);
            Require(players.Length==2 && vaccine.count==1 && buyer.inventory.Contains(vaccine) &&
                world.campaign.Done(CampaignPatient.Id,2) && !CampaignPatient.ForSale(world.campaign) &&
                world.campaign.conversations.Contains(CampaignPatient.Doctor) &&
                players.All(a=>a.progression.trade.bought[CampDialogue.Mechanic+"/"+CampSaw].count==1 &&
                    a.progression.trade.bought[CampDialogue.Doctor+"/"+CampMedicine].count==1) &&
                weapons.Select(i=>i.id).Distinct().Count()==2 &&
                weapons.All(i=>i.count==1 && i.weaponState?.conditionFraction is >=.6 and <=.85 &&
                    i.weaponState.conditionFraction==weapons[0].weaponState.conditionFraction),"Утеря покупки у врача или механика.");
            if(campSawId!=null)
                Require(buyer.inventory.Single(i=>i.definition==CampSaw).id==campSawId &&
                    vaccine.id==campVaccineId && weapons[0].weaponState.conditionFraction==campWear,
                    "После передачи изменились экземпляры или прочность.");
        }
    }
}
