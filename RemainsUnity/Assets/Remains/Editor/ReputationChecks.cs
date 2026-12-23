using Remains.Content;
using Remains.Domain;
using Remains.Runtime;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ReputationChecks
    {
        public static void Run()
        {
            CosmeticCatalog.Load();Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();ArmorProtectionCatalog.Load();
            var state=ReputationProbe.Earn(new CampaignState(),true);
            Debug.Log($"ReputationChecks PASS, заданий {state.completed.Count}, репутация {state.reputation}");
        }
    }
}
