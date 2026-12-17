using System;
using System.Collections.Generic;
using Remains.Serialization;

namespace Remains.Domain
{
    public enum WallBlockDamageResult
    {
        InvalidContact,
        Duplicate,
        BelowThreshold,
        AlreadyDestroyed,
        Damaged,
        Destroyed
    }

    [Serializable]
    public sealed class WallBlockState : ExtensibleState
    {
        public int version = 1;
        public string id;
        public string level;
        public float maxHealth;
        public float health;
        public float damageThreshold;
        public long revision;
        public List<string> appliedAttacks = new();

        public bool Destroyed => health == 0;

        public static void ValidateWorld(WorldState world)
        {
            if (world.wallBlocks == null)
                throw new InvalidOperationException($"Нет списка разрушаемых блоков мира {world.worldId}.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var block in world.wallBlocks)
            {
                if (block == null)
                    throw new InvalidOperationException($"Пустая запись разрушаемого блока мира {world.worldId}.");
                block.Validate();
                if (!ids.Add(block.id))
                    throw new InvalidOperationException($"Повтор ID разрушаемого блока {block.id} в мире {world.worldId}.");
            }
        }

        public void Validate()
        {
            if (version != 1 || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(level) ||
                !float.IsFinite(maxHealth) || maxHealth <= 0 ||
                !float.IsFinite(health) || health < 0 || health > maxHealth ||
                !float.IsFinite(damageThreshold) || damageThreshold < 0 ||
                revision < 0 || appliedAttacks == null)
                throw new InvalidOperationException($"Некорректное состояние блока: id={id}, уровень={level}, версия={version}, прочность={health}/{maxHealth}, порог={damageThreshold}, ревизия={revision}.");

            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string attackId in appliedAttacks)
                if (string.IsNullOrWhiteSpace(attackId) || !unique.Add(attackId))
                    throw new InvalidOperationException($"Некорректный журнал попаданий по блоку {level}/{id}: атака={attackId}.");
        }

        // The authority passes a verified contact and the damage from weapon data.
        public WallBlockDamageResult ApplyContact(string attackId, float damage)
        {
            Validate();
            if (string.IsNullOrWhiteSpace(attackId) || !float.IsFinite(damage) || damage <= 0)
                return WallBlockDamageResult.InvalidContact;
            if (appliedAttacks.Contains(attackId))
                return WallBlockDamageResult.Duplicate;
            if (Destroyed)
                return WallBlockDamageResult.AlreadyDestroyed;
            if (damage < damageThreshold)
                return WallBlockDamageResult.BelowThreshold;
            if (revision == long.MaxValue)
                throw new InvalidOperationException($"Исчерпан счётчик ревизий блока {level}/{id}.");

            appliedAttacks.Add(attackId);
            health = Math.Max(0, health - damage);
            revision++;
            return Destroyed ? WallBlockDamageResult.Destroyed : WallBlockDamageResult.Damaged;
        }
    }
}
