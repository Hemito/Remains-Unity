using Remains.Content;

namespace Remains.Domain
{
    internal static class CampaignStorm
    {
        public const string Quest="storyStorm",Battle="storyFbattle";
        public const string PersonalRoom="pi:back:1,1";

        public static string Pending(CampaignState state,string level)
        {
            if(level=="pi" && state.conversations.Contains("dialMen1") && !state.completed.Contains("storyHome"))return "dialMen2";
            if(level=="src" && state.completed.Contains(Quest) && !state.objectives.ContainsKey(Battle))return "dialStorm6";
            return null;
        }

        public static bool CanEnter(CampaignState state,string dialogue)=>dialogue switch
        {
            "dialMen1"=>state.conversations.Contains("dialWat3"),
            "roomLP"=>state.completed.Contains("storyHome"),
            "dialStorm1"=>state.objectives.ContainsKey(Quest),
            "dialStorm2"=>state.Done(Quest,1),
            "dialStorm3"=>state.Done(Quest,3),
            "dialStorm4" or "dialStorm5"=>state.Done(Quest,4),
            _=>false
        };

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog,out int xp)
        {
            xp=0;
            switch(dialogue)
            {
                case "dialMen2":
                    state.objectives["storyHome"].Add(6);
                    state.completed.Add("storyHome");
                    xp=catalog.quests["storyHome"].xp;
                    state.objectives.TryAdd(Quest,new());
                    break;
                case "dialStorm6":
                    state.objectives.TryAdd(Battle,new());
                    break;
                default:
                    if(!CanEnter(state,dialogue))return false;
                    switch(dialogue)
                    {
                        case "dialStorm1":state.objectives[Quest].Add(1);break;
                        case "dialStorm2":state.objectives[Quest].Add(2);break;
                        case "dialStorm3":state.objectives[Quest].Add(4);break;
                        case "dialStorm5":
                            state.objectives[Quest].Add(5);
                            state.completed.Add(Quest);
                            xp=catalog.quests[Quest].xp;
                            break;
                    }
                    break;
            }
            return true;
        }

        // The conversation is shared but the warren needs a potion on each participant.
        // A late join or re-entry must not replenish an item that has since been given away.
        public static void EnterFort(WorldState world,ActorState member)
        {
            if(member is {player:true,connected:true,level:"art"} && world.campaign?.conversations.Contains("dialStorm2")==true)
                SupplyPotion(world,member);
        }

        private static void SupplyPotion(WorldState world,ActorState member)
        {
            var recipients=world.campaign.fortPotionRecipients??=new();
            if(recipients.Contains(member.id))return;
            if(!member.inventory.Exists(stack=>stack.definition==RatForm.Item && stack.count>0))
            {
                InventoryStacks.Add(member,SharedInventory.Create(RatForm.Item,1));
                member.revision++;
                WorldChanges.Mark(world,member);
            }
            recipients.Add(member.id);
        }

        // Called once by the host after it accepts a conversation. Never debit a teammate's inventory.
        public static void Apply(WorldState world,ActorState reader,string dialogue)
        {
            if(dialogue=="dialStorm3")
            {
                int count=0;
                foreach(var field in world.doors)
                {
                    if(field.level!="art" || field.campaignKey!="fortRocks2")continue;
                    TrialSwitch.SetOpen(world,field,true,0);
                    count++;
                }
                if(count!=3)UnityEngine.Debug.LogWarning($"Кампания {world.worldId}, fortRocks2: ожидалось три поля артиллерии, найдено {count}.");
                return;
            }
            if(dialogue=="dialStorm2")
            {
                SupplyPotion(world,reader);
                return;
            }
            if(dialogue=="dialMen2")
            {
                foreach(string id in new[]{"item:kogit","item:amul_al","item:blackbook"})
                    if(InventoryJournal.Count(reader,id)>0 && !InventoryJournal.Consume(reader,id,1))
                        UnityEngine.Debug.LogWarning($"Кампания {world.worldId}, dialMen2: не удалось передать Наставнику {id} от {reader.id}.");
            }
            else return;
            reader.revision++;
            WorldChanges.Mark(world,reader);
        }
    }
}
