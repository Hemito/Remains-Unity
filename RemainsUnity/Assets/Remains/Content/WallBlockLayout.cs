using System;
using System.Globalization;
using System.Linq;
using Remains.Domain;

namespace Remains.Content
{
    public sealed class WallBlockLayout
    {
        private readonly RoomWallBlock[] blocks;
        public string Level { get; }
        public string Patch { get; }

        private WallBlockLayout(string level, RoomWallBlock[] blocks, int contentVersion)
        {
            if (string.IsNullOrWhiteSpace(level))
                throw new ArgumentException("Для разрушаемых блоков нужен ID уровня.", nameof(level));
            Level = level;
            Patch = level + ":wall-blocks:v" + contentVersion.ToString(CultureInfo.InvariantCulture);
            this.blocks = blocks;
        }

        public static WallBlockLayout Read(RoomAuthoring room, string level)
        {
            var blocks = room.ReadWallBlocks(out int contentVersion);
            return blocks.Length == 0 ? null : new WallBlockLayout(level, blocks, contentVersion);
        }

        internal bool NeedsInstall(WorldState world)
        {
            if (!world.contentPatches.Contains(Patch)) return true;

            var saved = world.wallBlocks.Where(block => block.level == Level)
                .ToDictionary(block => block.id, StringComparer.Ordinal);
            foreach (var authored in blocks)
            {
                string id = authored.WorldId(Level);
                if (!saved.ContainsKey(id))
                    throw new InvalidOperationException($"Установленная версия {Patch} не содержит блока {id} в мире {world.worldId}.");
            }
            return false;
        }

        internal void Install(WorldState world)
        {
            if (!NeedsInstall(world))
                return;

            var ids = blocks.Select(block => block.WorldId(Level)).ToArray();
            ContentEntityIds.Preflight(world, ids.Select(id => new ContentEntityIdentity(ContentEntityKind.WallBlock, id)), Patch);
            var saved = world.wallBlocks.ToDictionary(block => block.id, StringComparer.Ordinal);
            for (int i = 0; i < blocks.Length; i++)
            {
                var authored = blocks[i];
                if (saved.TryGetValue(ids[i], out var existing))
                {
                    if (existing.level != Level)
                        throw new InvalidOperationException($"Блок {existing.id} принадлежит уровню {existing.level}, ожидается {Level}.");
                    continue;
                }

                world.wallBlocks.Add(new WallBlockState
                {
                    id = ids[i],
                    level = Level,
                    maxHealth = authored.maxHealth,
                    health = authored.maxHealth,
                    damageThreshold = authored.damageThreshold
                });
            }
            world.revision = checked(world.revision + 1);
            world.contentPatches.Add(Patch);
        }
    }
}
