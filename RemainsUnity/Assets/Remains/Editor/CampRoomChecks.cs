using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Persistence;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class CampRoomChecks
    {
        private static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Проверка лагеря. "+context);
        }
        private static void VerifyResidents(WorldState world,RoomLayout room)
        {
            var people=CampResidents.Load(world);
            var actor=new ActorState {id="visitor",level="hub",connected=true,player=true,health=100,
                anatomy="pony",progression=new CharacterProgression()};
            var data=CampaignCatalog.Load();
            Check(people.Panels.Count()==6,"Жители основной комнаты лагеря");
            foreach(var p in people.Panels)
            {
                actor.Position=Vector2.zero;
                Check(!p.BeginConversation(world,actor,room),"Разговор издалека "+p.id);
                actor.Position=new Vector2(p.area.center.x,p.area.yMin);
                Check(ActorTerrainMotion.IsClear(room,Anatomy.Movement(actor),actor.Position) &&
                    ActorTerrainMotion.SupportedByStaticSurface(room,Anatomy.Movement(actor),actor.Position),
                    $"Нет опоры у {p.Dialogue}, {actor.Position}");
                InteractionTarget Hover()=>InteractionSelection.Select(world,actor,GameplayRuleSet.CreateDefault(),p.area.center,
                    mechanismPoints:new[]{new MechanismInteractionPoint(p)},room:room);
                Check(Hover().panel==p,"Вместо знакомства выбран магазин "+p.Dialogue);
                Check(p.BeginConversation(world,actor,room) && !p.BeginConversation(world,actor,room),"Повтор "+p.id);
                var id=CampaignProgress.Pending(world.campaign,"hub");
                Check(id!=null && id.EndsWith("_hi") && CampaignProgress.Finish(world.campaign,"hub",id,data,out int xp) &&
                    xp==0 && !p.Available(world,actor,room),"Знакомство "+p.Dialogue);
                if(CraftingStation.VendorLevel(p.Dialogue)=="hub")
                    Check(Hover().station is {} shop && shop.kind==p.Dialogue && shop.id==p.id &&
                        shop.Bounds==p.area,"После знакомства нет торговли у "+p.Dialogue);
            }
            CampArsenalChecks.Verify(StateJson.Copy(world),room,actor.Copy());
            DemolitionTradeChecks.Verify(StateJson.Copy(world),room,actor.Copy());
            MechanicTradeChecks.Verify(StateJson.Copy(world),room,actor.Copy());
            ClinicChecks.CheckDoctor(StateJson.Copy(world),room,actor.Copy());
            CheckArmourer(StateJson.Copy(world),room,actor.Copy());
            var doctor=people.Panels.Single(p=>p.Dialogue==CampDialogue.Doctor);
            world.campaign.conversations.Add("velvetDial2");
            world.campaign.objectives["storyFind"]=new();
            actor.Position=new Vector2(doctor.area.center.x,doctor.area.yMin);
            Check(CampaignProgress.Pending(world.campaign,"hub")==null && doctor.BeginConversation(world,actor,room),"Подход к врачу");
            var saved=StateJson.Copy(world.campaign);
            Check(CampaignProgress.Finish(saved,"hub",CampDialogue.Clue,data,out int reward) && reward==3000 &&
                saved.Done("storyFind",1) && !CampaignProgress.Finish(saved,"hub",CampDialogue.Clue,data,out _),"Подсказка после загрузки");
            Debug.Log("CampResidents PASS, 6 встреч, опора, дальность, врач, сохранение и награда.");
        }

        static void CheckArmourer(WorldState world,RoomLayout room,ActorState player)
        {
            var shop=room.stations.Single(p=>p.kind==CampDialogue.Armourer);
            var bench=room.stations.First(p=>p.kind=="work");
            HubTrade.Quote[] Goods()=>HubTrade.Offers(player,TradePage.Buy,world,shop).ToArray();
            Check(Goods().Select(q=>q.id).SequenceEqual(new[]{"armor.kombu","armor.antirad","armor.antihim",
                "item:kombu_comp","item:antirad_comp","item:antihim_comp"}),"Стартовый ассортимент бронника");
            var worn=Goods().Single(q=>q.id=="armor.kombu");
            var restored=StateJson.Copy(world);
            var repeat=HubTrade.Offers(player,TradePage.Buy,restored,shop).Single(q=>q.id==worn.id);
            Check(worn is {stock:1,armorDurability:>=1200 and <=1700,caps:>=360 and <=510} && repeat.key==worn.key &&
                Math.Abs(.30m*worn.armorDurability.Value-worn.caps)<1.2m,"Состояние и цена поношенной брони после загрузки");
            Check(!RoomLayout.Load("hub").stations.Any(p=>p.CampaignShop),"Торговцы кампании доступны в свободной игре");
            player.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(21);
            player.progression.skills["barter"]=20;
            var copy=player.Copy();
            InventoryStacks.Add(copy,SharedInventory.Create("item:money",10000));
            copy.Position=new Vector2(shop.x,shop.y);
            var suit=HubTrade.Offers(copy,TradePage.Buy,world,shop).Single(q=>q.id==worn.id);
            Check(suit.armorDurability==worn.armorDurability && HubTrade.TryCommit(world,copy,shop,room,suit.key,"worn") &&
                copy.inventory.Single(i=>i.definition==worn.id).armorDurability==worn.armorDurability,
                "Состояние комплекта при покупке");
            world.campaign.powerArmorSale=world.campaign.sapperArmorSale=true;
            var goods=Goods();
            Check(goods.Length==27 && goods.Count(q=>q.id.StartsWith("armor.",StringComparison.Ordinal))==17 &&
                goods.Single(q=>q.id=="item:s_chitin").caps==1000 &&
                !HubTrade.Offers(player,TradePage.Buy,world,bench).Any(q=>goods.Any(g=>g.id==q.id)),
                "Все 27 товаров бронника и фиксированная цена чертежа");
            var orders=HubTrade.Offers(player,TradePage.Orders,world,shop);
            Check(orders.Count>0 && orders.All(q=>q.quest!=null && CampaignCatalog.Load().quests[q.quest].report==shop.kind) &&
                !HubTrade.Offers(player,TradePage.Orders,world,bench).Any(q=>orders.Any(o=>o.quest==q.quest)),
                "Распределение заданий бронника");
            InventoryStacks.Add(player,SharedInventory.Create("item:money",20000));
            const string amulet="armor.amul_war";
            var offer=Goods().Single(q=>q.id==amulet);
            player.Position=new Vector2(bench.x,bench.y);
            Check(!HubTrade.TryCommit(world,player,bench,room,offer.key,"wrong-shop"),"Покупка амулета у верстака");
            player.Position=new Vector2(shop.x,shop.y);
            Check(offer is {stock:1,caps:4000} && HubTrade.TryCommit(world,player,shop,room,offer.key,"buy-amulet"),
                $"Цена амулета {offer.caps}, запас {offer.stock}");
            CampaignSupply.Refill(world.campaign);
            var item=player.inventory.Single(i=>i.definition==amulet);
            Check(!Goods().Any(q=>q.id==amulet) && CosmeticEquipment.TryEquip(player,item.id,true,out _) &&
                Mathf.Approximately(EquippedArmorProtection.AmuletMultiplier(player,DamageTypes.Bullet),.85f),
                "Повторная продажа или защита купленного амулета");
            Debug.Log("Armourer PASS 6/27 товаров, поручения и амулет воина.");
        }

        internal static RoomLayout Bar(WorldState world)
        {
            if(WorldFactories.RequiresCreation(world,CampRooms.Bar))FactoryPreparation.CreateRegion(world,CampRooms.Bar);
            FactoryContentSources.Prepare(world,CampRooms.Bar);
            return RoomLayout.Load(CampRooms.Bar,world);
        }

        static void CheckBar(WorldState world,RoomLayout room,ActorState visitor)
        {
            var bar=room.stations.Single(p=>p.kind==CampRooms.Bartender);
            var cook=room.stations.Single(p=>p.kind==CampRooms.Cook);
            var panel=FactoryContentSources.Security(world,room.id).Panel(bar.id);
            visitor.Position=new Vector2(bar.x,bar.y);
            Check(InteractionSelection.Select(world,visitor,GameplayRuleSet.CreateDefault(),bar.Bounds.center,
                mechanismPoints:new[]{new MechanismInteractionPoint(panel)},room:room).station==bar,"После беседы нельзя купить напитки");
            visitor.progression=new CharacterProgression();
            var actor=visitor;
            HubTrade.Quote[] Goods(CraftingStation shop)=>HubTrade.Offers(actor,TradePage.Buy,world,shop).ToArray();
            Check(Goods(bar).Length==8 && Goods(cook).Length==10 &&
                HubTrade.Offers(actor,TradePage.Orders,world,bar).Single().quest=="collectAlc" &&
                !cook.OffersPage(TradePage.Orders),"Начальный ассортимент и поручение");
            actor.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(19);
            actor.progression.skills["barter"]=14;
            var drinks=Goods(bar);
            var food=Goods(cook);
            Check(drinks.Length==10 && food.Length==51 && food.Count(q=>q.id.StartsWith("item:s_",StringComparison.Ordinal))==16,
                $"Дайкири {drinks.Length}, Холли Шайн {food.Length} товаров. {string.Join(", ",food.Select(q=>q.id))}");
            Check(!HubTrade.Offers(actor,TradePage.Buy,world).Any(q=>food.Concat(drinks).Any(item=>item.id==q.id)) &&
                !HubTrade.Offers(actor,TradePage.Orders,world).Any(q=>q.quest=="collectAlc"),"Заказ или товары бара остались на верстаке");
            InventoryStacks.Add(actor,SharedInventory.Create("item:money",20000));
            var recipe=Goods(cook).Single(q=>q.id=="item:s_maffin");
            bool Buy(CraftingStation shop,string tx)=>HubTrade.TryCommit(world,actor,shop,room,recipe.key,tx);
            Check(!Buy(bar,"wrong-shop") && !Buy(cook,"far"),"Неверный продавец или покупка издалека");
            actor.Position=new Vector2(cook.x,cook.y);
            Check(Buy(cook,"recipe") && !Buy(cook,"repeat") &&
                InventoryJournal.Count(actor,recipe.id)==1 && HubTrade.Caps(actor)==20000-recipe.caps,"Покупка рецепта");
            CampaignSupply.Refill(world.campaign);
            Check(!Goods(cook).Any(q=>q.id==recipe.id),"Повторное поступление разового рецепта");
            Debug.Log("BarTrade PASS, 10 напитков, 51 товар кухни, 16 рецептов и заказ Дайкири.");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            try
            {
                var hub=RoomLayout.Load("hub",world);
                var routes=hub.travelPoints.Where(t=>CampRooms.IsAnnex(t.destination)).ToArray();
                var hull=Anatomy.Movement("pony");
                Check(routes.Length==3 && !RoomLayout.Load("hub").travelPoints.Any(t=>CampRooms.IsAnnex(t.destination)),"Режим мира");
                Check(routes.Single(p=>p.Available(world)).id==CampRooms.Upper,"Двери до знакомства с Дайкири");
                foreach(var id in new[]{"storyDial1","rblDialM"})
                    Check(CampaignProgress.Finish(world.campaign,"hub",id,CampaignCatalog.Load(),out _),id);
                Check(CampaignProgress.Pending(world.campaign,"hub")==null,"Удалённый разговор с барменом");
                VerifyResidents(StateJson.Copy(world),hub);
                foreach(string level in new[]{CampRooms.Bar,CampRooms.Storeroom})
                    FactoryPreparation.CreateRegion(world,level);
                world=StateJson.Copy(world);
                foreach(string level in new[]{"hub",CampRooms.Bar,CampRooms.Storeroom})
                {
                    if(level!="hub")FactoryContentSources.Prepare(world,level);
                    var room=RoomLayout.Load(level,world);
                    var batch=RoomContentBatch.Read(RoomAuthoring.Load(level,world),level);
                    if(level!="hub")RoomContentInstaller.Apply(world,batch);
                    var points=room.travelPoints.Where(p=>CampRooms.Link(p.level,p.destination)).ToArray();
                    Check(points.Length==(level=="hub"?3:level==CampRooms.Bar?2:1),level+" количество переходов");
                    foreach(var p in points)
                    {
                        string reason=TravelPoint.LandingRejection(room,hull,p);
                        Debug.Log($"Лагерь {p.id} {p.Arrival} {p.Bounds} посадка={reason}");
                        Check(reason==null,p.id+" "+p.Arrival+" "+reason);
                        if(level!="hub")
                        {
                            var door=routes.Single(x=>x.id==p.arrivalPoint);
                            Check(TravelRules.MatchesInterior(door,p) && TravelRules.MatchesInterior(p,door),p.id);
                        }
                    }
                    if(level==CampRooms.Bar)
                    {
                        var bartender=FactoryContentSources.Security(world,level).Panels.Single(p=>p.Dialogue==CampRooms.Bartender);
                        var visitor=new ActorState{id="guest",level=level,player=true,connected=true,health=100,
                            Position=points.Single(p=>p.arrivalPoint==CampRooms.Upper).Arrival};
                        Check(!bartender.BeginConversation(world,visitor,room),"Разговор через весь зал");
                        using(var path=new CampaignWalk(world,visitor))
                        {
                            path.Move(Vector2.right,210,bartender.area.center.x-.6f);
                            path.Check(bartender.Available(path.world,path.walker,path.room),"Путь от верхней двери к Дайкири "+bartender.area);
                            visitor.Position=path.walker.Position;
                            path.Move(Vector2.left,150,10.45f);
                            path.Move(Vector2.down,95,drop:true);
                            path.Move(Vector2.right,100,13.4f);
                            path.CheckExit(points.Single(p=>p.arrivalPoint==CampRooms.Lower));
                        }
                        foreach(string id in new[]{"vendor_bar_hi","vendor_bar_task"})
                        {
                            Check(bartender.BeginConversation(world,visitor,room) && !bartender.BeginConversation(world,visitor,room),id+" подход");
                            Check(CampaignProgress.Finish(world.campaign,level,id,CampaignCatalog.Load(),out _),id);
                        }
                        Check(routes.Single(p=>!p.Available(world)).id==CampRooms.Store && !bartender.Available(world,visitor,room),"Нижняя дверь бара");
                        visitor.progression=new CharacterProgression();
                        foreach(string npc in new[]{CampRooms.Cook,CampRooms.Maps,CampRooms.Calamity})
                        {
                            var contact=FactoryContentSources.Security(world,level).Panels.Single(p=>p.Dialogue==npc);
                            visitor.Position=new Vector2(contact.area.center.x,contact.area.y);
                            if(npc==CampRooms.Maps)
                            {
                                visitor.progression.skills["barter"]=13;
                                Check(!contact.Available(world,visitor,room),"Слишком раннее предложение ключа");
                                visitor.progression.skills["barter"]=14;
                                var seller=room.stations.Single(p=>p.kind==CampRooms.Maps);
                                Check(InteractionSelection.Select(world,visitor,GameplayRuleSet.CreateDefault(),seller.Bounds.center,
                                    mechanismPoints:new[]{new MechanismInteractionPoint(contact)},room:room).panel==contact,
                                    "Предложение ключа должно предшествовать торговле");
                            }
                            string line=npc switch{CampRooms.Cook=>"vendor_cook_hi",CampRooms.Maps=>"vendor_maps_key",_=>"dialCalam3"};
                            Check(contact.BeginConversation(world,visitor,room) &&
                                CampaignProgress.Finish(world.campaign,level,line,CampaignCatalog.Load(),out _) &&
                                !contact.Available(world,visitor,room),line);
                            if(npc is CampRooms.Maps or CampRooms.Cook)
                                Check(InteractionSelection.Select(world,visitor,GameplayRuleSet.CreateDefault(),contact.area.center,
                                    mechanismPoints:new[]{new MechanismInteractionPoint(contact)},room:room).station?.kind==npc,
                                    "После разговора недоступна торговля "+npc);
                        }
                        CheckBar(StateJson.Copy(world),room,visitor);
                    }
                    if(level==CampRooms.Storeroom)
                    {
                        var door=points.Single();
                        var visitor=new ActorState{id="artist",level=level,player=true,connected=true,health=100,Position=door.Arrival};
                        using var path=new CampaignWalk(world,visitor);
                        path.Move(Vector2.left,320,19.5f);
                        path.Check(path.walker.x<=19.6f,"Проход к ящикам в подсобке");
                        path.Move(Vector2.right,290,33.5f);
                        path.Move(Vector2.right,65,36.7f,jump:true);
                        path.Move(Vector2.zero,70);
                        path.CheckExit(door);
                    }
                    var go=AuthoredRoomVisual.Create(level,room,world);
                    try
                    {
                        if(level=="hub")
                        {
                            var sprites=go.GetComponentsInChildren<SpriteRenderer>(true);
                            foreach(var person in CampResidents.Load(world).Panels)
                            {
                                var view=sprites.Single(v=>v.name==person.id);
                                Check(view.sprite==CampaignCast.Portrait(person.Dialogue).sprite &&
                                    Vector2.Distance(view.transform.position,new Vector2(person.area.center.x,person.area.yMin))<.001f,
                                    "Разошлись изображение и место беседы "+person.id);
                            }
                        }
                        var visuals=new TravelPointVisuals();
                        visuals.Bind(go);
                        foreach(var p in points)Check(visuals.Find(p.id)!=null,"Нет изображения "+p.id);
                        visuals.Clear();
                    }
                    finally{UnityEngine.Object.DestroyImmediate(go);}
                }
                Debug.Log("CampRoomChecks PASS, три пары переходов, обычный и сюжетный лагерь, загрузка, проёмы и изображения.");
            }
            finally{FactoryContentSources.Clear();}
        }
    }
}
