using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class ContainerState : PropState
    {
        public const string PrototypeId="container:prototype";
        public ContainerState() {id=PrototypeId;definition="mcrate1";x=-1.5f;mass=25;width=height=1.2f;anchorHeight=0;}
        public List<ItemStack> items=new();
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool trialSealed;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public AwaySafe retreat;
        public int lockLevel, mineLevel;
        public bool? signalTrap;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public WallBlockState shell;
        public bool AlarmArmed=>mineLevel>0 && signalTrap==true;
        public string lootGenerationVersion, lootCategory;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string perkLootVersion;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int inspectionExperience;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? lockAttempts;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? hackAttemptsRemaining;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public float? lockHealth;
        public ContainerAppearanceState appearance=new(); // Missing legacy JSON fields remain explicitly version 0.
        public float presentationAngle;
        public bool presentationMirrored;
        public string presentationItem; // Loose item: its actual icon, not a physical box definition.
        public Dictionary<string,string> itemAliases=new();
    }
    public static class ContainerAccess
    {
        private static readonly ILootRule defaults=new NearbyLootRule();
        public static bool VisibleTo(ActorState actor,ItemStack item,InventorySource source=null)
            => !NpcPost.Keeps(source?.Body,item) && !CampaignArmory.Issued(item.id) && (item.requiredLootItem==null || actor!=null &&
                (actor.progression?.installedModules.Contains(item.requiredLootItem)==true ||
                    InventoryJournal.Count(actor,item.requiredLootItem)>0)) &&
                (item.requiredLootPerk==null || actor?.progression!=null &&
                actor.progression.perks.TryGetValue(item.requiredLootPerk,out int rank) &&
                rank>=Math.Max(1,item.requiredLootPerkRank));
        public static string Rejection(ActorState actor,InventorySource container,ILootRule rule=null)
        {
            if(actor==null) return "Подбор недоступен: персонаж отсутствует.";
            if(container==null || container.Part is ContainerState {trialSealed:true}) return "Контейнер больше недоступен.";
            return (rule??defaults).AccessRejection(new LootAccessContext(actor,container));
        }
        public static string ClaimRejection(ActorState actor,InventorySource container,ItemStack item,ILootRule rule=null,int quantity=0)
        {
            string reason=Rejection(actor,container,rule);
            if(reason!=null) return reason;
            if(item==null || item.count<=0 || !VisibleTo(actor,item,container)) return "Этот предмет уже забрали.";
            if(quantity<0 || quantity>item.count) return "Указанное количество недоступно. Обновите выбор.";
            return (rule??defaults).ClaimRejection(new LootClaimContext(new LootAccessContext(actor,container),item,quantity));
        }
        public static bool Accessible(ActorState actor,InventorySource source,ILootRule loot,IDepositRule deposit)
            =>actor!=null && source!=null && source.Part is not ContainerState {trialSealed:true} && (Rejection(actor,source,loot)==null || (deposit!=null && deposit.AccessRejection(new LootAccessContext(actor,source))==null));
        public static InventorySource Nearest(WorldState world,ActorState actor,ILootRule rule=null,IDepositRule depositRule=null)
        {
            if(world==null || actor==null) return null;
            InventorySource nearest=null;float distance=float.PositiveInfinity;
            foreach(var container in InventorySource.All(world))
            {
                if(!Accessible(actor,container,rule,depositRule)) continue;
                float next=Vector2.Distance(actor.Position,container.Position);
                if(next>distance) continue;
                distance=next;nearest=container;
            }
            return nearest;
        }
    }
}
