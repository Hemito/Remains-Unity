using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;
using Remains.Domain;

namespace Remains.Content
{
    // Explicit generation during world preparation. No actor-specific modifiers are sampled.
    public static partial class FactoryContainerLoot
    {
        public const string Version="source-baseline-v1";

        // Interact.as: the additional 20% roll needs both land.rnd and loc.prob == null.
        internal static bool CanRaiseLock(string level)
        {
            if(level==null || level.Contains(":trial:",StringComparison.Ordinal))return false;
            string parent=WorldFactories.ParentLevel(level);
            return WorldFactories.IsMainLevel(parent) && !WorldFactories.IsCampaignMap(parent);
        }

        // Resolve once, at the first wear event. Existing saves keep their remaining
        // integrity, including zero, without rebuilding inventories or rolling loot.
        public static float MechanicalIntegrity(ContainerState box)
        {
            if(box.lockHealth.HasValue)return box.lockHealth.Value;
            if(box.lootGenerationVersion!=Version)return LockSkillRules.DefaultIntegrity;
            if(box.extensions==null || !box.extensions.TryGetValue("sourceObjectType",out var type) ||
                type.Type!=JTokenType.String || string.IsNullOrWhiteSpace((string)type))
                throw new InvalidOperationException($"Нет исходного типа контейнера {box.level}/{box.id} для прочности замка.");
            var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot") ??
                throw new InvalidOperationException($"Нет каталога контейнеров для замка {box.level}/{box.id}, тип {type}.");
            box.extensions.TryGetValue("sourcePlacementParameters",out var parameters);
            string value=(string)((parameters as JObject)?["lockhp"]) ??
                (string)catalog.DefinitionXml((string)type).Attribute("lockhp");
            if(value==null)return LockSkillRules.DefaultIntegrity;
            if(!float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float integrity) ||
                !float.IsFinite(integrity) || integrity<=0)
                throw new FormatException($"Некорректная прочность замка {box.level}/{box.id}, тип {type}, lockhp={value}.");
            return integrity;
        }

        public static void RestoreLegacyLockTypes(WorldState world,Action preserveSource)
        {
            FactoryLootCatalog catalog=null;
            var changes=new List<(ContainerState container,int kind)>();
            var signals=new List<(ContainerState container,bool signal)>();
            foreach(var container in world.containers)
            {
                bool needLock=container.lockLevel>0 && container.extensions?.ContainsKey("sourceLockType")!=true;
                bool needSignal=container.mineLevel>0 && !container.signalTrap.HasValue;
                if(container.lootGenerationVersion!=Version || container.appearance?.opened==true || !(needLock || needSignal)) continue;
                if(container.extensions==null || !container.extensions.TryGetValue("sourceObjectType",out var type) ||
                   type.Type!=JTokenType.String || !container.extensions.TryGetValue("sourcePlacementParameters",out var rawPlacement) ||
                   rawPlacement is not JObject placement)
                {
                    UnityEngine.Debug.LogWarning($"Не восстановлен тип замка: нет исходной расстановки, world={world.worldId}, container={container.id}.");
                    continue;
                }
                catalog??=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot") ??
                    throw new InvalidOperationException("Нет каталога для восстановления типов заводских замков.");
                var definition=catalog.DefinitionXml((string)type);
                if(needSignal) signals.Add((container,IsSignal(world,container.id,definition,(string)placement["minetip"])));
                if(!needLock) continue;
                int kind=placement.TryGetValue("locktip",out var supplied)
                    ? int.Parse((string)supplied,CultureInfo.InvariantCulture)
                    : (int)Number(definition,"locktip",LockSkillRules.Mechanical);
                changes.Add((container,kind));
            }
            if(changes.Count==0 && signals.Count==0) return;
            preserveSource?.Invoke();
            foreach(var entry in signals)
            {
                entry.container.signalTrap=entry.signal;
                WorldChanges.Mark(world,entry.container);
            }
            foreach(var change in changes)
            {
                change.container.extensions["sourceLockType"]=change.kind;
                WorldChanges.Mark(world,change.container);
            }
            world.revision++;
        }

        public static ActorState PrepareTrashEncounter(WorldState world,ContainerState container,ActorState viewer)
        {
            if(container.lootCategory!="trash") return null;
            var random=new Stream(world.worldId+"|"+world.seed+"|"+container.id+"|trash-encounter-v1");
            if(random.Next()>=.25) return null;
            string type=random.Next()<.6?"tarakan":"rat";
            string placementId="trash-encounter:"+container.id;
            return CreateEncounter(world,container,viewer,type,placementId);
        }

        public static ActorState[] PrepareEncounters(WorldState world,ContainerState container,ActorState viewer)
        {
            var trash=PrepareTrashEncounter(world,container,viewer);
            if(trash!=null)return new[]{trash};
            if(container.extensions==null || !container.extensions.TryGetValue("factoryEncounter",out var token))
                return Array.Empty<ActorState>();
            string type=(string)token;
            int count=container.lootCategory=="safe"?4:1;
            var actors=new ActorState[count];
            for(int i=0;i<count;i++)
                actors[i]=CreateEncounter(world,container,viewer,type,"box-encounter:"+container.id+":"+i);
            return actors;
        }

        private static ActorState CreateEncounter(WorldState world,ContainerState container,ActorState viewer,string type,string placementId)
        {
            if(world.Find(container.level+":"+placementId)!=null)
                throw new InvalidOperationException($"Повтор встречи в контейнере: world={world.worldId}, container={container.id}.");
            var entry=CreatureCatalog.Load().Require(type);
            if(entry.spawn==null)
                throw new InvalidOperationException($"Не настроено появление существа из контейнера: container={container.id}, type={type}.");
            return entry.spawn.Create(new TrainingPlacement
            {
                id=placementId,type=type,x=container.x,y=container.y-container.anchorHeight,
                facing=viewer.x<container.x?-1:1
            },container.level);
        }

        public static ContainerState Generate(FactoryLootCatalog catalog,WorldState world,FactoryPlacedObject placement,
            FactoryContainerDefinition definition,int factoryIndex,Dictionary<string,int> limits,Remains.Presentation.InventoryArtwork artwork,string level=null,int? piDifficulty=null)
        {
            var xml=catalog.DefinitionXml(definition.id);var random=new Stream(world.worldId+"|"+world.seed+"|"+placement.Id+"|"+Version);
            double U()=>random.Next();
            var attributes=placement.Source.Params;
            string category=attributes.TryGetValue("cont",out var specified)?specified:(string)xml.Attribute("cont");
            // A number is an alternative, not a difficulty step (world-structure): only the depth raises the loot.
            double difficulty=piDifficulty??FactoryEnemyScaling.Difficulty(level,placement.Room.Cell.Floor,catalog.baseDifficulty,catalog.depthDifficulty);
            var state=new ContainerState {id=placement.Id,level=level};
            // The caller supplies physical placement fields; generation owns only inventory/security.
            state.lootCategory=category;state.lootGenerationVersion=Version;
            var usage=new JObject();state.extensions=new Dictionary<string,JToken> { ["factoryLootLimitUsage"]=usage,
                ["sourceLocationDifficulty"]=difficulty,["sourceObjectType"]=definition.id,
                ["sourcePlacementParameters"]=JObject.FromObject(attributes) };
            int lockTip=(int)Number(xml,"locktip",1);
            if(attributes.TryGetValue("locktip",out var tip))lockTip=int.Parse(tip,CultureInfo.InvariantCulture);
            double low=Number(xml,"low",0);
            int GenerateLock(XElement rule)
            {
                double baseLock=Number(rule,"lock",0);int value=0;
                if(rule.Attribute("lock")!=null)
                {
                    if(rule.Attribute("lockch")==null||U()<Number(rule,"lockch",1))
                        value=LockSkillRules.RolledDifficulty(baseLock,lockTip,difficulty,U());
                    if(U()<baseLock-Math.Floor(baseLock))value++;
                }
                return value;
            }
            int GenerateMine(XElement rule)
            {
                if(rule.Attribute("mine")==null)return 0;
                double mine=Number(rule,"mine",0);
                int value=rule.Attribute("minech")!=null?
                    U()<Number(rule,"minech",1)?(int)Math.Floor(U()*(mine+U()*difficulty/4+1)):0:
                    (int)Math.Floor(mine+U()*difficulty/4);
                if(value>=2&&U()<.25)value--;
                return value;
            }
            state.lockLevel=GenerateLock(xml);state.mineLevel=GenerateMine(xml);
            var parameters=new XElement("placement",attributes.Select(pair=>new XAttribute(pair.Key,pair.Value)));
            if(parameters.Attribute("lock")!=null)
            {
                double explicitLock=Number(parameters,"lock",0);
                if(explicitLock!=Math.Floor(explicitLock))throw new NotSupportedException("Не поддержана дробная явная сложность замка: "+placement.Id);
                state.lockLevel=(int)explicitLock;low=0;
                if(Number(parameters,"lock",0)==0){state.lockLevel=0;state.mineLevel=0;}
            }
            if(parameters.Attribute("mine")!=null)state.mineLevel=(int)Number(parameters,"mine",0);
            if(state.lockLevel<100)
            {
                if(lockTip is 1 or 2)
                {
                    if(low>0&&U()<low)state.lockLevel=(int)Math.Ceiling(state.lockLevel*.5);
                    state.lockLevel=Math.Min(24,state.lockLevel);
                    if(state.lockLevel>0 && low<=0 && CanRaiseLock(level) && U()<.2)state.lockLevel+=2+(int)(U()*2);
                }
                else state.lockLevel=Math.Min(7,state.lockLevel);
            }
            state.mineLevel=Math.Min(7,state.mineLevel);
            if(state.mineLevel>0) state.signalTrap=IsSignal(world,state.id,xml,(string)parameters.Attribute("minetip"));
            int tier=(int)Number(parameters,"locklevel",0);
            if((lockTip is 1 or 2)&&tier==0&&state.lockLevel>2)tier=Math.Min(5,(int)Math.Floor(U()*(state.lockLevel-2)/3.2+.5));
            state.extensions["sourceLockTier"]=tier;
            state.extensions["sourceLockType"]=lockTip;
            if(category=="empty")return state; // Source returns before processing authored items.
            int rewardDifficulty=(lockTip is 1 or 2?state.lockLevel+tier*2:state.lockLevel*3)+state.mineLevel*2;
            int sourceExperience=(int?)xml.Attribute("xp")??0;
            if(sourceExperience>0 && rewardDifficulty>0)
                state.inspectionExperience=checked(sourceExperience*(rewardDifficulty+1));
            var Emit=CreateEmitter(catalog,world,state,factoryIndex,limits,artwork,U,difficulty,usage);
            foreach(var authored in placement.Source.Items)
            {
                if(!authored.TryGetValue("id",out string id))throw new NotSupportedException("Не задан исходный ID вложенного предмета: "+placement.Id);
                int amount=authored.TryGetValue("kol",out string text)?int.Parse(text,CultureInfo.InvariantCulture):1;
                Emit(new FactoryLootRequest("",id,amount),authored.ContainsKey("imp")?2:1,null);
            }
            // Generated factory rooms have no original authored safe-ambush proof metadata.
            if(category=="safe"&&U()<.05)state.extensions["factoryEncounter"]="bloat0";
            double prize=xml.Attribute("prize")!=null?state.lockLevel+(lockTip is 1 or 2?tier*2:state.lockLevel*2)+state.mineLevel*2:50;
            FactoryLootRules.Generate(category,difficulty,WorldFactories.BaseRegion(WorldFactories.ParentLevel(level))==WorldFactories.Stable?2:1,prize,U,request=>Emit(request,0,null),reason=>throw new NotSupportedException(reason),
                type=>state.extensions["factoryEncounter"]=type,
                id=>world.actors.Any(player=>player.player && player.connected &&
                    player.inventory.Any(i=>i.count>0 && i.definition==OriginalWeaponIds.Runtime(id,1))),
                placement.Room.Template.Options.TryGetValue("items",out var roomItems)?roomItems:null,
                level==null?null:WorldFactories.BaseRegion(WorldFactories.ParentLevel(level)));
            // Separate stream: utility additions do not perturb original loot rolls or refill saved containers.
            var utilityRandom=new Stream(world.worldId+"|"+world.seed+"|"+placement.Id+"|utility-lights-v1");
            LightToolLootRules.Generate(category,utilityRandom.Next,(id,count)=>
            {
                if(!artwork.TryGet(id,out _))UnityEngine.Debug.LogWarning("Нет графики светового лута: "+id+", container="+placement.Id);
                var item=SharedInventory.Create(id,count);
                item.id="loot:"+Hash(world.worldId+"|"+placement.Id+"|utility-lights-v1|"+id);
                state.items.Add(item);
            });
            GenerateBonus(catalog,world,state,factoryIndex,limits,artwork,difficulty,usage);
            AddFortuneCurrency(state);
            state.perkLootVersion=BonusVersion;
            return state;
        }
        private static void AddFortuneCurrency(ContainerState state)
        {
            int baseCount=state.items.Count;
            for(int index=0;index<baseCount;index++)
            {
                var original=state.items[index];
                if(original.requiredLootPerk!=null ||
                    original.extensions==null || !original.extensions.TryGetValue("sourceDefinition",out var source) ||
                    (string)source is not ("item:money" or "item:bit")) continue;
                for(int rank=1;rank<=2;rank++)
                {
                    int count=ProgressionCatalog.Original.FortuneCurrencyBonus((string)source,original.count,rank);
                    if(count==0) continue;
                    var bonus=original.Copy();
                    bonus.id="loot:"+Hash(original.id+"|fortune|"+rank);
                    bonus.count=count;bonus.requiredLootPerk="fortune";bonus.requiredLootPerkRank=rank;
                    state.items.Add(bonus);
                }
            }
        }
        private const string BonusVersion="perk-loot-v1";

        public static bool InstallMissingBonus(WorldState world,ContainerState state)
        {
            if(state.perkLootVersion!=null || state.lootGenerationVersion!=Version ||
               state.lootCategory is not ("ammo" or "expl" or "bigexpl" or "wbattle" or "wbig" or "instr" or "instr2" or "trash"))
                return false;
            // The marker is enough when an intermediate development save still contains its generated bonus.
            if(state.items.Any(item=>item.requiredLootPerk!=null) || world.pendingGrants.Any(grant=>
                grant.containerId==state.id && grant.item?.requiredLootPerk!=null))
            {
                state.perkLootVersion=BonusVersion;
                return true;
            }
            if(!WorldFactories.TryIndex(WorldFactories.ParentLevel(state.level),out int factoryIndex) && !WorldFactories.IsRegion(WorldFactories.ParentLevel(state.level)) ||
               state.extensions==null || !state.extensions.TryGetValue("sourceLocationDifficulty",out var difficultyToken) ||
               !state.extensions.TryGetValue("factoryLootLimitUsage",out var usageToken) || usageToken is not JObject recordedUsage)
                throw new InvalidOperationException($"Нет исходных данных установки бонусной добычи: world={world.worldId}, container={state.id}.");
            var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot") ??
                throw new InvalidOperationException("Нет каталога исходного лута завода.");
            catalog.Prepare();
            var staged=new ContainerState {id=state.id,level=state.level,lootCategory=state.lootCategory};
            var usage=(JObject)recordedUsage.DeepClone();
            var limits=new Dictionary<string,int>(world.factoryLootLimits,StringComparer.Ordinal);
            GenerateBonus(catalog,world,staged,factoryIndex,limits,new Remains.Presentation.InventoryArtwork(),(double)difficultyToken,usage);
            state.items.AddRange(staged.items);
            state.extensions["factoryLootLimitUsage"]=usage;
            world.factoryLootLimits=limits;
            state.perkLootVersion=BonusVersion;
            return true;
        }

        // LandAct.gameStage comes from the land, not floor difficulty or the repeat index.
        // Rooms inside a level use their host land. A missing stage in 1.04 means no stage filter.
        internal static int Stage(FactoryLootCatalog catalog,string level)
        {
            string parent=WorldFactories.ParentLevel(level);
            if(parent==null || WorldFactories.IsFactoryLevel(parent))return catalog.gameStage;
            return WorldFactories.LandEntry(parent) switch
            {
                "begin" or "rbl"=>1,
                "surf" or "nio"=>2,
                "raiders"=>3,
                "random_sewer"=>4,
                "random_stable"=>5,
                "core" or "garages"=>6,
                "random_mane"=>7,
                "mtn" or "way"=>8,
                "random_canter" or "minst"=>9,
                "random_mbase" or "bunker" or "workshop" or "hql"=>10,
                "post" or "random_encl" or "comm"=>11,
                "art" or "stable_pi_atk" or "stable_pi_surf" or "thunder"=>12,
                "covert" or "src" or "stable_pi" or "grave"=>0,
                _=>throw new InvalidOperationException("Не задан этап доступности добычи для уровня "+level)
            };
        }
        internal static string RuntimeAmmo(XElement source,string id)=>
            (string)source.Attribute("base")==id && WeaponCatalog.All.Any(value=>value.ammo==id)?id:null;

        private static Func<FactoryLootRequest,int,string,bool> CreateEmitter(FactoryLootCatalog catalog,WorldState world,
            ContainerState state,int factoryIndex,Dictionary<string,int> limits,Remains.Presentation.InventoryArtwork artwork,
            Func<double> U,double difficulty,JObject usage)
        {
            string category=state.lootCategory;
            string parent=WorldFactories.ParentLevel(state.level);
            int stage=Stage(catalog,state.level);
            int bonusOrdinal=0;
            string Select(FactoryLootRequest request)
            {
                string id=request.sourceId;
                if(request.pool=="weapon")
                {
                    int worth=int.TryParse(id,out int value)?value:-100;
                    if(worth>0)id=catalog.Select("weapon",Math.Max(1,1+difficulty/4+U()*2-1),worth,U,stage);
                    if(string.IsNullOrEmpty(id))id=catalog.Select("weapon",Math.Max(1,1+difficulty/4+U()*2-1),-100,U,stage);
                    if(string.IsNullOrEmpty(id))id=catalog.Select("weapon",-100,-100,U,stage);
                }
                if(string.IsNullOrEmpty(id))
                {
                    double level=request.pool is "e" or "uniq"?1+difficulty/4:difficulty/2;
                    id=catalog.Select(request.pool,Math.Max(1,level+U()*2-1),-100,U,stage)??catalog.Select(request.pool,-100,-100,U,stage);
                }
                return id;
            }
            bool Emit(FactoryLootRequest request,int important=0,string perk=null)
            {
                string id=Select(request);
                if(id==null)
                {
                    UnityEngine.Debug.LogWarning($"Исходный выбор лута не дал предмета: world={world.worldId}, category={category}, pool={request.pool}, difficulty={difficulty}, stage={stage}, container={state.id}. Попытка пропущена без подстановки.");
                    return false;
                }
                int grade=0;int split=id.IndexOf('^');if(split>=0){grade=int.Parse(id.Substring(split+1),CultureInfo.InvariantCulture);id=id.Substring(0,split);}
                var source=catalog.ItemXml(id);bool weapon=source.Name.LocalName=="weapon";
                string key=(weapon?"weapon:":"item:")+id;
                int count=weapon?1:request.count<0?(int)Number(source,"kol",1):request.count;
                if(count<=0)return true;
                string limit=(string)source.Attribute("limit");
                if(important==0&&!string.IsNullOrEmpty(limit))
                {
                    if(perk!=null) limit="perk:"+perk+"|"+limit;
                    // Each number farms its own limits; the main factory keeps the keys its saves already hold.
                    if(WorldFactories.IsRegion(parent))limit+="@"+parent;
                    else if(factoryIndex!=0) limit+="@"+factoryIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    int used=limits.TryGetValue(limit,out int previous)?previous:0;
                    // Bibliographic volumes use the original first visitor limit. Preserve other established farm pools.
                    int allowance=3;
                    if(id=="book_cm" && world.campaign!=null)
                    {
                        var region=WorldFactories.Find(world,parent);
                        if(region?.storyLootLimit is int recorded)allowance=recorded;
                        else UnityEngine.Debug.LogWarning($"Книги, мир {world.worldId}, {parent}, шкаф {state.id}: нет лимита первого посещения. Применён прежний лимит {allowance}.");
                    }
                    double cap=allowance*Number(source,"mlim",1);
                    if(used>=cap||source.Attribute("maxlim")!=null&&used>=Number(source,"maxlim",0))return false;
                    limits[limit]=used+1;usage[limit]=(int?)usage[limit]+1??1;
                }
                string runtime=weapon?OriginalWeaponIds.HandMade(id,grade):null;
                if(!weapon&&id=="grenade")runtime="grenade";
                bool workingAmmo=!weapon && RuntimeAmmo(source,id)!=null;
                ItemStack item;
                if(runtime!=null)
                {
                    item=SharedInventory.Create(runtime,runtime=="grenade"?count:1);
                    if(runtime!="grenade")item.weaponState=new WeaponItemState {rounds=0};
                }
                else item=workingAmmo?SharedInventory.Create(id,count):catalog.source.CreateFormalItem(key,grade,count);
                // An original weapon connected from the export is working: its magazine starts empty, as above.
                if(runtime==null && weapon && ExportedWeaponItems.Working(item.definition)) item.weaponState=InitialWeaponState(item.definition);
                if(!artwork.TryGet(item.definition,out _))
                    UnityEngine.Debug.LogWarning($"Не подготовлена графика предмета, лут сохранён: source={key}, container={state.id}.");
                // World-unique: a character carries its items into other worlds of the same seed, where the same
                // placement would otherwise generate the same IDs and reject the factory install (2026-10-14).
                int ordinal=perk==null?state.items.Count:bonusOrdinal++;
                item.id="loot:"+Hash(world.worldId+"|"+state.id+"|"+(perk==null?Version:BonusVersion)+"|"+ordinal+"|"+item.definition);
                if((!workingAmmo&&runtime!="grenade")||important>0)item.extensions=new Dictionary<string,JToken> {["sourceDefinition"]=key,["sourceGrade"]=grade};
                if(important>0)item.extensions["sourceImportant"]=important;
                if(weapon)item.extensions["sourceConditionFraction"]=request.count==0?.05+.15*U():request.count==1?.6+.25*U():1;
                item.weaponState?.InitializeCondition(item);
                item.requiredLootPerk=perk;
                state.items.Add(item);return true;
            }
            return Emit;
        }

        private static void GenerateBonus(FactoryLootCatalog catalog,WorldState world,ContainerState state,
            int factoryIndex,Dictionary<string,int> limits,Remains.Presentation.InventoryArtwork artwork,double difficulty,JObject usage)
        {
            var random=new Stream(world.worldId+"|"+world.seed+"|"+state.id+"|"+BonusVersion);
            double U()=>random.Next();
            string category=state.lootCategory;
            var Emit=CreateEmitter(catalog,world,state,factoryIndex,limits,artwork,U,difficulty,usage);
            void Bonus(string perk,double probability,string pool,string id=null)
            {
                if(probability>=1 || U()<probability) Emit(new FactoryLootRequest(pool,id,-1),0,perk);
            }
            switch(category)
            {
                case "ammo": Bonus("freel",.7,"a");break;
                case "expl": case "bigexpl": Bonus("freel",.5,"e");break;
                case "wbattle": case "wbig":
                    Bonus("freel",.5,"a");
                    Bonus("sparepart",category=="wbattle"?.1:.5,"compa","intel_comp");
                    break;
                case "instr": case "instr2":
                    Bonus("sparepart",category=="instr"?.85:.75,"compa");
                    Bonus("sparepart",category=="instr"?.7:.4,"compw");
                    Bonus("sparepart",.1,"compe");
                    if(category=="instr") Bonus("sparepart",.1,"compe");
                    Bonus("sparepart",.5,"compa");
                    break;
                case "trash":
                    Bonus("sparepart",1,"stuff");
                    Bonus("sparepart",1,"stuff");
                    break;
            }
        }

        public static WeaponItemState InitialWeaponState(string definition)
        {
            var weapon=WeaponCatalog.Get(definition);
            return new WeaponItemState {rounds=weapon.rechargeSeconds>0?weapon.magazineSize:0};
        }
        private static double Number(XElement xml,string key,double absent)
        =>xml.Attribute(key) is XAttribute value?double.Parse(value.Value,CultureInfo.InvariantCulture):absent;
        private static string Hash(string value)
        {using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
        private static bool IsSignal(WorldState world,string id,XElement definition,string placementType)
        {
            string type=placementType??(string)definition.Attribute("minetip");
            if(type!=null) return int.Parse(type,CultureInfo.InvariantCulture)==6;
            return (string)definition.Attribute("inter")!="3" && new Stream(world.worldId+"|"+world.seed+"|"+id+"|signal-v1").Next()<.4;
        }

        internal sealed class Stream
        {
            private ulong state;
            public Stream(string key){using var sha=SHA256.Create();var bytes=sha.ComputeHash(Encoding.UTF8.GetBytes(key));state=BitConverter.ToUInt64(bytes,0)|1;}
            public double Next(){state^=state<<13;state^=state>>7;state^=state<<17;return (state>>11)*(1.0/9007199254740992.0);}
        }
    }
}
