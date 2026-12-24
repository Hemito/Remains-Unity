using System.IO;
using Remains.Content;

namespace Remains.Domain
{
    internal static class LostPistol
    {
        public const string Id="retPistol",Offer="vendor_weapon_quest1",Report="vendor_weapon_quest2";
        public const string TextId="weapon:wquest1",Pistol=TextId+":grade:0";
        public static void Validate(CampaignCatalog catalog)
        {
            if(!catalog.quests.TryGetValue(Id,out var task) || !task.side || task.report!=CampDialogue.Gunsmith ||
                task.land!="random_mane" || task.landLevel!=15 || task.end!=Report || !catalog.conversations.ContainsKey(Offer) || task.steps.Length!=2 ||
                task.steps[0] is not {number:1,count:1,consume:true,collect:"wquest1"} || task.steps[1].number!=2 ||
                task.rewards.Length!=2 || task.rewards[0] is not {key:"weapon:psc",count:1,grade:1} ||
                task.rewards[1] is not {key:"item:p50mg",count:50} || task.xp!=0)
                throw new InvalidDataException("Проверьте данные поручения оружейника "+Id);
        }

        public static HubTrade.Quote Order(CampaignState state,ActorState player)
        {
            if(state==null || state.completed.Contains(Id) || state.pending.ContainsKey("hub") ||
                !CampaignOrders.LandAvailable(state,player,CampaignCatalog.Load().quests[Id]))
                return null;
            bool start=!state.conversations.Contains(Offer);
            return new HubTrade.Quote {id=Pistol,amount=start?0:1,required=1,allowed=start || Find(player)!=null};
        }

        static ItemStack Find(ActorState player)=>player.inventory.Find(item=>item.definition==Pistol &&
            item.weaponState!=null && InventoryAvailability.Count(player,item)==1);

        public static void Found(CampaignState state,string definition)
        {
            if(definition==Pistol && state!=null && state.objectives.TryGetValue(Id,out var steps) && !steps.Contains(1))
                steps.Add(1);
        }

        public static bool Submit(CampaignState state,ActorState actor,string operation,bool start)
        {
            if(start)
            {
                state.pending.Add("hub",Offer);
                return true;
            }
            var gun=Find(actor);
            if(gun==null || !state.objectives.ContainsKey(Id))return false;
            var rewards=CampaignCatalog.Load().quests[Id].rewards;
            var pistol=SharedInventory.Create(rewards[0].key+":grade:"+rewards[0].grade,1);
            pistol.weaponState=new WeaponItemState{conditionFraction=1,rounds=0};
            var ammo=SharedInventory.Create(rewards[1].key,rewards[1].count);
            var def=WeaponCatalog.Get(Pistol);
            var magazine=gun.weaponState;
            if(magazine.rounds<0 || magazine.rounds>def.magazineSize || !AmmoVariants.Matches(magazine.SelectedVariant,def.ammo))
                return false;
            var refund=magazine.rounds>0?SharedInventory.Create(magazine.SelectedVariant??def.ammo,magazine.rounds):null;
            var use=new InventoryUse{id=operation};
            use.debits.Add(new ItemDebit{item=gun.id,count=1});
            if(!InventoryJournal.Exchange(actor,use,pistol,ammo,refund))return false;
            WeaponInventory.ClearConsumedSelection(actor,gun.id);
            actor.weaponShortcuts.RemoveAll(slot=>slot.item==gun.id);
            Found(state,Pistol);
            state.pending.Add("hub",Report);
            return true;
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog)
        {
            if(dialogue==Offer)return state.objectives.TryAdd(Id,new());
            if(dialogue!=Report || !state.Done(Id,1) || state.completed.Contains(Id))return false;
            state.objectives[Id].Add(2);
            state.completed.Add(Id);
            state.reputation+=catalog.quests[Id].reputation;
            return true;
        }
    }
}
