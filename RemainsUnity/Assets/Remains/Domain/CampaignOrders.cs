using System;
using System.IO;
using System.Collections.Generic;
using Remains.Content;

namespace Remains.Domain
{
    // A report requires the whole set on one actor. Paid deliveries can be split across the party.
    internal static class CampaignOrders
    {
        public const string SapperQuest="findProArmor",SapperArmor="armor.sapper";
        public const string SapperOffer="vendor_armor_quest1",SapperReport="vendor_armor_quest2";
        public const string DataQuest="collectData",DataOffer="vendor_mech_quest2",DataReport="vendor_mech_quest3";
        public const string BlasterReport="vendor_weapon_quest3";

        public const string Paints="collectPaintsC",PaintPickup="vendor_armor_paint",PaintKey="item:key_tumba";

        public static bool PaintAvailable(CampaignState state)=>state.paintKeyReady && state.completed.Contains(Paints) &&
            !state.conversations.Contains(PaintPickup);

        // Only called by the server after a successful, non-repeatable dialogue transaction.
        public static void GrantPickup(WorldState world,ActorState actor,string dialogue)
        {
            string key=dialogue switch{PaintPickup=>PaintKey,RangerOrders.Pickup=>"armor.encl",_=>null};
            if(key==null)return;
            InventoryStacks.Add(actor,CreateReward(new CampaignCatalog.Reward{key=key,count=1}));
            actor.revision++;
            WorldChanges.Mark(world,actor);
        }

        public const string BooksReport="vendor_mage_quest2";
        public const string BooksOffer="vendor_mage_quest1",ToolsOffer="vendor_mech_quest1",DrinksOffer="vendor_bar_quest1";
        public static bool Dialogue(string id)=>AutoDocRepair.Dialogue(id) || id is PaintPickup or RangerOrders.Offer or RangerOrders.Report or DataOffer or DataReport or CampaignHunts.AntOffer or SapperOffer or SapperReport or BlasterReport or BooksReport or BooksOffer or ToolsOffer or DrinksOffer or CryoTrial.Offer or CryoTrial.Report;

        public static void Validate(string id,CampaignCatalog.Quest task)
        {
            if((task.land==null?task.landLevel!=0:task.landLevel<=0) ||
                (task.skill==null?task.skillPoints!=0:task.skill is not ("explosives" or "science") || task.skillPoints is <1 or >20) ||
                task.land is not (null or "raiders" or "random_stable" or "random_mane" or "bunker") ||
                task.end is not (null or RangerOrders.Report or DataReport or SapperReport or BlasterReport or BooksReport) ||
                task.begin is not (null or RangerOrders.Offer or DataOffer or SapperOffer or BooksOffer or ToolsOffer or DrinksOffer) || task.xp!=0 ||
                task.rewards==null || !task.delivery && (task.steps.Length<2 || task.steps[^1].collect!=null || task.rewards.Length==0 && id!=RangerOrders.Suit))
                throw new InvalidDataException("Проверьте ограничения поручения "+id);
            if(task.visit!=null && (task.visit!="data" || id!=DataQuest || task.steps.Length!=5 ||
                task.steps[0].collect!=null || task.deposits is not {Length:1} || task.begin!=DataOffer || task.end!=DataReport))
                throw new InvalidDataException("Проверьте этап обнаружения хранилища "+id);
            var ids=new HashSet<string>();
            int lines=task.steps.Length-(task.steps[^1].collect==null?1:0);
            if(lines==0)throw new InvalidDataException("Заказ без предметов "+id);
            for(int i=task.visit==null?0:1;i<lines;i++)
            {
                var step=task.steps[i];
                if(string.IsNullOrEmpty(step.collect) || step.count<=0 || !ids.Add(step.collect) ||
                    task.delivery && (!step.consume || step.pay<0 || step.pay==0 && task.steps[^1].collect!=null) || step.weapon && (step.consume || step.count!=1))
                    throw new InvalidDataException("Неизвестный предмет или способ сдачи "+id+" / "+step.number);
                ExportedContentCatalog.Load().Require((step.weapon?"weapon:":"item:")+step.collect);
            }
        }

        static bool Unlocked(CampaignState state,string land)=>land switch
        {
            null=>true,
            "bunker"=>state.conversations.Contains("dialRanger6"),
            "raiders"=>state.Done("storyStable",1),
            "random_stable"=>state.Done("storyStable",2),
            "random_mane"=>state.Done("storyMane",1),
            _=>throw new InvalidDataException("Неизвестный регион поручения "+land)
        };

        public static void ObserveData(CampaignState state,string definition)
        {
            if(state==null || !state.objectives.TryGetValue(DataQuest,out var steps) || state.completed.Contains(DataQuest))return;
            int number=definition switch {"item:bdpass"=>2,"item:mod_hacker"=>3,_=>0};
            if(number!=0 && !steps.Contains(number))steps.Add(number);
        }

        public static string Definition(CampaignCatalog.Step step)=>
            step.weapon?"weapon:"+step.collect+":grade:0":"item:"+step.collect;

        public static int Available(ActorState actor,CampaignCatalog.Step step,InventoryUse use=null,int given=0)
        {
            int need=step.count-given;
            string id=Definition(step);
            if(need==0)return 0;
            if(step.optional && !step.consume && actor.progression?.installedModules.Contains(id)==true)return need;
            foreach(var item in actor.inventory)
            {
                if(item.definition!=id && (step.weapon || item.definition!=step.collect) ||
                    step.weapon && item.weaponState==null)continue;
                int count=Math.Min(need,InventoryAvailability.Count(actor,item));
                if(count<=0)continue;
                if(step.consume && use!=null)use.debits.Add(new ItemDebit{item=item.id,count=count});
                need-=count;
                if(need==0)break;
            }
            return step.count-given-need;
        }

        public static int Given(CampaignState state,string id,CampaignCatalog.Step step)
        {
            if(state.Done(id,step.number))return step.count;
            if(state.deliveries==null || !state.deliveries.TryGetValue(id,out var lines) ||
                !lines.TryGetValue(step.number,out int count))return 0;
            if(step.pay<=0 || count<=0 || count>=step.count)
                throw new InvalidDataException($"Неверная частичная сдача {id}, этап {step.number}, количество {count}");
            return count;
        }

        internal static bool Grant(ActorState actor,string operation,CampaignCatalog.Reward[] items)=>
            items==null || items.Length==0 || InventoryJournal.ExchangeMany(actor,new InventoryUse{id=operation},
                Array.ConvertAll(items,CreateReward),proofOnly:true);

        internal static bool Accept(CampaignState state,ActorState actor,string id,CampaignCatalog.Quest task,string operation)
        {
            if(state.objectives.ContainsKey(id) || !Prerequisite(state,task) || !Grant(actor,operation,task.deposits))return false;
            state.objectives.Add(id,new());
            return true;
        }

        static bool Prerequisite(CampaignState state,CampaignCatalog.Quest task)=>
            task.requiredQuest==null || state.completed.Contains(task.requiredQuest);

        static string Location(CampaignCatalog.Quest task)=>CraftingStation.VendorLevel(task.report)??"hub";

        // PipPage.checkQuest accepts either map access or the land's difficulty as a character level.
        internal static bool LandAvailable(CampaignState state,ActorState actor,CampaignCatalog.Quest task)=>
            Unlocked(state,task.land) || (actor.progression?.Level??0)>=task.landLevel;

        internal static string Vendor(CampaignCatalog.Quest task)=>CraftingStation.VendorLevel(task.report)!=null?task.report:null;

        public static void List(CampaignState state,ActorState actor,Action<HubTrade.Quote> add,string vendor=null)
        {
            string level=CraftingStation.VendorLevel(vendor)??"hub";
            if(state==null || state.pending.ContainsKey(level) || CampaignMeeting.Find(state,level)!=null)return;
            if(vendor==CampDialogue.Armourer && PaintAvailable(state) && actor.progression.Level>=20)
                add(new HubTrade.Quote{id=PaintKey,allowed=true});
            foreach(var (id,task) in CampaignCatalog.Load().quests)
            {
                if(Vendor(task)!=vendor || !Prerequisite(state,task))continue;
                if(id==LostPistol.Id)
                {
                    if(LostPistol.Order(state,actor) is {} gun)add(gun);
                    continue;
                }
                if(id==AutoDocRepair.Id && !state.completed.Contains(id))add(AutoDocRepair.Quote(state));
                if(!task.collection && task.hunt==null && id!=CryoTrial.Id || state.completed.Contains(id))continue;
                if(!LandAvailable(state,actor,task))continue;
                if(task.skill!=null && (actor.progression?.SkillPointsIn(task.skill)??0)<task.skillPoints)continue;
                bool active=state.objectives.ContainsKey(id);
                if(id==CryoTrial.Id)
                {
                    add(CryoTrial.Quote(state,task,active));
                    continue;
                }
                if(task.hunt!=null)
                {
                    add(CampaignHunts.Quote(state,id,task,active));
                    continue;
                }
                var item=Array.Find(task.steps,s=>s.collect!=null && !s.optional);
                var row=new HubTrade.Quote{quest=id,id=Definition(item),amount=active?1:0};
                int readyTotal=0;
                if(task.visit!=null)
                {
                    row.required++;
                    if(state.Done(id,1))readyTotal=row.delivered=1;
                }
                foreach(var step in task.steps)
                {
                    if(step.collect==null || step.optional)continue;
                    row.required+=step.count;
                    int given=Given(state,id,step);
                    int ready=Available(actor,step,null,given);
                    readyTotal+=ready+given;
                    row.delivered+=task.delivery?given:ready;
                    if(task.delivery)
                    {
                        row.deliveryKey+=$":{given}.{ready}";
                        row.caps=checked(row.caps+ready*step.pay);
                    }
                }
                row.allowed=!active || task.delivery && row.caps>0 || readyTotal==row.required;
                add(row);
            }
        }

        public static bool Submit(CampaignState state,ActorState actor,HubTrade.Quote row,string operation)
        {
            string id=row.quest;
            var task=CampaignCatalog.Load().quests[id];
            if(CampaignMeeting.Find(state,Location(task))!=null)return false;
            if(id==CryoTrial.Id)return CryoTrial.Submit(state,actor,task,operation,row.amount==0);
            if(id==AutoDocRepair.Id)return AutoDocRepair.Submit(state,actor,operation,row.amount==0);
            if(task.hunt!=null)return CampaignHunts.Submit(state,actor,id,task,operation,row.amount==0);
            if(row.amount==0)
            {
                if(!Accept(state,actor,id,task,operation))return false;
                if(task.begin!=null)state.pending.Add(Location(task),task.begin);
                return true;
            }
            if(!state.objectives.TryGetValue(id,out var steps))return false;
            if(task.delivery)return Deliver(state,actor,id,task,operation,row.caps);
            if(task.visit==null?steps.Count!=0:!steps.Contains(1) || steps.Contains(task.steps[^2].number))return false;
            var use=new InventoryUse{id=operation};
            foreach(var step in task.steps)
                if(step.collect!=null && !step.optional && Available(actor,step,use)!=step.count)return false;
            var rewards=Array.ConvertAll(task.rewards,CreateReward);
            if(!InventoryJournal.ExchangeMany(actor,use,rewards,proofOnly:use.debits.Count==0))return false;
            foreach(var step in task.steps)
                if(step.collect!=null && !steps.Contains(step.number) && (!step.optional || Available(actor,step)==step.count))
                    steps.Add(step.number);
            if(task.end!=null)state.pending.Add(Location(task),task.end);
            else Complete(state,id,task);
            return true;
        }

        // PipPageVend performs chGive on all outstanding items with one click, then chReport.
        static bool Deliver(CampaignState state,ActorState actor,string id,CampaignCatalog.Quest task,string operation,int price)
        {
            var use=new InventoryUse{id=operation};
            var changes=new List<(CampaignCatalog.Step step,int total)>();
            int pay=0;
            bool complete=true;
            foreach(var step in task.steps)
            {
                if(step.collect==null)continue;
                int given=Given(state,id,step);
                // del without give is part of the final report. Keep rare gems until the set is complete.
                int take=Available(actor,step,step.pay>0?use:null,given);
                complete&=given+take==step.count;
                if(take==0 || step.pay==0)continue;
                changes.Add((step,given+take));
                pay=checked(pay+take*step.pay);
            }
            if(pay!=price || !complete && pay<=0)return false;
            if(complete)
                foreach(var step in task.steps)
                    if(step.collect!=null && step.pay==0)
                    {
                        if(Available(actor,step,use)!=step.count)return false;
                        changes.Add((step,step.count));
                    }
            var rewards=new List<ItemStack>();
            if(pay>0)rewards.Add(SharedInventory.Create("item:money",pay));
            if(complete)
                foreach(var reward in task.rewards)
                    rewards.Add(CreateReward(reward));
            if(!InventoryJournal.ExchangeMany(actor,use,rewards.ToArray()))return false;
            state.deliveries??=new();
            if(!state.deliveries.TryGetValue(id,out var partials))state.deliveries[id]=partials=new();
            foreach(var (step,total) in changes)
            {
                if(total==step.count)
                {
                    state.objectives[id].Add(step.number);
                    partials.Remove(step.number);
                }
                else partials[step.number]=total;
            }
            if(partials.Count==0)state.deliveries.Remove(id);
            if(complete)
            {
                if(task.end!=null)state.pending.Add(Location(task),task.end);
                else Complete(state,id,task);
            }
            return true;
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog)
        {
            if(!Dialogue(dialogue))return false;
            if(dialogue is CryoTrial.Offer or CryoTrial.Report)return CryoTrial.Finish(state,dialogue,catalog);
            if(AutoDocRepair.Dialogue(dialogue))return AutoDocRepair.Finish(state,dialogue,catalog);
            if(dialogue==CampaignHunts.AntOffer)return state.objectives.ContainsKey(CampaignHunts.Ants);
            foreach(var (id,task) in catalog.quests)
            {
                if(task.collection && task.begin==dialogue && state.objectives.TryGetValue(id,out var initial))
                    return (initial.Count==0 || task.visit!=null && !initial.Contains(task.steps[^2].number)) && !state.completed.Contains(id);
                if(!task.collection || task.end!=dialogue || state.completed.Contains(id) ||
                    !state.objectives.TryGetValue(id,out var steps))continue;
                if(Array.Exists(task.steps,s=>s!=task.steps[^1] && !s.optional && !steps.Contains(s.number)))continue;
                Complete(state,id,task);
                return true;
            }
            return false;
        }

        internal static ItemStack CreateReward(CampaignCatalog.Reward reward)
        {
            var item=SharedInventory.Create(reward.Definition,reward.count);
            if(reward.key.StartsWith("armor.",StringComparison.Ordinal))
                item.armorDurability=ArmorProtectionCatalog.Current.Get(reward.key).MaximumDurability;
            else if(reward.key.StartsWith("weapon:",StringComparison.Ordinal))
            {
                // Item.as uses kol=1 for 60–85% condition. Draw once on the authoritative hand-in.
                double fraction=reward.worn ? .60+.25*EquippedArmorProtection.Roll("quest-condition",item.id,item.definition) : 1;
                item.weaponState=new WeaponItemState{conditionFraction=fraction,rounds=0};
            }
            return item;
        }

        internal static void Complete(CampaignState state,string id,CampaignCatalog.Quest task)
        {
            if(task.steps[^1].collect==null)state.objectives[id].Add(task.steps[^1].number);
            state.completed.Add(id);
            state.reputation+=task.reputation;
        }
    }
}
