using System;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // The hub and Amaranth share the imported price and stock rules.
    public sealed class HubTradeCatalog
    {
        internal sealed class Product
        {
            public string id,vendor,weaponSource;
            public int grade;
            public string StockKey=>vendor==null?id:vendor+"/"+id;
            public int level,barter;
            public decimal price,sell,stock;
            public bool unique,fixedPrice,equipment,worn,excludeOwned;
            public int maxDurability;
        }

        private static HubTradeCatalog loaded;
        internal static HubTradeCatalog Load()=>loaded??=new HubTradeCatalog();
        internal readonly List<Product> products=new();
        private readonly Dictionary<string,List<Product>> shops=new(StringComparer.Ordinal);
        internal List<Product> Supplies(string vendor)=>shops.TryGetValue(vendor,out var list)?list:
            throw new InvalidOperationException("Не задан ассортимент "+vendor);

        void Stock(string vendor,Product product)
        {
            if(!shops.TryGetValue(vendor,out var list))shops.Add(vendor,list=new());
            if(list.Exists(p=>p.id==product.id))throw new InvalidOperationException("Повтор товара "+vendor+" "+product.id);
            list.Add(product);
        }
        internal readonly Dictionary<string,int> valuables=new(StringComparer.Ordinal);

        public static string InfoKey(string id)
        {
            if(HubTrade.Currency(id))return "unity/items/trade_money";
            if(HubTrade.Required(id)>0)return "unity/items/trade_order";
            if(id is "item:binoc" or "binoc")return "unity/items/trade_binoc";
            if(string.IsNullOrEmpty(id))return null;
            string key=id.StartsWith("item:",StringComparison.Ordinal)?id:"item:"+id;
            return ExportedContentCatalog.Load().TryItem(key,out var entry) && entry.ItemType=="valuables"
                ?"unity/items/trade_sell":null;
        }
        public static bool HasUse(string id)=>id is not ("item:binoc" or "binoc") && InfoKey(id)!=null;

        private HubTradeCatalog()
        {
            var content=ExportedContentCatalog.Load();
            foreach(var entry in content.items)
            {
                if(entry.ItemType!="valuables")continue;
                int sell=(int?)XElement.Parse(entry.rawXml).Attribute("sell")??0;
                if(sell<=0)throw new InvalidOperationException("Не задана цена скупки "+entry.key);
                valuables.Add(entry.key,sell);
            }

            // A replacement tool is offered whenever the player has lost theirs.
            products.Add(Read(content.Require("item:screwdriver"),null));
            var source=GameAssets.Load<TextAsset>("Content/vendors-original");
            if(source==null)throw new InvalidOperationException("Нет списка товаров Content/vendors-original.");
            var registered=new HashSet<string>(StringComparer.Ordinal);
            var recipes=CraftingCatalog.Load();
            var armor=ArmorProtectionCatalog.Load();
            foreach(var vendor in XElement.Parse(source.text).Elements("vendor"))
            foreach(var buy in vendor.Elements("buy"))
            {
                string seller=(string)vendor.Attribute("id");
                bool arms=seller is CampDialogue.Gunsmith or CampDialogue.Mage;
                if((arms || seller is CampDialogue.Mechanic or CampDialogue.Demolitions) && buy.Attribute("armorPrice")==null)
                {
                    string key=(string)buy.Attribute("id");
                    // PipPageVend: bag1 and potion_consc only exist with hardInv enabled.
                    if(arms && (string)buy.Attribute("hardinv")=="1" && key is "bag1" or "potion_consc")continue;
                    bool cryo=seller==CampDialogue.Demolitions && CryoTrial.Supply("item:"+key);
                    if((string)buy.Attribute("trigger")!=(cryo?"test_cryo":null) || buy.Attribute("hardinv")!=null)
                        throw new InvalidOperationException("Неизвестное условие продажи у "+seller+" "+buy);
                    // Сова и её схема отложены вместе с системой спутника.
                    if(seller==CampDialogue.Mechanic && key is "s_owl" or "c_owl")continue;
                    if(seller==CampDialogue.Mage && PendingSpell(key))continue;
                    if(!content.TryItem("item:"+key,out var material))
                    {
                        Stock(seller,ReadWeapon(content,seller,key,buy));
                        continue;
                    }
                    var supply=Read(material,buy);
                    // Mine stacks use the same definition as workshop outputs and disarmed charges.
                    if(material.ItemType=="e")
                        supply.id=WeaponCatalog.IsMine(key)?OriginalWeaponIds.Runtime(key,0):
                            OriginalWeaponIds.HandMadeItem(material.key)??material.key;
                    if(material.ItemType is "art" or "scheme")supply.excludeOwned=true;
                    supply.vendor=seller;
                    Stock(seller,supply);
                    // В свободной игре сохраняем прежний отбор товаров для верстака.
                    if((cryo || HasConsumer(material,material.key,recipes)) && registered.Add(material.key))
                        products.Add(!cryo && supply.id!=material.key?Read(material,buy):supply);
                    continue;
                }
                if(arms || seller==CampDialogue.Armourer || seller==CampDialogue.Mechanic)
                {
                    string key=(string)buy.Attribute("id");
                    string trigger=key switch{"power"=>"power_armor","sapper"=>"pro_armor",_=>null};
                    if((string)buy.Attribute("trigger")!=trigger)
                        throw new InvalidOperationException("Неизвестное условие продажи брони у "+seller+" "+buy);
                    Product offer;
                    if(buy.Attribute("armorPrice") is {} price)
                    {
                        string suit="armor."+key;
                        if(!armor.TryGet(suit,out var profile))
                            throw new InvalidOperationException("Нет защиты в каталоге для "+suit);
                        // Item.as interprets n as the condition class for armour, not a stack count.
                        offer=ReadOffer(suit,buy,(decimal)price,0,true,true);
                        if(offer.stock is not (1 or 2))throw new InvalidOperationException("Неизвестный класс состояния "+buy);
                        offer.worn=offer.stock==1 && !profile.Indestructible;
                        offer.maxDurability=profile.MaximumDurability;
                        offer.stock=1;
                    }
                    else
                    {
                        var part=content.Require("item:"+key);
                        if(!armor.IsRepairPart(part.key) && recipes.Find(part.key)==null)
                            throw new InvalidOperationException("Неизвестный материал или чертёж бронника "+part.key);
                        offer=Read(part,buy);
                    }
                    offer.vendor=seller;
                    Stock(seller,offer);
                    if(!registered.Add(offer.id))throw new InvalidOperationException("Повтор товара у "+seller+" "+offer.id);
                    // Preserve the existing workshop list in free play.
                    if(!offer.equipment && (recipes.IsIngredient(offer.id) || recipes.Find(offer.id)!=null))
                        products.Add(offer);
                    continue;
                }
                if(seller==CampDialogue.Doctor && (string)buy.Attribute("id")=="vaccine")
                {
                    var vaccine=Read(content.Require(CampaignPatient.Vaccine),buy);
                    if((string)buy.Attribute("trigger")!="patient_tr1" || !vaccine.fixedPrice || !vaccine.unique || vaccine.stock!=1)
                        throw new InvalidOperationException("Проверьте продажу вакцины от пыльной лихорадки "+buy);
                    vaccine.vendor=seller;
                    Stock(seller,vaccine);
                    products.Add(vaccine);
                    continue;
                }
                if(buy.Attribute("trigger")!=null || buy.Attribute("hardinv")!=null)continue;
                string id="item:"+(string)buy.Attribute("id");
                if((string)vendor.Attribute("id")==CampRooms.Maps)
                {
                    // The five difficulty cards require a separate rule for a shared world.
                    if(id==CampaignKeys.CellarItem)Stock(seller,Read(content.Require(id),buy));
                    continue;
                }
                if(!content.TryItem(id,out var entry))continue;
                if(id is HubTrade.PulseBomb or HubTrade.PulseScheme)
                {
                    if((string)vendor.Attribute("id")=="vendor_sr")Stock(seller,Read(entry,buy));
                    continue;
                }
                bool zebra=(string)vendor.Attribute("id")==CraftingStation.Zambezi;
                if(!zebra && registered.Contains(id))continue;
                // Only supplies with a consumer. Equipment needs separate instance authoring.
                if(!HasConsumer(entry,id,recipes))continue;
                var product=Read(entry,buy);
                if(seller is CampRooms.Bartender or CampRooms.Cook or CampDialogue.Doctor)product.vendor=seller;
                product.excludeOwned=entry.ItemType is "impl" or "art";
                if(zebra || product.vendor!=null)Stock(seller,product);
                if(registered.Add(id))products.Add(product);
            }
            var mapSupplies=Supplies(CampRooms.Maps);
            if(mapSupplies.Count!=1 || !mapSupplies[0].unique || mapSupplies[0].stock!=1)
                throw new InvalidOperationException("Проверьте единственный невозобновляемый key_rar у vendor_maps.");
            if(Supplies(RangerOrders.Vendor).Count!=2 || recipes.Find(HubTrade.PulseScheme)?.output!=HubTrade.PulseBomb)
                throw new InvalidOperationException("Проверьте импульсную бомбу и её схему у Амаранты.");
        }

        // These spells still lack their own combat action. Never sell an inert inventory entry.
        static bool PendingSpell(string key)=>key is "ice" or "ice^1" or "dragon" or "dragon^1" or
            "defwave" or "defwave^1" or "dray" or
            "sp_slow" or "sp_mwall" or "sp_blast" or "sp_cryst" or "sp_kdash" or "sp_mshit" or "sp_gwall" or "sp_invulner";

        static bool HasConsumer(ExportedItemEntry entry,string id,CraftingCatalog recipes)=>
            entry.ItemType=="scheme"?recipes.Find(id)!=null:
            recipes.IsIngredient(id) || ProgressionCatalog.IsProgressionPotion(id) || ItemRadiationCures.Amount(id)>0 ||
            CarriedItemCatalog.Original.Find(id)!=null || CraftingStation.PortableKind(id)!=null ||
            ProgressionCatalog.IsSkillSphere(id) || LockTools.Kind(id)!=0 || ReturnRune.IsRune(id) ||
            id is "item:pin" or "item:rep" or "item:stealth";

        static Product ReadWeapon(ExportedContentCatalog content,string seller,string key,XElement buy)
        {
            var parts=key.Split('^');
            if(parts.Length>2 || parts.Length==2 && parts[1]!="1")
                throw new InvalidOperationException("Неизвестный вариант оружия "+key+" у "+seller);
            string source=parts[0];
            int grade=parts.Length-1;
            var id=OriginalWeaponIds.Runtime(source,grade);
            if(!WeaponCatalog.Contains(id))throw new InvalidOperationException("Нет оружия "+id+" у "+seller);
            // Item.getPrice: второй com переопределяет цену варианта. Иначе он стоит втрое дороже.
            var prices=XElement.Parse(content.Require("weapon:"+source).rawXml).Elements("com").ToArray();
            if(prices.Length==0)throw new InvalidOperationException("Нет цены "+key+" у "+seller);
            decimal price=(decimal)prices[0].Attribute("price");
            if(grade==1)price=prices.Length>1?(decimal)prices[1].Attribute("price"):price*3;
            var offer=ReadOffer(id,buy,price,0,true,true);
            if(offer.stock is not (1 or 2))throw new InvalidOperationException("Неизвестное состояние оружия "+buy);
            offer.worn=offer.stock==1;
            offer.stock=1;
            offer.vendor=seller;
            offer.weaponSource=source;
            offer.grade=grade;
            return offer;
        }

        private static Product Read(ExportedItemEntry entry,XElement buy)
        {
            var xml=XElement.Parse(entry.rawXml);
            return ReadOffer(entry.key,buy,(decimal?)xml.Attribute("price")??0,(decimal?)xml.Attribute("sell")??0,
                entry.ItemType is "armor" or "weapon" or "uniq",entry.ItemType is "scheme" or "impl");
        }

        static Product ReadOffer(string id,XElement buy,decimal price,decimal sell,bool equipment,bool unique)
        {
            var result=new Product
            {
                id=id,price=price*((decimal?)buy?.Attribute("pmult")??1m),sell=sell,
                stock=buy==null?1:(decimal?)buy.Attribute("n")??0,
                barter=(int?)buy?.Attribute("barter")??0,level=(int?)buy?.Attribute("lvl")??1,
                fixedPrice=(int?)buy?.Attribute("nocheap")==1,
                equipment=equipment,
                unique=unique || (int?)buy?.Attribute("noref")==1
            };
            if(result.price<=0 || result.stock<=0)
                throw new InvalidOperationException($"Некорректный товар {result.id}, цена={result.price}, запас={result.stock}.");
            return result;
        }
    }
}
