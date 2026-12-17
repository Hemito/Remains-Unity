using UnityEngine;

namespace Remains.Editor
{
    // One batch entry point for the December 14 regression set. No authoring, Player build or transport.
    public static class DecemberPlaytestChecks
    {
        public static void CheckLighting()
        {
            if(!Application.isBatchMode || UnityEngine.SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new System.InvalidOperationException("Проверке освещения нужен отдельный Editor с -batchmode и графическим устройством.");
            RoomTextureCompressionChecks.CheckPixels();
            RoomTemplatePreview.CheckPlatformOrder();
            ArtworkLightingChecks.Run();
            WorldLightChecks.CheckHubMap();
            LabyrinthMovementChecks.CheckBranchLighting();
            ExplorationChecks.Run();
            Debug.Log("DecemberPlaytestChecks.CheckLighting PASS");
        }

        public static void Run()
        {
            if(!Application.isBatchMode)
                throw new System.InvalidOperationException("Проверку плейтеста запускайте в отдельном Editor с -batchmode.");
            RegionJourneyChecks.CheckDebugMenu();
            RegionJourneyChecks.CheckGuestMap();
            WorldTickChecks.CheckHubPartition();
            ControlSettingsChecks.Run();
            InventoryItemActionChecks.CheckStatusLanguages();
            InventoryItemActionChecks.CheckGuestFlashlight();
            SelectedItemHudChecks.CheckFlashlight();
            InventoryItemActionChecks.CheckGuestDoorTicks();
            TerminalHoldChecks.CheckGuestAndHud();
            CameraFramingChecks.Run();
            PlayerStrikeAnimationChecks.CheckLocomotion();
            MovementChecks.Run();
            FactoryClimbChecks.Run();
            ExplorationChecks.Run(); // Includes the full Labyrinth movement route.
            Debug.Log("DecemberPlaytestChecks PASS");
        }
    }
}
