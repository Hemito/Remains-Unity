using System;
using System.Collections.Generic;
using Remains.Serialization;

namespace Remains.Domain
{
    // Character-owned, so travelling to a different world cannot reset a delivery or a rare purchase.
    [Serializable]
    public sealed class HubTradeRecord : ExtensibleState
    {
        public int revision;
        public Dictionary<string,int> delivered=new(StringComparer.Ordinal);
        public Dictionary<string,Purchase> bought=new(StringComparer.Ordinal);

        [Serializable]
        public sealed class Purchase : ExtensibleState
        {
            public int level,count;
            [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
            public string supplyWorld;
            [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
            public int supplyNumber;
        }

        internal void Validate()
        {
            if(revision<0 || delivered==null || bought==null)
                throw new InvalidOperationException("Повреждён журнал торговли.");
            foreach(var pair in delivered)
                if(pair.Value<=0 || pair.Value>HubTrade.Required(pair.Key))
                    throw new InvalidOperationException($"Некорректная поставка {pair.Key}, количество={pair.Value}.");
            foreach(var pair in bought)
                if(string.IsNullOrEmpty(pair.Key) || pair.Value==null || pair.Value.level<1 || pair.Value.count<=0 ||
                    pair.Value.supplyNumber<0 || pair.Value.supplyNumber>0 && string.IsNullOrEmpty(pair.Value.supplyWorld))
                    throw new InvalidOperationException("Повреждён счётчик покупок "+pair.Key);
        }

        // A different world's past deliveries are not an entitlement. Start counting
        // new ones immediately, including for a sold-out item that cannot be bought.
        internal void EnterWorld(WorldState world)
        {
            if(world.campaign==null)return;
            foreach(var purchase in bought.Values)
            {
                if(purchase.supplyWorld==world.worldId)continue;
                purchase.supplyWorld=world.worldId;
                purchase.supplyNumber=world.campaign.vendorRefills;
            }
        }

        // Item(n:int) truncates the first delivery. Vendor.refill adds a quarter of the
        // barter-adjusted ceiling each time, including for goods nobody has bought yet.
        private static long Shipment(int limit)=>(limit+3L)/4;
        internal static int Capacity(int initial,int limit,int deliveries)=>
            (int)Math.Min(limit,initial+Shipment(limit)*deliveries);

        // The group advances the clock. Each character keeps their own purchases.
        internal int Used(string id,int level,int limit,bool renewable,WorldState world,int? initial=null)
        {
            if(!bought.TryGetValue(id,out var purchase))return 0;
            if(!renewable)return purchase.count;
            int events=world?.campaign is {} campaign
                ?purchase.supplyWorld==world.worldId?campaign.vendorRefills-purchase.supplyNumber:0
                :level-purchase.level;
            if(events<=0)return purchase.count;
            long fill=events*Shipment(limit);
            if(initial is int start)
            {
                // Growing the stock and replacing purchases share one shipment.
                fill-=Capacity(start,limit,world.campaign.vendorRefills)-Capacity(start,limit,purchase.supplyNumber);
            }
            return (int)Math.Max(0,purchase.count-fill);
        }
    }
}
