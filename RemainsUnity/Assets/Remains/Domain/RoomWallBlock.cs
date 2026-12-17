using System;
using System.Collections.Generic;
using UnityEngine;

namespace Remains.Domain
{
    [Serializable]
    public sealed class RoomWallBlock
    {
        [InspectorName("Локальный ID блока")] public string id;
        [InspectorName("Левая граница, м")] public float x;
        [InspectorName("Нижняя граница, м")] public float y;
        [InspectorName("Ширина, м")] public float width;
        [InspectorName("Высота, м")] public float height;
        [InspectorName("Ключ оформления")] public string texture;
        [InspectorName("Начальная прочность")] public float maxHealth;
        [InspectorName("Минимальный урон попадания")] public float damageThreshold;

        public string WorldId(string level) => level + ":wall-block:" + id;

        public static void ValidateLayout(RoomLayout layout)
        {
            if (layout.wallBlocks == null)
                throw new InvalidOperationException($"Нет списка разрушаемых блоков комнаты {layout.id}.");
            if (layout.wallBlocks.Length > 0 && layout.wallBlockContentVersion < 1)
                throw new InvalidOperationException($"Некорректная версия разрушаемых блоков комнаты {layout.id}: {layout.wallBlockContentVersion}.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var block in layout.wallBlocks)
            {
                if (block == null || string.IsNullOrWhiteSpace(block.id) ||
                    block.id.IndexOf(':') >= 0 || !ids.Add(block.id) || string.IsNullOrWhiteSpace(block.texture) ||
                    !float.IsFinite(block.x) || !float.IsFinite(block.y) ||
                    !float.IsFinite(block.width) || block.width <= 0 ||
                    !float.IsFinite(block.height) || block.height <= 0 ||
                    !float.IsFinite(block.maxHealth) || block.maxHealth <= 0 ||
                    !float.IsFinite(block.damageThreshold) || block.damageThreshold < 0 ||
                    block.x < layout.left || block.y < layout.bottom ||
                    block.x + block.width > layout.right || block.y + block.height > layout.top)
                    throw new InvalidOperationException($"Некорректный разрушаемый блок комнаты {layout.id}: id={block?.id}, оформление={block?.texture}, позиция=({block?.x}, {block?.y}), размер=({block?.width}, {block?.height}), прочность={block?.maxHealth}, порог={block?.damageThreshold}.");
            }
        }
    }
}
