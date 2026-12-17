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
        public static (int width,int depth) Dimensions(string land)=>land switch
        {
            "plant"=>(4,21),Sewer=>(8,3),Stable=>(4,12),
            _=>throw new InvalidDataException("Нет размеров для земли "+land)
        };
        public static bool IsRegion(string level)=>level is Sewer or Stable;
        public static bool IsMainLevel(string level)=>IsRegion(level) || IsFactoryLevel(level);
        public static string Land(string level)
        {
            string parent=ParentLevel(level);
            if(IsRegion(parent))return parent;
            if(IsFactoryLevel(parent))return "plant";
            throw new InvalidDataException("Нет каталога для уровня "+level);
        }
        private static string SavedLevel(FactoryLayout selection)
        {
            if(selection.Land=="plant")return Level(selection.Index);
            if(IsRegion(selection.Land) && selection.Index==0)return selection.Land;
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
        public static string NextRegion(string parent)=>parent switch
        {
            "factory:0"=>Sewer,Sewer=>Stable,Stable=>"hub",_=>null
        };
        public static string ExitRoom(string parent,FactoryLayout layout,FactoryCell cell)
        {
            if(NextRegion(parent)==null || cell.Role!=FactoryCellRole.Exit ||
                (parent==Sewer?cell.X!=layout.Width-1:cell.Y!=layout.Depth-1))return null;
            return FormattableString.Invariant($"{parent}:exit:{cell.X},{cell.Y}");
        }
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

        // Explicit creation only. Loading an old world must never call this as a missing-data fallback.
        public static WorldFactory Add(WorldState world, FactoryLayout selection, string definition, string contentFingerprint, string profile = null)
        {
            if (world == null || selection == null) throw new ArgumentNullException(world == null ? nameof(world) : nameof(selection));
            string level = SavedLevel(selection);
            if (Find(world, level) != null) throw new InvalidOperationException($"Мир {world.worldId}: завод {level} уже имеет сохранённую раскладку.");
            // The room binding and its stored factory must describe the same level. Never replace
            // a legacy authored factory as an implicit migration.
            WorldRooms.Definition(world,"hub"); // validates all existing bindings
            var binding=world.rooms.Find(room=>room.level==level);
            if(binding!=null && binding.definition!=definition)
                throw new InvalidDataException($"Мир {world.worldId}: {level} уже связан с {binding.definition}; замена сохранённой локации запрещена.");
            var record = new WorldFactory { level = level, definition = definition, contentFingerprint = contentFingerprint, profile = profile, layout = selection.Write() };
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
