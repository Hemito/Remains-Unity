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
        }

        internal void Validate()
        {
            if(revision<0 || delivered==null || bought==null)
                throw new InvalidOperationException("Повреждён журнал торговли.");
            foreach(var pair in delivered)
                if(pair.Value<=0 || pair.Value>HubTrade.Required(pair.Key))
                    throw new InvalidOperationException($"Некорректная поставка {pair.Key}, количество={pair.Value}.");
            foreach(var pair in bought)
                if(string.IsNullOrEmpty(pair.Key) || pair.Value==null || pair.Value.level<1 || pair.Value.count<=0)
                    throw new InvalidOperationException("Повреждён счётчик покупок "+pair.Key);
        }

        // Until hub vendors have a shared schedule, each gained level refills 25% of normal supply.
        internal int Used(string id,int level,int limit,bool unique)
        {
            if(!bought.TryGetValue(id,out var purchase))return 0;
            if(unique)return purchase.count;
            long fill=(long)Math.Max(0,level-purchase.level)*((limit+3)/4);
            return (int)Math.Max(0,purchase.count-fill);
        }
    }
}
