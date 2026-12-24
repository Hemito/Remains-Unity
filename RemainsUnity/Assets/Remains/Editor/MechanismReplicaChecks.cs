using UnityEngine;

namespace Remains.Editor
{
    internal static class MechanismReplicaChecks
    {
        public static void Run()
        {
            PlatformToggleChecks.Run();
            PlateControlChecks.Run();
            MovingPlatformChecks.Run();
            MechanismOperationsChecks.Run();
            Debug.Log("MechanismReplicaChecks PASS");
        }
    }
}
