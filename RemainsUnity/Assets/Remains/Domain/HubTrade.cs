using System;
using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    public enum TradePage { Workshop=1, Buy, Sell, Orders }

    public static class HubTrade
    {
        public const string Prefix="trade:";
        private const string Money="item:money";
        private static readonly string[] Orders={"item:fan","item:lamp","item:kofe","item:col2","item:motiv","item:col1"};

        public const string PulseBomb="item:empbomb",PulseScheme="item:s_empbomb";
        public const string PulseArtwork="item:impgr";
        public static bool Available(CraftingStation point)=>point is {level:"hub",kind:"work"} or {CampaignShop:true};
        internal static bool Currency(string id)=>id is Money or "money" or "caps";
        public static long Caps(ActorState actor)
        {
            long sum=0;
            foreach(var item in actor.inventory)
                if(Currency(item.definition))sum+=InventoryAvailability.Count(actor,item);
            return sum;
        }

        // GameData: collectFans, collectCol2, collectMotiv, collectHS. No fictitious NPC reputation.
        private static (int required,int rate) Order(string id)=>id switch
        {
            "item:fan" or "fan"=>(10,20),
            "item:lamp" or "lamp"=>(10,30),
            "item:kofe" or "kofe"=>(10,50),
            "item:col2" or "col2"=>(12,200),
            "item:motiv" or "motiv"=>(10,300),
            "item:col1" or "col1"=>(20,0),
            _=>(0,0)
        };
        internal static int Required(string id)=>Order(id).required;

        public sealed class Quote
        {
            public string key,id,reward,quest,deliveryKey;
            public int amount,caps,stock,delivered,required,rewardAmount,experience,points;
            public long held;
            public bool allowed;
            internal int used;
            internal string stockKey;
            public int? armorDurability;
            public double? weaponCondition;
        }

        public static List<Quote> Offers(ActorState actor,TradePage page,WorldState world=null,CraftingStation station=null)
        {
            var campaign=world?.campaign;
            var result=new List<Quote>();
            bool visiting=station?.CampaignShop==true;
            if(actor?.progression is not {} p || visiting && (campaign==null || !station.OffersPage(page)))return result;
            var record=p.trade;
            var catalog=HubTradeCatalog.Load();
            var inventory=new Dictionary<string,long>(StringComparer.Ordinal);
            foreach(var item in actor.inventory)
            {
                string key=Currency(item.definition)?Money:item.definition;
                inventory[key]=inventory.GetValueOrDefault(key)+InventoryAvailability.Count(actor,item);
            }
            long Held(string id)=>inventory.GetValueOrDefault(id)+
                (id.StartsWith("item:",StringComparison.Ordinal)?inventory.GetValueOrDefault(id.Substring(5)):0);
            void Add(Quote row)
            {
                row.held=row.quest!=null?inventory.GetValueOrDefault(row.id):Held(row.id);
                // The client quotes what was shown. A changed price, quantity or order rejects a stale click.
                row.key=FormattableString.Invariant($"{Prefix}{(int)page}:{row.quest??row.id}:{row.amount}:{row.caps}:{record?.revision??0}{row.deliveryKey}");
                if(page==TradePage.Buy && campaign!=null)row.key+=FormattableString.Invariant($":{campaign.vendorRefills}");
                if(row.armorDurability.HasValue)row.key+=FormattableString.Invariant($":{row.armorDurability.Value}");
                if(row.weaponCondition is double fraction)row.key+=FormattableString.Invariant($":{fraction:R}");
                result.Add(row);
            }
            int Delivered(string id)=>record?.delivered.GetValueOrDefault(id)??0;

            if(page==TradePage.Buy)
            {
                CarriedItems.Bind(actor);
                int rank=ProgressionCatalog.Original.SkillRank(p,"barter");
                decimal stockFactor=1m+.2m*rank+(p.perks.GetValueOrDefault("econom")>0 ? .4m : 0m);
                decimal factor=(1m-.03m*p.SkillPointsIn("barter"))*(decimal)ItemModifiers.Scale(p,"barterMult");
                var supplies=visiting?catalog.Supplies(station.kind):catalog.products;
                foreach(var product in supplies)
                {
                    // In free play the workshop still carries supplies from the absent sellers.
                    if(!visiting && campaign!=null && product.vendor!=null)continue;
                    string stockKey=visiting?product.StockKey:product.id;
                    bool vaccine=product.id==CampaignPatient.Vaccine;
                    if(vaccine && !CampaignPatient.ForSale(campaign))continue;
                    if(CryoTrial.Supply(product.id) && campaign?.cryo?.inStock!=true)continue;
                    if(product.id==PowerArmorOrder.Armor && campaign?.powerArmorSale!=true)continue;
                    if(product.id==CampaignOrders.SapperArmor && campaign?.sapperArmorSale!=true)continue;
                    if(product.level>p.Level || product.barter>rank)continue;
                    if(product.weaponSource!=null && (inventory.ContainsKey(product.id) ||
                        product.grade==0 && inventory.ContainsKey(OriginalWeaponIds.Runtime(product.weaponSource,1))))continue;
                    if(visiting && product.excludeOwned && (inventory.ContainsKey(product.id) || inventory.ContainsKey(product.id.Substring(5))))continue;
                    if(product.maxDurability>0 && actor.inventory.Exists(i=>i.definition==product.id && i.count>0))continue;
                    bool replacement=product.id=="item:screwdriver";
                    if(replacement && actor.inventory.Exists(i=>(i.definition is "item:screwdriver" or "screwdriver") && i.count>0))continue;
                    int limit=product.unique || replacement?1:(int)Math.Ceiling(product.stock*stockFactor);
                    bool renewable=!product.unique && (campaign==null || !product.equipment);
                    int? initial=visiting && renewable?(int)product.stock:null;
                    int capacity=initial is int start?HubTradeRecord.Capacity(start,limit,campaign.vendorRefills):limit;
                    int used=replacement || vaccine?0:record?.Used(stockKey,p.Level,limit,renewable,world,initial)??0;
                    if(used>=capacity)continue;
                    decimal floor=product.sell>0?product.sell:.1m*product.price;
                    decimal price=product.fixedPrice?product.price:Math.Max(product.price*factor,floor);
                    int? durability=null;
                    double? weaponCondition=null;
                    if(product.maxDurability>0 || product.weaponSource!=null)
                    {
                        // A shared roll stable across refresh, save, and transfer to the next host.
                        decimal condition=product.worn ? .60m+.25m*(decimal)EquippedArmorProtection.Roll(
                            "vendor-condition",world.worldId,stockKey):1m;
                        if(product.weaponSource!=null)weaponCondition=(double)condition;
                        else durability=(int)Math.Round(product.maxDurability*condition,MidpointRounding.AwayFromZero);
                        price=Math.Ceiling(price*condition);
                    }
                    int cost=Math.Max(1,(int)Math.Round(price,MidpointRounding.AwayFromZero));
                    Add(new Quote{id=product.id,stockKey=stockKey,armorDurability=durability,weaponCondition=weaponCondition,amount=1,caps=cost,used=used,stock=capacity-used,
                        allowed=inventory.GetValueOrDefault(Money)>=cost});
                }
            }
            else if(page==TradePage.Sell)
            {
                foreach(var pair in catalog.valuables)
                {
                    long count=Held(pair.Key);
                    if(count==0)continue;
                    int amount=(int)Math.Min(count,int.MaxValue/pair.Value);
                    Add(new Quote{id=pair.Key,amount=amount,caps=amount*pair.Value,allowed=true});
                }
            }
            else if(page==TradePage.Orders)
            {
                if(visiting)
                {
                    CampaignOrders.List(campaign,actor,Add,station.kind);
                    if(station.kind==CampDialogue.Armourer)
                    {
                        int parts=PowerArmorOrder.Required(campaign);
                        if(parts>0)Add(new Quote{id=PowerArmorLoot.Part,amount=parts,required=parts,
                            allowed=Held(PowerArmorLoot.Part)>=parts});
                    }
                    return result;
                }
                CampaignOrders.List(campaign,actor,Add);
                foreach(var id in Orders)
                {
                    // Free play and old campaigns keep the previous personal hand-in.
                    if(campaign!=null && (id!=GearHunt.Item || campaign.training && campaign.tutorialGears!=null))continue;
                    var (required,rate)=Order(id);
                    int delivered=Delivered(id);
                    if(delivered==required)continue;
                    int amount=id=="item:col1"?required:(int)Math.Min(required-delivered,Held(id));
                    var row=new Quote{id=id,amount=amount,required=required,delivered=delivered,
                        allowed=amount>0 && Held(id)>=amount,caps=rate*amount};
                    if(delivered+amount==required && row.allowed)
                    {
                        if(id=="item:col1"){row.experience=1000;row.points=1;}
                        else if(id=="item:col2"){row.caps+=1000;row.reward="item:repair";row.rewardAmount=1;}
                        else if(id=="item:motiv"){row.caps+=1000;row.reward="item:impgr";row.rewardAmount=10;}
                        else if(Delivered("item:fan")+Delivered("item:lamp")+Delivered("item:kofe")+amount==30)
                        {row.reward="item:strickle";row.rewardAmount=1;}
                    }
                    Add(row);
                }
            }
            return result;
        }

        public static bool TryCommit(WorldState world,ActorState actor,CraftingStation point,RoomLayout room,string key,string operation)
        {
            if(world==null || actor is not {player:true,connected:true,progression:not null} ||
                !Available(point) || !point.Accessible(actor,room) || Array.IndexOf(room.stations,point)<0 ||
                InventoryTransactions.Contains(world,operation) || string.IsNullOrEmpty(key) || key.Length>128)return false;
            if(!key.StartsWith(Prefix,StringComparison.Ordinal) || key.Length<=Prefix.Length+1 || key[Prefix.Length+1]!=':')return false;
            var page=(TradePage)(key[Prefix.Length]-'0');
            if(page is not (TradePage.Buy or TradePage.Sell or TradePage.Orders))return false;
            var quote=Offers(actor,page,world,point).Find(o=>o.key==key);
            if(quote==null || !quote.allowed)return false;
            var p=actor.progression;
            var record=p.trade??new HubTradeRecord();
            if(record.revision==int.MaxValue)return false;
            if(page==TradePage.Orders && quote.quest!=null)
            {
                if(!CampaignOrders.Submit(world.campaign,actor,quote,operation))return false;
                Commit(world,actor,record,operation);
                return true;
            }
            if(page==TradePage.Orders && quote.id==CampaignOrders.PaintKey)
            {
                if(!world.campaign.pending.TryAdd("hub",CampaignOrders.PaintPickup))return false;
                Commit(world,actor,record,operation);
                return true;
            }
            if(page==TradePage.Orders && quote.id==LostPistol.Pistol)
            {
                if(!LostPistol.Submit(world.campaign,actor,operation,quote.amount==0))return false;
                Commit(world,actor,record,operation);
                return true;
            }
            bool buying=page==TradePage.Buy;
            var use=new InventoryUse{id=operation};
            int left=buying?quote.caps:quote.amount;
            string shortId=quote.id.Substring(5);
            foreach(var item in actor.inventory)
            {
                if(buying?!Currency(item.definition):item.definition!=quote.id && item.definition!=shortId)continue;
                int take=Math.Min(left,InventoryAvailability.Count(actor,item));
                if(take<=0)continue;
                use.debits.Add(new ItemDebit{item=item.id,count=take});
                left-=take;
                if(left==0)break;
            }
            if(left!=0)return false;

            // Check all rewards before the journal commits, including XP rollover and bonus skill points.
            CharacterProgression award=null;
            if(quote.experience>0)
            {
                award=new CharacterProgression{experience=p.experience,skillPoints=p.skillPoints,perkPoints=p.perkPoints};
                try
                {
                    award.AwardExperience(quote.experience);
                    award.skillPoints=checked(award.skillPoints+quote.points);
                }
                catch(OverflowException){return false;}
            }
            int credit=buying?quote.amount:quote.caps;
            var result=credit>0?SharedInventory.Create(buying?quote.id:Money,credit):null;
            if(buying && quote.armorDurability.HasValue)result.armorDurability=quote.armorDurability;
            if(buying && quote.weaponCondition is double condition)
                result.weaponState=new WeaponItemState{conditionFraction=condition,rounds=0};
            var bonus=quote.reward==null?null:SharedInventory.Create(quote.reward,quote.rewardAmount);
            if(!InventoryJournal.Exchange(actor,use,result,bonus))return false;
            if(award!=null)
            {
                p.experience=award.experience;
                p.skillPoints=award.skillPoints;
                p.perkPoints=award.perkPoints;
            }
            if(page==TradePage.Orders && quote.id==PowerArmorLoot.Part)PowerArmorOrder.Delivered(world.campaign);
            else if(page==TradePage.Orders)record.delivered[quote.id]=quote.delivered+quote.amount;
            if(buying && quote.id==CampaignPatient.Vaccine)world.campaign.objectives[CampaignPatient.Id].Add(2);
            else if(buying && quote.id!="item:screwdriver")
                record.bought[quote.stockKey]=new HubTradeRecord.Purchase{level=p.Level,count=quote.used+1,
                    supplyWorld=world.campaign!=null?world.worldId:null,supplyNumber=world.campaign?.vendorRefills??0};
            Commit(world,actor,record,operation);
            return true;
        }

        static void Commit(WorldState world,ActorState actor,HubTradeRecord record,string operation)
        {
            record.revision++;
            actor.progression.trade=record;
            actor.revision++;
            world.completedTransactions.Add(operation);
            WorldChanges.Mark(world,actor);
        }
    }
}
