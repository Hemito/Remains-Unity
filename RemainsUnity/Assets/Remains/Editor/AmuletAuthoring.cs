using UnityEditor;

namespace Remains.Editor
{
    internal static class AmuletAuthoring
    {
        internal const string Manifest="Content/amulet-icons";
        [MenuItem("Remains/Снаряжение/Подготовить наградные амулеты")]
        public static void Build()
        {
            ArmorProtectionAuthoring.Build();
            InventoryIconRegistration.Register(Manifest,"reward-");
            InventoryIconRegistration.CheckAuthored(Manifest,"reward-");
        }
    }
}
