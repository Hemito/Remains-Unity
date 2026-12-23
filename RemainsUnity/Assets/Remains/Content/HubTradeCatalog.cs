using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // The hub and Amaranth share the imported price and stock rules.
    public sealed class HubTradeCatalog
    {
        internal sealed class Product
        {
            public string id;
            public int level,barter;
            public decimal price,sell,stock;
            public bool unique,fixedPrice,equipment;
        }

        private static HubTradeCatalog loaded;
        internal static HubTradeCatalog Load()=>loaded??=new HubTradeCatalog();
        internal readonly List<Product> products=new();
        internal readonly List<Product> rangerSupplies=new(),zebraSupplies=new(),mapSupplies=new();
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
            foreach(var vendor in XElement.Parse(source.text).Elements("vendor"))
            foreach(var buy in vendor.Elements("buy"))
            {
                if((string)vendor.Attribute("id")=="vendor_armor" && (string)buy.Attribute("id") is "power" or "sapper")
                {
                    // Prices from AllData 1.04. Stock, level and multiplier come from the individual vendor.
                    bool power=(string)buy.Attribute("id")=="power";
                    if((string)buy.Attribute("trigger")!=(power?"power_armor":"pro_armor"))
                        throw new InvalidOperationException("Неизвестное условие продажи брони "+buy);
                    products.Add(new Product{id=power?PowerArmorOrder.Armor:CampaignOrders.SapperArmor,
                        equipment=true,price=(power?40000m:3500m)*((decimal?)buy.Attribute("pmult")??1m),
                        stock=(decimal)buy.Attribute("n"),level=(int)buy.Attribute("lvl")});
                    continue;
                }
                if((string)vendor.Attribute("id")=="vendor_medic" && (string)buy.Attribute("id")=="vaccine")
                {
                    var vaccine=Read(content.Require(CampaignPatient.Vaccine),buy);
                    if((string)buy.Attribute("trigger")!="patient_tr1" || !vaccine.fixedPrice || !vaccine.unique || vaccine.stock!=1)
                        throw new InvalidOperationException("Проверьте продажу вакцины от пыльной лихорадки "+buy);
                    products.Add(vaccine);
                    continue;
                }
                if((string)buy.Attribute("trigger")=="test_cryo")
                {
                    var supply=Read(content.Require("item:"+(string)buy.Attribute("id")),buy);
                    // The price comes from the item, but the deployed mine needs the same ID as the workbench output.
                    if(supply.id=="item:cryomine")supply.id=recipes.Find("item:s_cryomine")?.output;
                    if(!CryoTrial.Supply(supply.id) || (string)vendor.Attribute("id")!="vendor_expl" || !registered.Add(supply.id))
                        throw new InvalidOperationException("Проверьте продажу криооружия "+buy);
                    products.Add(supply);
                    continue;
                }
                if(buy.Attribute("trigger")!=null || buy.Attribute("hardinv")!=null)continue;
                string id="item:"+(string)buy.Attribute("id");
                if((string)vendor.Attribute("id")==CampRooms.Maps)
                {
                    // The five difficulty cards require a separate rule for a shared world.
                    if(id==CampaignKeys.CellarItem)mapSupplies.Add(Read(content.Require(id),buy));
                    continue;
                }
                if(!content.TryItem(id,out var entry))continue;
                if(id is HubTrade.PulseBomb or HubTrade.PulseScheme)
                {
                    if((string)vendor.Attribute("id")=="vendor_sr")rangerSupplies.Add(Read(entry,buy));
                    continue;
                }
                bool zebra=(string)vendor.Attribute("id")==CraftingStation.Zambezi;
                if(!zebra && registered.Contains(id))continue;
                // Only supplies with a consumer. Equipment needs separate instance authoring.
                if(!(entry.ItemType=="scheme"?recipes.Find(id)!=null:
                    recipes.IsIngredient(id) || ProgressionCatalog.IsProgressionPotion(id) || ItemRadiationCures.Amount(id)>0 ||
                    CarriedItemCatalog.Original.Find(id)!=null || CraftingStation.PortableKind(id)!=null ||
                    ProgressionCatalog.IsSkillSphere(id) || LockTools.Kind(id)!=0 || ReturnRune.IsRune(id) ||
                    id is "item:pin" or "item:rep" or "item:stealth"))continue;
                var product=Read(entry,buy);
                if(zebra)zebraSupplies.Add(product);
                if(registered.Add(id))products.Add(product);
            }
            if(mapSupplies.Count!=1 || !mapSupplies[0].unique || mapSupplies[0].stock!=1)
                throw new InvalidOperationException("Проверьте единственный невозобновляемый key_rar у vendor_maps.");
            if(rangerSupplies.Count!=2 || recipes.Find(HubTrade.PulseScheme)?.output!=HubTrade.PulseBomb)
                throw new InvalidOperationException("Проверьте импульсную бомбу и её схему у Амаранты.");
        }

        private static Product Read(ExportedItemEntry entry,XElement buy)
        {
            var xml=XElement.Parse(entry.rawXml);
            var result=new Product
            {
                id=entry.key,price=(decimal?)xml.Attribute("price")??0,sell=(decimal?)xml.Attribute("sell")??0,
                stock=buy==null?1:(decimal?)buy.Attribute("n")??0,
                barter=(int?)buy?.Attribute("barter")??0,level=(int?)buy?.Attribute("lvl")??1,
                fixedPrice=(int?)buy?.Attribute("nocheap")==1,
                equipment=entry.ItemType is "armor" or "weapon" or "uniq",
                unique=(int?)buy?.Attribute("noref")==1 || entry.ItemType is "scheme" or "impl"
            };
            if(result.price<=0 || result.stock<=0)
                throw new InvalidOperationException($"Некорректный товар {result.id}, цена={result.price}, запас={result.stock}.");
            return result;
        }
    }
}
