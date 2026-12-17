using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // One terminal, no NPC or story triggers. Prices and stock come from the imported definitions.
    public sealed class HubTradeCatalog
    {
        internal sealed class Product
        {
            public string id;
            public int level,barter;
            public decimal price,sell,stock;
            public bool unique,fixedPrice;
        }

        private static HubTradeCatalog loaded;
        internal static HubTradeCatalog Load()=>loaded??=new HubTradeCatalog();
        internal readonly List<Product> products=new();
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
                if(buy.Attribute("trigger")!=null || buy.Attribute("hardinv")!=null)continue;
                string id="item:"+(string)buy.Attribute("id");
                if(!content.TryItem(id,out var entry) || registered.Contains(id))continue;
                // Only supplies with a consumer. Equipment needs separate instance authoring.
                if(!(entry.ItemType=="scheme"?recipes.Find(id)!=null:
                    recipes.IsIngredient(id) || ProgressionCatalog.IsProgressionPotion(id) || ItemRadiationCures.Amount(id)>0 ||
                    CarriedItemCatalog.Original.Find(id)!=null || CraftingStation.PortableKind(id)!=null ||
                    ProgressionCatalog.IsSkillSphere(id) || LockTools.Kind(id)!=0 || ReturnRune.IsRune(id) ||
                    id is "item:pin" or "item:rep" or "item:stealth"))continue;
                products.Add(Read(entry,buy));
                registered.Add(id);
            }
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
                unique=(int?)buy?.Attribute("noref")==1 || entry.ItemType is "scheme" or "impl"
            };
            if(result.price<=0 || result.stock<=0)
                throw new InvalidOperationException($"Некорректный товар {result.id}, цена={result.price}, запас={result.stock}.");
            return result;
        }
    }
}
