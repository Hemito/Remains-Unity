using Remains.Content;

namespace Remains.Domain
{
    internal static class CampaignKeys
    {
        public const string Cellar="key_rar",CellarItem="item:"+Cellar;
        public const string Ultra="core:back:1:3,0:bossultraF1";
        public const string UltraSafe="core:back:1:3,0:4Y7vxJfQOkwhDJ1X";
        public const string UltraCase="core:back:1:3,0:fFTaMffo7jkxO7q5";
        public const string CatacombDoor="core:4,0:mRXgJ1C5205C0NK2";
        public const string CatacombDrop=CreatureDeathLootIds.DropPrefix+CreatureDeathLootIds.ItemPrefix+Ultra+":key_cat";
        public const string MoonSafe=CampaignProgress.AlicornHall+":2,0:8piN5LnHAb4EVNtO";
        public const string CrystalSafe=CampaignProgress.AlicornHall+":2,0:W72UgCG6Mq5Vp9JE";
        public const string MinistrySafe=CampaignProgress.MinistryHall+":4,2:kQ9fnDw3Uv3iM65w";
        public const string MinistryCase=CampaignProgress.MinistryHall+":4,2:3q2LQXR4a5i1tU3H";
        public static string Drop(string actor,string key)=>CreatureDeathLootIds.DropPrefix+CreatureDeathLootIds.ItemPrefix+actor+":"+key;
        // Already defeated bosses in previous saves still have their items in the body inventory.
        public static bool FromBoss(string source,string actor,string key)=>source==Drop(actor,key) || source==InventorySource.BodyId(actor);
        public const string Chief="nio:back:1:0,0:bossraiderF1";
        public const string ChiefSafe="nio:back:1:0,0:OSehhC9BtlRssy5z";
        public const string RaidersCase="raiders:9,1:Yk6tp3mYhZm39aYI";
        public const string EnclaveTerminal="comm:3,0:tGxCu66hMubvlMYb";
        public const string EnclaveWeapon="comm:3,0:xkzfLaC63Vimdox8";
        internal static readonly string[] EnclaveBoxes={"comm:3,0:CNR9dyCS9g2TabFo","comm:3,0:eOEYWnDmj0Ni6MsO",
            "comm:3,0:g2bCnF2RwXDvse8Q",EnclaveWeapon,"comm:3,0:hjvmhM7Yrer7IX6Z"};
        public static bool EnclaveAccess(WorldState world)=>world.campaign?.conversations.Contains("dialEncl4")==true;

        // GameData commStory2 grants the key to the party. Locks clear independently of the loot they protect.
        public static void UnlockDepot(WorldState world)
        {
            if(!EnclaveAccess(world))return;
            CampaignProgress.UnlockDoors(world,"comm","key_encl");
            foreach(string id in EnclaveBoxes)OpenSafe(world,id);
        }

        public static bool Safe(string id,string key)=>key=="key_encl" && System.Array.IndexOf(EnclaveBoxes,id)>=0 || (id,key) is
            (RaidersCase,"key_raiders") or (MoonSafe or CrystalSafe,"key_gruz") or (MinistrySafe or MinistryCase,"key_necr") or
            (UltraSafe or UltraCase,"key_cat") or (ChiefSafe,"key_sewer") or (CampaignProgress.DocumentsSafe,"key_zebra");

        public static bool Door(string level,string key)=>(level,key) is
            ("nio","key_sewer") or ("minst","key_necr") or ("hql","key_zebra") or ("comm","key_encl");

        // AllData gives door3 a guaranteed lock. The auxiliary door2 in nio rolls
        // lockch=0.8 with a second 0.5 chance from the fractional base lock=1.5.
        public static bool Locked(FactoryPlacedObject marker,ulong seed)
        {
            if(marker.Source.Params.TryGetValue("lock",out var value))return value!="0";
            if(marker.Source.Type=="remains:obj:door3")return true;
            if(marker.Source.Type!="remains:obj:door2")
                throw new System.FormatException("Неизвестный тип сюжетной двери "+marker.Id);
            var random=new FactoryContainerLoot.Stream(seed.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+marker.Id+"|key-v1");
            return random.Next()<.8 || random.Next()<.5;
        }

        public static void Collect(WorldState world,string source,string definition)
        {
            if(definition=="item:key_raiders" && FromBoss(source,CampaignCaptives.Overseer,"key_raiders"))
            {
                world.campaign.raiderKey=true;
                UnlockRaidersCase(world);
            }
            if(definition=="item:key_gruz" && FromBoss(source,CampaignProgress.AlicornBoss,"key_gruz"))
            {
                OpenSafe(world,MoonSafe);
                OpenSafe(world,CrystalSafe);
            }
            if(definition=="item:key_necr" && FromBoss(source,CampaignProgress.Mchavi,"key_necr"))
            {
                CampaignProgress.UnlockDoors(world,"minst","key_necr");
                OpenSafe(world,MinistrySafe);
                OpenSafe(world,MinistryCase);
            }
            if(definition=="item:key_cat" && source==CatacombDrop)
            {
                world.campaign.catacombKey=true;
                OpenSafe(world,UltraSafe);
                OpenSafe(world,UltraCase);
            }
            if(definition=="item:key_sewer" && source==InventorySource.BodyId(Chief))
            {
                CampaignProgress.CollectSecurityKey(world);
                OpenSafe(world,ChiefSafe);
            }
            if(definition=="item:key_zebra" && source==InventorySource.BodyId(CampaignProgress.Centurion))
            {
                CampaignProgress.UnlockDoors(world,"hql","key_zebra");
                OpenSafe(world,CampaignProgress.DocumentsSafe);
            }
        }

        internal static void UnlockRaidersCase(WorldState world)=>OpenSafe(world,RaidersCase);

        private static void OpenSafe(WorldState world,string id)
        {
            var safe=world.containers.Find(c=>c.id==id);
            if(safe==null)
            {
                // Older saves can have the chief without his optional safe. Never respawn its contents.
                UnityEngine.Debug.LogWarning($"Кампания {world.worldId}, нет сейфа {id} при получении ключа.");
                return;
            }
            if(safe.lockLevel==0)return;
            safe.lockLevel=0;
            WorldChanges.Mark(world,safe);
        }
    }
}
