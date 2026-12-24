using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool CellarPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".cellar-pair");
        string cellarDoor,cellarKey,cellarSpeaker;
        const string CellarStage="canter:stage:1";

        static ActorState CellarBuyer(WorldState world)=>world.actors.Single(a=>a.player && a.character=="pony-guest");

        IEnumerator HostCellarPair()
        {
            deadline=Time.unscaledTime+165;
            evidence.stage="cellar-host";
            var session=runtime.Session;
            var world=session.ServerWorld;
            var buyer=CellarBuyer(world);
            Require(world.seed==104 && buyer.progression.SkillPointsIn("barter")==0,"Нужна новая кампания seed 104.");
            // Skip earlier chapters. Provide money, experience and a rifle for the entrance loudspeaker.
            world.campaign.objectives.Add("storyCanter",new(){1,2});
            world.campaign.conversations.AddRange(new[]{ZebraEncounter.Dialogue,"dialCanter1","dialCanter3"});
            FactoryPreparation.CreateRegion(world,"canter");
            GiveChiefLoadout(buyer);
            // Skip the Ranger introduction and collection, but speak to the armourer and turn in the parts normally.
            world.campaign.objectives.Add("storyRanger",new(){1});
            // Start after diagnosis. CampaignPatientChecks covers the visit and the injection.
            world.campaign.objectives.Add(CampaignPatient.Id,new(){1});
            world.campaign.conversations.AddRange(new[]{CampaignPatient.Intro,CampaignPatient.Diagnosis});
            InventoryStacks.Add(buyer,SharedInventory.Create(PowerArmorLoot.Part,20));
            int experience=(int)CharacterProgression.ExperienceForNextLevel(21);
            buyer.progression.AwardExperience(experience);
            var host=world.Find(session.LocalActor.id);
            host.progression.AwardExperience(experience);
            InventoryStacks.Add(host,SharedInventory.Create("item:money",22500));
            host.revision++;
            WorldChanges.Mark(world,host);
            InventoryStacks.Add(buyer,SharedInventory.Create("item:money",27500));
            // The cache probe covers the seven safes. Here we exercise the shared order and payout.
            for(int i=1;i<=7;i++)InventoryStacks.Add(buyer,SharedInventory.Create("item:alc"+i,1));
            buyer.revision++;
            WorldChanges.Mark(world,buyer);
            session.CommitWorld();
            evidence.stage="cellar-suit-order";
            yield return Until(()=>world.campaign.completed.Contains(PowerArmorOrder.Id));
            Require(InventoryJournal.Count(CellarBuyer(world),PowerArmorLoot.Part)==0 && !world.campaign.powerArmorSale,
                "Детали остались или броня появилась до поставки.");
            // Skip the intervening expedition. CampaignArmorChecks covers the natural supply trigger.
            CampaignSupply.Refill(world.campaign);
            session.CommitWorld();
            yield return Until(()=>session.World.campaign.powerArmorSale && !runtime.Hud.Dialogue.IsOpen);
            var shop=RoomLayout.Load("hub",session.World).stations.Single(p=>p.kind==CampDialogue.Armourer);
            PlacePairPlayer(new Vector2(shop.x,shop.y));
            yield return BuyPowerSuit(shop,16000,"SuitHost");
            yield return HostCampShops();
            evidence.stage="cellar-host";
            yield return Until(()=>world.doors.Any(d=>d.campaignKey==CampaignKeys.Cellar && !d.switchLocked && !d.open && d.revision>=2));
            Require(InventoryJournal.Count(CellarBuyer(world),CampaignKeys.CellarItem)==1 &&
                InventoryJournal.Count(world.Find(session.LocalActor.id),CampaignKeys.CellarItem)==0,"Неверный владелец ключа.");
            Require(world.campaign.conversations.Contains(Transmitter.Intro) &&
                world.actors.Single(a=>a.level==Transmitter.IntroLevel && a.id.EndsWith(":canterTransm1",System.StringComparison.Ordinal))
                    is {down:true,health:<=0},"Хозяин не получил исход встречи с передатчиком.");
            CheckBarPurchase(world);
            CheckPowerSuits(world);
            CheckMovedShelf(world,"хост");
            CellarSlimes(world);
            CheckCellarWires(world);
            CheckCanterRangers(world);
            Debug.Log("CellarHost PASS "+world.worldId);
        }

        IEnumerator GuestCellarPair()
        {
            deadline=Time.unscaledTime+150;
            var session=runtime.Session;
            evidence.stage="cellar-skill";
            yield return Until(()=>WorldFactories.Find(session.World,"canter")!=null &&
                session.LocalActor.progression.skillPoints>=14 && HubTrade.Caps(session.LocalActor)>=20000);
            session.RequestSkillAllocation(new[]{new SkillAllocation{id="barter",amount=14,expected=0}});
            yield return Until(()=>session.LocalActor.progression.SkillPointsIn("barter")==14);

            IEnumerator Visit(TravelPoint point,string region=null)
            {
                string destination=region??point.destination;
                evidence.stage="cellar-"+destination;
                PlacePairPlayer(point.kind==TravelPointKind.Exit?point.Bounds.center:point.Arrival);
                Require(point.Rejection(session.LocalActor)==null,"Недоступен переход "+point.id);
                if(point.holdSeconds>0)yield return new WaitForSecondsRealtime((float)point.holdSeconds);
                if(region!=null)session.Travel.RequestRegion(point.id,region);
                else session.Travel.RequestVia(point.id,point.holdSeconds);
                yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
                Require(session.LocalActor?.level==destination,$"Отклонён переход {point.id} в {destination}, сейчас {session.LocalActor?.level}");
                Debug.Log($"CellarPair переход {point.id} в {destination}");
            }

            yield return Visit(session.Travel.Find(CampRooms.Upper,"hub"));
            evidence.stage="cellar-talk";
            var shop=RoomLayout.Load(CampRooms.Bar,session.World).stations.Single(s=>s.kind==CampRooms.Maps);
            var room=FactoryContentSources.Require(session.World,CampRooms.Bar).GetComponent<FactoryLevelRoot>();
            PlacePairPlayer(Approach(room,room.Objects.Single(p=>p.Id==shop.id),session.LocalActor));
            var panel=FactoryContentSources.Security(session.World,CampRooms.Bar).Panel(shop.id);
            double hold=panel.HoldSeconds(session.LocalActor);
            if(hold>0)yield return new WaitForSecondsRealtime((float)hold);
            session.RequestPanel(shop.id,hold);
            yield return ReadPairLines("vendor_maps_key","CellarDialogue");
            evidence.stage="cellar-buy";
            var caps=HubTrade.Caps(session.LocalActor);
            var offer=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,shop).Single();
            Require(offer is {id:CampaignKeys.CellarItem,caps:11600,stock:1,allowed:true},"Ошибка предложения ключа.");
            session.RequestCraft(shop,offer.key);
            yield return Until(()=>InventoryJournal.Count(session.LocalActor,CampaignKeys.CellarItem)==1);
            Require(HubTrade.Caps(session.LocalActor)==caps-offer.caps &&
                !HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,shop).Any(),"Цена или остаток ключа.");
            cellarKey=session.LocalActor.inventory.Single(i=>i.definition==CampaignKeys.CellarItem).id;
            Debug.Log($"CellarPurchase PASS {cellarKey} {caps} -> {HubTrade.Caps(session.LocalActor)}");
            yield return VisitBarShops(room);
            yield return Visit(session.Travel.Find(CampRooms.Lower+":return",CampRooms.Bar));
            yield return VisitArmourer();
            yield return GuestCampShops();
            yield return Visit(session.Travel.Points("hub").Single(p=>p.kind==TravelPointKind.Map),"canter");
            yield return ShootEntranceSpeaker();
            yield return MoveTransmitterShelf();
            yield return Visit(session.Travel.Points("canter").Single(p=>WorldFactories.IsExitRoom(p.destination)));
            var passage=session.Travel.Points(session.LocalActor.level).Single(p=>p.destination==CellarStage);
            Require(!passage.Available(session.World),"Можно обойти разговор у выхода из Кантерлота.");
            var exit=FactoryContentSources.Require(session.World,session.LocalActor.level).GetComponent<FactoryLevelRoot>();
            var meeting=exit.Objects.Single(p=>p.Source.Params.TryGetValue("scr",out var script) && script=="canterRangers");
            evidence.stage="cellar-rangers";
            PlacePairPlayer(Approach(exit,meeting,session.LocalActor));
            yield return Until(()=>runtime.Hud.Dialogue.Current=="dialCanter5" && runtime.Hud.Dialogue.Continue.interactable);
            Capture("canter-rangers");
            yield return ReadPairLines("dialCanter5","CellarRangers");
            CheckCanterRangers(session.World);
            Require(passage.Available(session.World),"После разговора не открылся путь в Кантерлот.");
            var post=exit.Objects.Where(o=>o.Source.Type=="remains:obj:ranger").OrderBy(o=>o.Position.x).First();
            var observer=post.Position-Vector2.right*1.6f;
            Require(ActorTerrainMotion.IsClear(exit.Prepared.Physics,Anatomy.Movement(session.LocalActor),observer),
                "Место перед рейнджерами занято.");
            PlacePairPlayer(observer);
            yield return new WaitForSecondsRealtime(.65f);
            Capture("canter-post");
            yield return null;
            yield return Visit(passage);
            yield return Visit(session.Travel.Points(CellarStage).Single(p=>p.trialId=="podval"));
            yield return CheckPinkSlimes();
            yield return TriggerCellarWire();
            var gate=session.World.doors.Single(d=>d.campaignKey==CampaignKeys.Cellar && d.level==session.LocalActor.level);
            cellarDoor=gate.id;
            Require(gate.switchLocked && !gate.open,"Подвал уже отперт.");
            yield return MoveCellarDoor(true);
            yield return MoveCellarDoor(false);
            Debug.Log("CellarGuest PASS "+cellarDoor);
        }

        IEnumerator VisitArmourer()
        {
            evidence.stage="camp-armourer";
            var session=runtime.Session;
            var hud=runtime.Hud;
            var room=RoomLayout.Load("hub",session.World);
            var shop=room.stations.Single(p=>p.kind==CampDialogue.Armourer);
            var panel=CampResidents.Load(session.World).Find(shop.id);
            PlacePairPlayer(new Vector2(shop.x,shop.y));
            InteractionTarget Target()=>InteractionSelection.Select(session.World,session.LocalActor,session.Rules,shop.Bounds.center,
                mechanismPoints:new[]{new MechanismInteractionPoint(panel)},room:room);
            foreach(string topic in new[]{PowerArmorOrder.Offer,"vendor_armor_hi","vendor_armor_new1","vendor_armor_chitin","vendor_armor_new2"})
            {
                yield return Until(()=>!hud.Dialogue.IsOpen && Target().panel==panel);
                Require(CampDialogue.Next(session.World.campaign,shop.kind,session.LocalActor)==topic,"Нет темы "+topic);
                session.RequestPanel(shop.id,0);
                yield return ReadPairLines(topic,topic==PowerArmorOrder.Offer?"SuitOffer":"ArmourerDialogue");
            }
            yield return Until(()=>!hud.Dialogue.IsOpen && Target().station==shop);
            var goods=HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,shop);
            int row=goods.FindIndex(q=>q.id=="armor.metal");
            Require(row>=0 && row<hud.PersonalPageSize && goods[row] is {allowed:true,caps:1740},"Цена металлической брони.");
            long before=HubTrade.Caps(session.LocalActor);
            hud.OpenCrafting(shop);
            yield return Until(()=>hud.InventoryOpen);
            yield return UiPointerProbe.Click(hud.DepositRowRect(row));
            Capture("camp-armourer");
            yield return UiPointerProbe.Click(hud.UseItemRect);
            yield return Until(()=>HubTrade.Caps(session.LocalActor)==before-1740);
            hud.ToggleInventory();
            CheckBarPurchase(session.World);
            Debug.Log($"ArmourerPurchase PASS {before} -> {HubTrade.Caps(session.LocalActor)}");
            evidence.stage="camp-armourer-parts";
            var order=HubTrade.Offers(session.LocalActor,TradePage.Orders,session.World,shop).Single(q=>q.id==PowerArmorLoot.Part);
            Require(order is {allowed:true,required:20},"Не удалось сдать детали броннику.");
            session.RequestCraft(shop,order.key);
            yield return ReadPairLines(PowerArmorOrder.Report,"SuitReport");
            yield return Until(()=>!hud.Dialogue.IsOpen && session.World.campaign.powerArmorSale);
            yield return BuyPowerSuit(shop,9280,"SuitGuest");
        }

        IEnumerator BuyPowerSuit(CraftingStation shop,int cost,string tag)
        {
            evidence.stage=tag;
            var session=runtime.Session;
            HubTrade.Quote Offer()=>HubTrade.Offers(session.LocalActor,TradePage.Buy,session.World,shop)
                .SingleOrDefault(q=>q.id==PowerArmorOrder.Armor);
            var offer=Offer();
            Require(offer is {allowed:true,stock:1,armorDurability:25000} && offer.caps==cost,
                $"{tag} цена {offer?.caps}, ожидалось {cost}, уровень {session.LocalActor.progression.Level}.");
            long before=HubTrade.Caps(session.LocalActor);
            session.RequestCraft(shop,offer.key);
            yield return Until(()=>InventoryJournal.Count(session.LocalActor,PowerArmorOrder.Armor)==1);
            Require(HubTrade.Caps(session.LocalActor)==before-cost && Offer()==null,"Неверная цена или повторная продажа "+tag);
            Debug.Log($"{tag} PASS {before} -> {HubTrade.Caps(session.LocalActor)}");
        }

        static void CheckPowerSuits(WorldState world)
        {
            var players=world.actors.Where(a=>a.player).ToArray();
            Require(players.Length==2 && world.campaign.powerArmorSale && world.campaign.completed.Count(id=>id==PowerArmorOrder.Id)==1 &&
                world.campaign.conversations.Contains(PowerArmorOrder.Report) &&
                players.All(a=>a.inventory.Single(i=>i.definition==PowerArmorOrder.Armor) is {count:1,armorDurability:25000} &&
                    a.progression.trade.bought[CampDialogue.Armourer+"/"+PowerArmorOrder.Armor].count==1 &&
                    InventoryJournal.Count(a,PowerArmorLoot.Part)==0),"Потеря или повтор покупки комплекта силовой брони.");
        }

        IEnumerator VisitBarShops(FactoryLevelRoot root)
        {
            var session=runtime.Session;
            var hud=runtime.Hud;
            var room=RoomLayout.Load(CampRooms.Bar,session.World);
            var security=FactoryContentSources.Security(session.World,CampRooms.Bar);
            ActorState Buyer()=>session.LocalActor;
            IEnumerator Buy(string vendor,string item,string frame)
            {
                evidence.stage=frame;
                var seller=room.stations.Single(p=>p.kind==vendor);
                var contact=security.Panel(seller.id);
                PlacePairPlayer(Approach(root,root.Objects.Single(p=>p.Id==seller.id),Buyer()));
                yield return Until(()=>seller.Accessible(Buyer(),room));
                InteractionTarget Target()=>InteractionSelection.Select(session.World,Buyer(),session.Rules,seller.Bounds.center,
                    mechanismPoints:new[]{new MechanismInteractionPoint(contact)},room:room);
                if(vendor==CampRooms.Cook)
                {
                    Require(Target().panel==contact,"Пропущено знакомство с поваром.");
                    double hold=contact.HoldSeconds(Buyer());
                    if(hold>0)yield return new WaitForSecondsRealtime((float)hold);
                    session.RequestPanel(seller.id,hold);
                    yield return ReadPairLines("vendor_cook_hi","KitchenIntro");
                }
                yield return Until(()=>!hud.Dialogue.IsOpen && Target().station==seller);
                var goods=HubTrade.Offers(Buyer(),TradePage.Buy,session.World,seller);
                int row=goods.FindIndex(q=>q.id==item);
                Require(row>=0 && row<hud.PersonalPageSize && goods[row].allowed,"Нет товара "+item);
                var offer=goods[row];
                long before=HubTrade.Caps(Buyer());
                int held=InventoryJournal.Count(Buyer(),item);
                hud.OpenCrafting(seller);
                yield return Until(()=>hud.InventoryOpen);
                yield return UiPointerProbe.Click(hud.DepositRowRect(row));
                Capture(frame);
                yield return UiPointerProbe.Click(hud.UseItemRect);
                yield return Until(()=>InventoryJournal.Count(Buyer(),item)==held+1);
                Require(HubTrade.Caps(Buyer())==before-offer.caps &&
                    HubTrade.Offers(Buyer(),TradePage.Buy,session.World,seller).Single(q=>q.id==item).stock==offer.stock-1,
                    "Изменились стоимость или запас "+item);
                hud.ToggleInventory();
            }
            yield return Buy(CampRooms.Cook,"item:bread","bar-kitchen");
            yield return Buy(CampRooms.Bartender,"item:spirt","bar-drinks");
            evidence.stage="bar-bottles";
            var bar=room.stations.Single(p=>p.kind==CampRooms.Bartender);
            IEnumerator Order()
            {
                hud.OpenCrafting(bar);
                yield return Until(()=>hud.InventoryOpen);
                yield return UiPointerProbe.Click(hud.PersonalCategoryRect(Remains.Presentation.InventoryCategory.Other));
                yield return UiPointerProbe.Click(hud.UseItemRect);
                if(hud.InventoryOpen)hud.ToggleInventory();
            }
            long start=HubTrade.Caps(Buyer());
            yield return Order();
            yield return ReadPairLines(CampaignOrders.DrinksOffer,"BarOrderIntro");
            yield return Until(()=>!hud.Dialogue.IsOpen);
            yield return Order();
            yield return Until(()=>session.World.campaign.completed.Contains("collectAlc") && HubTrade.Caps(Buyer())==start+7250);
            CheckBarPurchase(session.World,false);
            Debug.Log($"BarPurchase PASS {start} -> {HubTrade.Caps(Buyer())}");
        }

        static void CheckBarPurchase(WorldState world,bool afterArmourer=true)
        {
            var actor=CellarBuyer(world);
            if(afterArmourer)Require(actor.inventory.Single(i=>i.definition=="armor.metal").armorDurability==5000 &&
                actor.progression.trade.bought[CampDialogue.Armourer+"/armor.metal"].count==1 &&
                world.campaign.conversations.Contains("vendor_armor_new2"),"Потеря покупки или беседы у бронника.");
            Require(world.campaign.completed.Count(id=>id=="collectAlc")==1 &&
                Enumerable.Range(1,7).All(i=>InventoryJournal.Count(actor,"item:alc"+i)==0) &&
                actor.inventory.Single(i=>i.definition=="armor.socks").armorDurability==5000 &&
                InventoryJournal.Count(actor,"item:bread")==1 && InventoryJournal.Count(actor,"item:spirt")==1 &&
                actor.progression.trade.bought[CampRooms.Cook+"/item:bread"].count==1 &&
                actor.progression.trade.bought[CampRooms.Bartender+"/item:spirt"].count==1,
                "Неверные покупки в баре или награда за семь бутылок.");
        }

        IEnumerator CastCampSpell(string spell,int count,int cost,int exertion)
        {
            evidence.stage="canter-"+spell;
            var session=runtime.Session;
            var item=session.LocalActor.inventory.Single(i=>i.definition==spell);
            runtime.Hud.EquipWeaponItem(item.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==item.id);
            var paid=session.LocalActor.telekineticThrowManaSpent;
            float strength=ManaHealth.Current(session.LocalActor.progression);
            var shots=new Dictionary<string,AttackEvent>();
            var blasts=new List<string>();
            var effect=WeaponCatalog.Get(spell).impactBlast;
            string rejection=null;
            void Reject(string id)=>rejection=id;
            void Shot(AttackEvent attack)
            {
                if(attack.attacker!=session.LocalActor.id)return;
                if(attack.weapon==spell)shots.TryAdd(attack.id,attack);
                if(!string.IsNullOrEmpty(effect) && attack.weapon==effect)blasts.Add(attack.id);
            }
            var saved=runtime.CommandSource;
            session.AttackReceived+=Shot;
            session.Projectiles.Rejected+=Reject;
            try
            {
                // Run normal recovery between casts. Aim away from the speaker needed for the rifle check.
                float side=session.LocalActor.x<session.World.Find(cellarSpeaker).x?-1:1;
                runtime.CommandSource=()=>new PlayerCommand {hasAim=true,aim=session.LocalActor.Position+new Vector2(side*4,8),
                    fire=session.LocalActor.mana>=cost && shots.Count==0 && !session.HasPendingWeaponShots(item.id)};
                yield return Until(()=>rejection!=null || shots.Count>=count && session.LocalActor.telekineticThrowManaSpent>paid);
                Require(rejection==null,$"Хост отклонил {spell}, выстрел {rejection}, мана гостя {session.LocalActor.mana:R}.");
                var first=shots.Values.Single(a=>string.IsNullOrEmpty(a.volley));
                var debit=session.LocalActor.telekineticThrowManaSpent-paid;
                float spent=strength-ManaHealth.Current(session.LocalActor.progression);
                Require(shots.Count==count && shots.Values.All(a=>a==first || a.volley==first.id) &&
                    debit==cost && Mathf.Abs(spent-exertion)<.01f,
                    $"Залп {spell}, снарядов {shots.Count}, расход {debit} и {spent}.");
                if(spell==CampBlades)
                {
                    var angles=shots.Values.Select(a=>Vector2.SignedAngle(first.End-first.Origin,a.End-a.Origin)).OrderBy(v=>v).ToArray();
                    Require(shots.Values.All(a=>Mathf.Abs(a.speed-42)<.01f) &&
                        angles.Select((angle,i)=>Mathf.Abs(angle-3*i)<.01f).All(ok=>ok),
                        "Скорость или угол лезвий "+string.Join(",",angles));
                }
                if(!string.IsNullOrEmpty(effect))
                {
                    yield return Until(()=>blasts.Count>0);
                    Require(blasts.Count==1 && blasts[0]=="impact:"+first.id,"Лишний или чужой взрыв "+spell);
                    Debug.Log($"CellarFireball PASS {effect} {first.id}");
                }
                Debug.Log($"CellarSpell PASS {spell} {shots.Count} {debit} {spent}");
            }
            finally
            {
                runtime.CommandSource=saved;
                session.AttackReceived-=Shot;
                session.Projectiles.Rejected-=Reject;
            }
        }

        IEnumerator ShootEntranceSpeaker()
        {
            evidence.stage="canter-speaker";
            var session=runtime.Session;
            var root=FactoryContentSources.Require(session.World,Transmitter.IntroLevel).GetComponent<FactoryLevelRoot>();
            var mine=session.World.Find(Transmitter.IntroLevel+":0,0:M1ezF3uWZaPEkKwe");
            Require(mine is {actorType:"pinkslime",down:false} && ConcealedSlime.Stationary(mine),
                "На входе в Кантерлот нет розовой слизи-мины.");
            var trigger=root.Objects.Single(p=>p.Source.Id==Transmitter.IntroZone);
            cellarSpeaker=root.Objects.Single(p=>p.Source.Id=="canterTransm1").Id;
            PlacePairPlayer(Approach(root,trigger,session.LocalActor));
            var panel=runtime.Hud.Dialogue;
            for(int page=0;page<3;page++)
            {
                yield return Until(()=>panel.Current==Transmitter.Intro && panel.PageIndex==page && panel.Continue.interactable);
                var focus=CampaignMeeting.Focus(session.World.campaign,session.LocalActor,panel.Current,page);
                Require(page==1?focus==session.World.Find(cellarSpeaker).Position:!focus.HasValue,"Камера у рупора "+page);
                if(page==1)
                {
                    var screen=new Rect(0,0,1,1);
                    var camera=runtime.WorldCamera;
                    yield return Until(()=>screen.Contains(camera.WorldToViewportPoint(focus.Value)) &&
                        screen.Contains(camera.WorldToViewportPoint(session.LocalActor.Position+Vector2.up)));
                }
                yield return UiPointerProbe.Click(Rect(panel.Continue));
            }
            yield return Until(()=>session.World.campaign.conversations.Contains(Transmitter.Intro) &&
                session.World.Find(cellarSpeaker)?.owner==session.LocalOwner);
            evidence.stage="canter-wave";
            var effects=runtime.TransmitterVisuals;
            int waves=0,breaks=0,fragments=0;
            float peak=0;
            void Wave(string id,SpriteRenderer renderer)
            {
                if(id!=cellarSpeaker)return;
                float alpha=renderer.color.a;
                var origin=Transmitter.Origin(session.World.Find(id));
                Require(renderer.enabled && !renderer.forceRenderingOff && renderer.sprite.name=="1" &&
                    Vector2.Distance(renderer.transform.position,origin)<.001f && alpha>0 && alpha<=1,
                    $"Рупор {id}, неверная волна {renderer.transform.position}, яркость {alpha}.");
                waves++;peak=Mathf.Max(peak,alpha);
            }
            void Broken(string id,int count)
            {
                if(id==cellarSpeaker){breaks++;fragments+=count;}
            }
            effects.Emitted+=Wave;
            try
            {
                yield return Until(()=>waves>=2);
                if(File.Exists(runtime.Options.Report+".speaker-mix"))yield return MeasureSpeaker();
            }
            finally {effects.Emitted-=Wave;}
            yield return CastCampSpell(CampBullet,1,15,4);
            yield return CastCampSpell(CampVolley,5,40,40);
            yield return CastCampSpell(CampBlades,5,33,20);
            yield return CastCampSpell(CampFireball,1,50,40);
            evidence.stage="canter-fire";
            var rifle=session.LocalActor.inventory.Single(i=>i.definition==OriginalWeaponIds.Runtime("autor",0));
            runtime.Hud.EquipWeaponItem(rifle.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==rifle.id);
            var saved=runtime.CommandSource;
            var shots=new System.Collections.Generic.HashSet<string>();
            bool killed=false;
            void Shot(AttackEvent shot)
            {
                if(shot.attacker==session.LocalActor.id && shot.weapon==rifle.definition)shots.Add(shot.id);
            }
            void Hit(DamageResult result)
            {
                if(result.actor==cellarSpeaker && shots.Contains(result.attack) && result.confirmedNpcDeath)killed=true;
            }
            session.AttackReceived+=Shot;
            runtime.Combat.DamageApplied+=Hit;
            effects.Broken+=Broken;
            try
            {
                runtime.CommandSource=()=>
                {
                    if(session.World.Find(cellarSpeaker) is not {down:false} device || runtime.Combat.Reload.Active)return default;
                    var magazine=WeaponAmmunition.Magazine(session.LocalActor,rifle.definition);
                    bool reload=magazine.rounds==0 || magazine.jammed;
                    bool steady=session.LocalActor.weaponRecoil==null || Mathf.Abs(session.LocalActor.weaponRecoil.angleDegrees)<1;
                    return new PlayerCommand {hasAim=true,aim=CampaignGunneryProbe.Aim(device),fire=!reload && steady,reload=reload};
                };
                yield return Until(()=>session.World.Find(cellarSpeaker).down || shots.Count>=48);
                Require(killed && ActorPresence.Hidden(session.World.Find(cellarSpeaker)),
                    $"Рупор {cellarSpeaker} не разрушен. Выстрелов {shots.Count}, позиция {session.LocalActor.Position}, цель {session.World.Find(cellarSpeaker).Position}.");
            }
            finally
            {
                effects.Broken-=Broken;
                runtime.CommandSource=saved;
                session.AttackReceived-=Shot;
                runtime.Combat.DamageApplied-=Hit;
            }
            Require(breaks==1 && fragments is >0 and <=4,$"Рупор {cellarSpeaker}, разрушений {breaks}, частиц {fragments}.");
            Debug.Log($"CellarSpeaker PASS {cellarSpeaker} shots={shots.Count} waves={waves} alpha={peak} fragments={fragments}");
        }

        // Opt-in offline probe. Only the guest in an isolated pair renders the actual game bus.
        IEnumerator MeasureSpeaker()
        {
            var source=runtime.Audio.TransmitterSource;
            Require(Application.isBatchMode && source.clip==Presentation.GameplayAudio.TransmitterClip() &&
                source.loop && source.volume>0 && source.mute,"Нет рабочего контура звука передатчика.");
            int rate=Time.captureFramerate;
            Require(AudioRenderer.Start(),"Не удалось запустить захват звука.");
            float mix=0,signal=0;
            var channel=new float[1024];
            try
            {
                Time.captureFramerate=30;
                runtime.Audio.SetOfflineCapture(true);
                const int channels=2;
                Require(AudioSettings.speakerMode==AudioSpeakerMode.Stereo,"Для проверки нужна стереоконфигурация Unity.");
                for(int frame=0;frame<15;frame++)
                {
                    yield return null;
                    int count=AudioRenderer.GetSampleCountForCaptureFrame()*channels;
                    if(count<=0)continue;
                    using var buffer=new Unity.Collections.NativeArray<float>(count,Unity.Collections.Allocator.Temp);
                    Require(AudioRenderer.Render(buffer),"Ошибка захвата звука передатчика.");
                    for(int i=0;i<count;i++)mix=Mathf.Max(mix,Mathf.Abs(buffer[i]));
                    source.GetOutputData(channel,0);
                    foreach(float sample in channel)signal=Mathf.Max(signal,Mathf.Abs(sample));
                }
            }
            finally
            {
                runtime.Audio.SetOfflineCapture(false);
                AudioRenderer.Stop();
                Time.captureFramerate=rate;
            }
            Require(signal>0 && mix>0,$"Нет сигнала, источник {signal}, микшер {mix}.");
            Debug.Log($"SpeakerMix PASS {cellarSpeaker} source={signal} mix={mix} volume={source.volume}");
        }

        static ActorState[] CellarSlimes(WorldState world,bool hanging=true)
        {
            string level=CellarBuyer(world).level;
            var slimes=world.actors.Where(a=>a.level==level && a.actorType=="pinkslime").OrderBy(a=>a.x).ToArray();
            var ids=new[]{"XtWvxxjxDcHsIhOG","ZaLqmpYxEb1KQ2zY","gex4SQ1uXJdiUPoR"};
            Require(slimes.Length==3 && ids.All(id=>slimes.Any(a=>a.id==level+":0,0:"+id)) &&
                slimes.All(a=>a.health>0 && !a.down && (!hanging || a.creature is {mode:"hang",inverted:true})),
                $"Подвал {level}, ожидались три розовые слизи. "+string.Join(", ",slimes.Select(a=>$"{a.id} {a.Position} {a.creature?.mode}")));
            return slimes;
        }

        IEnumerator CheckPinkSlimes()
        {
            evidence.stage="cellar-pink";
            var session=runtime.Session;
            string level=session.LocalActor.level;
            var room=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
            var slimes=CellarSlimes(session.World,false);
            foreach(var slime in slimes)
                Require(Vector2.Distance(room.Objects.Single(p=>p.Id==slime.id).Position,slime.Position)<.001f,
                    $"Слизь {slime.id} сместилась из исходной точки в {slime.Position}.");
            var shots=new HashSet<string>();
            var sources=new HashSet<string>();
            var saved=runtime.CommandSource;
            float damage=0,healed=0;
            void Shot(AttackEvent attack)
            {
                if(attack.level!=level || attack.weapon!=CreatureSpells.PinkDrop || !slimes.Any(a=>a.id==attack.attacker))return;
                shots.Add(attack.id);
                sources.Add(attack.attacker);
            }
            void Hit(DamageResult result)
            {
                if(result.actor!=session.LocalActor.id)return;
                if(shots.Contains(result.attack))damage+=result.amount;
                healed+=RestoreTestHealth(session.LocalActor);
            }
            session.AttackReceived+=Shot;
            runtime.Combat.DamageApplied+=Hit;
            try
            {
                // Isolate this encounter from the approach through the rest of the trial.
                // A live command source enables the same NPC simulation as normal play in campaign probes.
                runtime.CommandSource=()=>default;
                healed+=RestoreTestHealth(session.LocalActor);
                PlacePairPlayer(new Vector2(slimes[1].x,.8f));
                yield return new WaitForSecondsRealtime(1);
                Capture("cellar-pink");
                float start=Time.unscaledTime;
                yield return Until(()=>sources.Count==3 && damage>0 || session.LocalActor.down || Time.unscaledTime>start+9);
                var current=CellarSlimes(session.World);
                Require(sources.Count==3 && damage>0 && !session.LocalActor.down,
                    $"Капли в {level}, атаковали {sources.Count}, капель {shots.Count}, урон {damage}, игрок {session.LocalActor.Position}, "+
                    string.Join(", ",current.Select(a=>$"{a.id} {a.Position} {a.creature.timer}")));
                Debug.Log($"CellarSlime PASS sources={sources.Count} drops={shots.Count} damage={damage} healed={healed}");
            }
            finally
            {
                session.AttackReceived-=Shot;
                runtime.Combat.DamageApplied-=Hit;
                runtime.CommandSource=saved;
            }
        }

        static void CheckCanterRangers(WorldState world)
        {
            Require(world.campaign.resupplied?.Contains("canter")!=true,"Поставка за пропущенную зачистку Кантерлота.");
            var squad=world.actors.Where(a=>WorldFactories.IsExitRoom(a.level) && WorldFactories.ParentLevel(a.level)=="canter" && !a.player).ToArray();
            var catalog=CreatureCatalog.Load();
            Require(world.campaign.conversations.Count(d=>d=="dialCanter5")==1 && squad.Length==3 &&
                squad.All(a=>a.health>0 && !a.down && NpcPost.Guard(a)) &&
                squad.OrderBy(a=>a.Position.x).Select(a=>catalog.Require(a.actorType).sourceId)
                    .SequenceEqual(new[]{"ranger1","ranger2","ranger1"}),"Изменился отряд рейнджеров или встреча у выхода из Кантерлота.");
        }

        static void CheckCellarWires(WorldState world)
        {
            string level=CellarBuyer(world).level;
            string rack=level+":0,0:kNcXdZgJKEhaThcd:device";
            string other=level+":0,0:n9PXj5vkktkN2z4T";
            Require(!world.hazards.Any(h=>h.id==rack) && !world.grenades.Any(g=>g.attacker==rack) &&
                world.hazards.Single(h=>h.id==other) is {closed:false,occupied:false} &&
                world.hazards.Single(h=>h.id==other+":device").launcher.fired==0,
                "В подвале восстановилась сработавшая установка или задело вторую растяжку.");
        }

        IEnumerator TriggerCellarWire()
        {
            evidence.stage="cellar-wire";
            var session=runtime.Session;
            var wire=session.World.hazards.Single(h=>h.id==session.LocalActor.level+":0,0:kNcXdZgJKEhaThcd");
            string rack=wire.targets.Single();
            PlacePairPlayer(wire.Position);
            yield return ObserveTrapHits(new[]{rack},3,healthOnly:true);
            CheckCellarWires(session.World);
            Debug.Log($"CellarWire PASS {rack}");
        }

        IEnumerator MoveCellarDoor(bool open)
        {
            var session=runtime.Session;
            evidence.stage=open?"cellar-open":"cellar-close";
            var door=session.World.FindDoor(cellarDoor);
            long revision=door.revision;
            PlacePairPlayer(new Vector2(door.x-1,door.y));
            double hold=DoorRequestRules.HoldSeconds(session.World,door);
            if(hold>0)yield return new WaitForSecondsRealtime((float)hold);
            Require(session.Doors.Request(door.id,open,hold),"Не отправлена команда "+cellarDoor);
            yield return Until(()=>!session.Doors.Pending);
            var result=session.World.FindDoor(cellarDoor);
            Require(result.open==open && !result.switchLocked && result.revision>revision,"Не изменилась дверь "+cellarDoor);
        }

        IEnumerator ResumeCellarPair()
        {
            var session=runtime.Session;
            foreach(var world in new[]{session.Lobby.Startup.Selected.CreateLiveWorld(),session.ServerWorld})
            {
                Require(world.campaign.conversations.Contains(Transmitter.Intro) && world.Find(cellarSpeaker) is {down:true,health:<=0},
                    "После передачи восстановился передатчик или пропал разговор.");
                CheckBarPurchase(world);
                CheckPowerSuits(world);
                CheckCampShops(world);
                CheckMovedShelf(world,"преемник");
                CellarSlimes(world);
                CheckCellarWires(world);
                CheckCanterRangers(world);
                var player=CellarBuyer(world);
                Require(player.inventory.Single(i=>i.definition==CampaignKeys.CellarItem).id==cellarKey &&
                    player.progression.trade.bought[CampaignKeys.CellarItem].count==1 &&
                    world.FindDoor(cellarDoor) is {open:false,switchLocked:false,campaignKey:CampaignKeys.Cellar} gate &&
                    gate.level==player.level,"После передачи изменился ключ, покупка или замок.");
            }
            yield return MoveCellarDoor(true);
            Require(session.ServerWorld.FindDoor(cellarDoor).open,"Новый хост не открыл дверь.");
            Debug.Log("CellarSuccessor PASS "+cellarDoor);
        }
    }
}
