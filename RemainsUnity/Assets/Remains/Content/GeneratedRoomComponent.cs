using System;
using UnityEngine;

namespace Remains.Content
{
    // AddComponent invokes OnValidate before the adapter can configure the placement.
    // Read still validates the resulting layout, including links between components.
    internal static class GeneratedRoomComponent
    {
        [ThreadStatic] private static GameObject target;
        [ThreadStatic] private static Type type;

        internal static bool Adding(Component component) =>
            type == component.GetType() && ReferenceEquals(target, component.gameObject);

        internal static T Add<T>(GameObject node) where T : Component
        {
            var previousTarget = target;
            var previousType = type;
            try
            {
                target = node;
                type = typeof(T);
                return node.AddComponent<T>();
            }
            finally
            {
                target = previousTarget;
                type = previousType;
            }
        }
    }
}
