using System;
using System.Globalization;
using System.IO;
using Remains.RoomFormat;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable] public sealed class WorldFactory : ExtensibleState
    {
        public string level;
        public string definition;
        public string contentFingerprint;
        // The kind this factory was created as (FactoryProfile.id). Empty: made before kinds, the main one.
        public string profile;
        // Land.newLoc, configurations 10 and 11. Each visit phase has its own first entrant.
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? residentDifficulty;
        internal static readonly int MaxPiDifficulty=new CharacterProgression {experience=int.MaxValue}.Level-1;
        internal int? PiDifficulty()
        {
            if(level is not ("pi" or "pi_atk"))return null;
            if(residentDifficulty is not int value || value<1 || value>MaxPiDifficulty)
                throw new InvalidDataException($"Стойло Пи, {level}: неверная ступень первого посетителя {residentDifficulty}, ожидалась 1–{MaxPiDifficulty}.");
            return value;
        }
        // Fixed at generation, including for the trials of this region. Unset on pre-campaign layouts.
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? storyLootLimit;
        // Worlds which already generated the ship keep positions in the original Unity grid.
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool expandedSky;
        // Pre-biome saves rolled every zombie as a plant zombie. Keep those IDs and their inventories.
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int zombieBiome;
        // Stored JSON is the source of truth. Reading never rewrites it or discards fields.
        public string layout;
    }

    public static class WorldFactories
    {
        // How far a player can type a number: a reachable range, not a promise of content at every number.
        public const int MaxIndex = 9999;
        private const string Prefix = "factory:";
        public static string Level(int index) => Prefix + index.ToString(CultureInfo.InvariantCulture);
        public static bool TryIndex(string level, out int index)
        {
            index = 0;
            if (level == null || !level.StartsWith(Prefix, StringComparison.Ordinal) ||
                !int.TryParse(level.Substring(Prefix.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out index)) return false;
            return Math.Abs((long)index) <= MaxIndex && Level(index) == level;
        }
        public static bool IsFactoryLevel(string level) => TryIndex(level, out _);
        public const string Sewer="sewer",Stable="stable";
        public static (int width,int depth) Dimensions(string land,bool campaign=false)=>BaseRegion(land) switch
        {
            "plant"=>(4,21),Sewer=>(8,3),Stable=>(4,campaign || Stage(land)>0?6:12),"begin"=>(5,5),"surf"=>(13,3),"nio"=>(6,2),
            "raiders"=>(11,4),"core"=>(6,1),"garages"=>(2,1),"mane"=>(5,5),"mtn"=>(3,9),"canter"=>(8,3),"minst"=>(5,4),"src"=>(1,1),"mbase"=>(5,3),"bunker"=>(6,3),ZebraEncounter.Road=>(1,1),"covert"=>(3,2),"workshop"=>(3,3),"hql"=>(8,2),"post"=>(3,1),"encl"=>(3,8),"comm"=>(4,1),"pi"=>(4,6),"art"=>(11,3),"pi_atk"=>(6,2),"pis"=>(10,8),"thunder"=>(4,3),"grave"=>(3,1),CampRooms.Bar or CampRooms.Storeroom=>(1,1),
            _ when CampArena.IsLevel(land)=>(1,1),
            _=>throw new InvalidDataException("Нет размеров для земли "+land)
        };
        public static bool IsTraining(string level)=>level is "begin" or "surf";
        public static bool IsCampaignMap(string level)=>CampArena.IsLevel(level) || CampRooms.IsAnnex(level) || IsTraining(level) || level is ZebraEncounter.Road or "nio" or "raiders" or "core" or "garages" or "mtn" or "minst" or "src" or "covert" or "workshop" or "hql" or "post" or "comm" or "art" or "pis" or "thunder" or "grave";
        public static bool HasStages(string land)=>land is Sewer or Stable or "mane" or "canter" or "encl";
        private static bool Indexed(string land)=>HasStages(land) || land=="bunker";
        public static string StageLevel(string land,int index)
        {
            if(!Indexed(land) || index<0 || index>MaxIndex)throw new ArgumentOutOfRangeException(nameof(index),land+"/"+index);
            return index==0?land:land+":stage:"+index.ToString(CultureInfo.InvariantCulture);
        }
        public static int Stage(string level)
        {
            int split=level?.IndexOf(":stage:",StringComparison.Ordinal)??-1;
            return split>0 && Indexed(level.Substring(0,split)) && int.TryParse(level.Substring(split+7),
                NumberStyles.None,CultureInfo.InvariantCulture,out int n) && n>0 && n<=MaxIndex &&
                StageLevel(level.Substring(0,split),n)==level?n:0;
        }
        public static string BaseRegion(string level)=>Stage(level)>0?level.Substring(0,level.IndexOf(':')):level;
        public static bool IsRepeatedUnderground(string level)=>Stage(level)>0 && BaseRegion(level) is Sewer or Stable;
        public static string StoryPassage(string parent)=>BaseRegion(parent)==Sewer?"raiders":Stage(parent)==0?null:BaseRegion(parent) switch
        {
            Stable=>"core","mane"=>"mtn","canter"=>"minst","encl"=>"comm",_=>null
        };
        public static bool IsRegion(string level)=>Stage(level)>0 || level is Sewer or Stable or "mane" or "canter" or "mbase" or "bunker" or "encl" or "pi" or "pi_atk" || IsCampaignMap(level);
        public static string LandEntry(string land)=>CampRooms.IsAnnex(land) || CampArena.IsLevel(land)?"rbl":BaseRegion(land)=="bunker"?"bunker":land=="pi"?"stable_pi":land=="pi_atk"?"stable_pi_atk":land=="pis"?"stable_pi_surf":IsCampaignMap(land)?land:"random_"+BaseRegion(land);
        public static bool IsMainLevel(string level)=>IsRegion(level) || IsFactoryLevel(level);
        public static string Land(string level)
        {
            string parent=ParentLevel(level);
            if(BaseRegion(parent)=="bunker")return "mbase";
            if(CampArena.IsLevel(parent))return "prob";
            if(CampRooms.IsAnnex(parent))return "rbl";
            if(parent=="pi_atk")return "pi";
            if(IsRegion(parent))return BaseRegion(parent);
            if(IsFactoryLevel(parent))return "plant";
            throw new InvalidDataException("Нет каталога для уровня "+level);
        }
        private static string SavedLevel(FactoryLayout selection)
        {
            if(selection.Land=="plant")return Level(selection.Index);
            if(Indexed(selection.Land))return StageLevel(selection.Land,selection.Index);
            if(IsRegion(selection.Land) && Stage(selection.Land)==0 && selection.Index==0)return selection.Land;
            throw new InvalidDataException($"Неизвестная земля или индекс: {selection.Land}/{selection.Index}.");
        }
        // Interiors derive from the saved parent. They are never selectable factory numbers.
        public static string ParentLevel(string level)
        {
            int split=level?.IndexOf(":back:",StringComparison.Ordinal)??-1;
            if(split<0)split=level?.IndexOf(":trial:",StringComparison.Ordinal)??-1;
            if(split<0)split=level?.IndexOf(":exit:",StringComparison.Ordinal)??-1;
            if(split<0)return level;
            string parent=level.Substring(0,split);
            return IsMainLevel(parent)?parent:level;
        }
        // Free play keeps one layout per region and the old path through the Stable.
        public static string ExitDestination(string room,bool campaign)
        {
            if(campaign && IsPlantExit(room) && !IsResearchExit(room))return null;
            var parent=ParentLevel(room);
            return !campaign && parent==Sewer?Stable:!campaign && parent==Stable?"hub":NextRegion(parent);
        }
        public static string NextRegion(string parent)=>parent switch
        {
            "factory:0"=>Sewer,
            _ when HasStages(BaseRegion(parent)) && Stage(parent)<MaxIndex=>StageLevel(BaseRegion(parent),Stage(parent)+1),
            _=>null
        };
        public static string ExitRoom(string parent,FactoryLayout layout,FactoryCell cell)
        {
            if(cell.Role!=FactoryCellRole.Exit || NextRegion(parent)==null && StoryPassage(parent)==null)return null;
            bool boundary=BaseRegion(parent) switch
            {
                Sewer=>cell.X==layout.Width-1,
                "mane" or "canter" or "encl"=>cell.Y==0,
                _=>cell.Y==layout.Depth-1
            };
            if(!boundary)return null;
            return FormattableString.Invariant($"{parent}:exit:{cell.X},{cell.Y}");
        }
        // The campaign links both exits without regenerating the shared factory or replacing an occupied room.
        const string ResearchSuffix=":nio";
        public static bool IsPlantExit(string level)=>level?.StartsWith("factory:0:exit:",StringComparison.Ordinal)==true;
        public static bool IsResearchExit(string level)=>IsPlantExit(level) && level.EndsWith(ResearchSuffix,StringComparison.Ordinal);
        public static string ResearchExit(string exit)=>IsPlantExit(exit) && !IsResearchExit(exit)
            ?exit+ResearchSuffix:throw new ArgumentException("Ожидался обычный выход основного завода: "+exit);
        public static string ExitOrigin(string level)=>IsResearchExit(level)?level.Substring(0,level.Length-ResearchSuffix.Length):level;
        public static string InteriorParent(string level)=>IsResearchExit(level)?ExitOrigin(level):ParentLevel(level);
        public static string ExitPassage(string level)=>IsResearchExit(level)?"nio":StoryPassage(ParentLevel(level));
        public static bool IsExitRoom(string level)=>level!=null && level.StartsWith(ParentLevel(level)+":exit:",StringComparison.Ordinal);
        public static ulong Seed(WorldState world) => unchecked((ulong)(long)world.seed);

        public static bool RequiresCreation(WorldState world,string level)
        {
            if(!IsMainLevel(level) || Find(world,level)!=null) return false;
            WorldRooms.Definition(world,"hub"); // validate saved room bindings before deciding
            // Schema-1 factory:0 implicitly names the prototype. An explicit authored
            // binding also names an existing location, even without a generated layout.
            // NewGameWorld creates its generated factory:0 explicitly, before travel.
            return level!=Level(0) && !world.rooms.Exists(room=>room.level==level);
        }

        // GameData.land @biom used by Location.randomCid. Maps without @biom use the plant distribution.
        static int ZombieBiome(string level)=>BaseRegion(level) switch
        {
            Sewer=>1,Stable=>2,"mane" or "mtn"=>3,"mbase" or "bunker"=>4,
            "canter" or "minst"=>5,"encl"=>6,"pi"=>10,"pi_atk" or "pis" or "thunder"=>11,_=>0
        };

        // Explicit creation only. Loading an old world must never call this as a missing-data fallback.
        public static WorldFactory Add(WorldState world, FactoryLayout selection, string definition, string contentFingerprint, string profile = null)
        {
            if (world == null || selection == null) throw new ArgumentNullException(world == null ? nameof(world) : nameof(selection));
            string level = SavedLevel(selection);
            if(world.campaign==null && selection.Land is Sewer or Stable && selection.Index!=0)
                throw new InvalidDataException($"Участок {level} недоступен в свободной игре.");
            if (Find(world, level) != null) throw new InvalidOperationException($"Мир {world.worldId}: завод {level} уже имеет сохранённую раскладку.");
            // The room binding and its stored factory must describe the same level. Never replace
            // a legacy authored factory as an implicit migration.
            WorldRooms.Definition(world,"hub"); // validates all existing bindings
            var binding=world.rooms.Find(room=>room.level==level);
            if(binding!=null && binding.definition!=definition)
                throw new InvalidDataException($"Мир {world.worldId}: {level} уже связан с {binding.definition}; замена сохранённой локации запрещена.");
            var record = new WorldFactory { level = level, definition = definition, contentFingerprint = contentFingerprint, profile = profile, layout = selection.Write() };
            if(world.campaign!=null)record.zombieBiome=ZombieBiome(level);
            Read(world, record, definition, contentFingerprint);
            if(binding==null) world.rooms.Add(new WorldRoom{level=level,definition=definition});
            world.factories.Add(record);
            return record;
        }

        public static WorldFactory Find(WorldState world, string level)
        {
            if (world?.factories == null) throw new InvalidDataException($"Мир {world?.worldId}: отсутствует список заводов.");
            WorldFactory result = null;
            var levels = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var factory in world.factories)
            {
                if (factory == null || string.IsNullOrWhiteSpace(factory.level) || !levels.Add(factory.level))
                    throw new InvalidDataException($"Мир {world.worldId}: пустой или повторный завод {factory?.level}.");
                if (factory.level == level) result = factory;
            }
            return result;
        }

        public static FactoryLayout Require(WorldState world, string level, string definition, string contentFingerprint)
        {
            var record = Find(world, level) ?? throw new InvalidDataException($"Мир {world.worldId}: нет сохранённой раскладки {level}; автоматическая генерация при загрузке запрещена.");
            if(WorldRooms.Definition(world,level)!=record.definition)
                throw new InvalidDataException($"Мир {world.worldId}: привязка локации {level} не совпадает с определением завода {record.definition}.");
            return Read(world, record, definition, contentFingerprint);
        }

        private static FactoryLayout Read(WorldState world, WorldFactory record, string definition, string contentFingerprint)
        {
            if (string.IsNullOrWhiteSpace(definition) || string.IsNullOrWhiteSpace(contentFingerprint) ||
                record.definition != definition || string.IsNullOrWhiteSpace(record.layout))
                throw new InvalidDataException($"Мир {world.worldId}, завод {record.level}: определение не совпадает с сохранением.");
            if(record.zombieBiome!=0 && (world.campaign==null || record.zombieBiome!=ZombieBiome(record.level)))
                throw new InvalidDataException($"Мир {world.worldId}, локация {record.level}: неверный биом гулей {record.zombieBiome}.");
            // Changed content does not lock a world out (user 2026-11-05): its saved layout stays, the session's version window
            // shows the difference, and the record takes the current version. A room gone from the catalog still fails below.
            if (record.contentFingerprint != contentFingerprint)
            {
                UnityEngine.Debug.LogWarning($"Мир {world.worldId}, завод {record.level}: контент изменился после сохранения ({record.contentFingerprint} → {contentFingerprint}); мир загружается с сохранённой раскладкой.");
                record.contentFingerprint = contentFingerprint;
            }
            var selection = FactoryLayoutReader.Read(record.layout, $"Мир {world.worldId}, завод {record.level}");
            if (record.level != SavedLevel(selection) || selection.Seed != Seed(world) ||
                selection.GeneratorVersion < FactoryLayoutGenerator.OldestStoredVersion || selection.GeneratorVersion > FactoryLayoutGenerator.GeneratorVersion)
                throw new InvalidDataException($"Мир {world.worldId}, завод {record.level}: номер, seed или версия генератора раскладки не совпадает (index={selection.Index}, seed={selection.Seed}, generator={selection.GeneratorVersion}).");
            return selection;
        }
    }
}
