using System;
using System.IO;
using System.Linq;
using Remains.Content;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Remains.Editor
{
    public static class CombatObstacleChecks
    {
        public static void RunBatch()
        {
            try
            {
                if(!Environment.GetCommandLineArgs().Contains("-probe-build-only"))
                {
                WeaponCatalog.Load();ActorTypes.Load();Remains.Domain.Anatomy.Load();
                RevivalChecks.Run();RevivalOcclusionChecks.Run();InteractionSelectionChecks.Run();PonyBrainChecks.Run();HealingItemAudioChecks.Run();
                PropImpactChecks.Run();PropImpactBatchChecks.Run();PropImpactPlausibilityChecks.Run();PropImpactRecoveryChecks.Run();PropImpactIndexChecks.Run();
                ActorProjectedShadowChecks.RunTimingChecks();
                WorldCatalogChecks.Run();IndependentLibraryChecks.Run();WorldLibraryPerformanceChecks.Run();
                EditorCoarseAbsorptionChecks.Run();FactoryDoorLightChecks.Run();TransitionDoorLightChecks.Run();
                DoorVisualChecks.Run();DoorBarrierChecks.Run();
                DetailedLightPublicationChecks.Run();EditorActorShadowPendingChecks.Run();
                PreparedRegionBatchChecks.Run();
                if(Environment.GetCommandLineArgs().Contains("-door-locality"))
                {
                    RoomDoorIndexChecks.Run();RoomSurfaceIndexChecks.Run();
                    ActorBodySupportChecks.Run();BodySupportDoorChecks.Run();
                    PolarTransientUniformChecks.Run();DetailedRuntimePreparationChecks.Run();
                }
                ActorEdgeAssistChecks.Run();ActorLedgeClimbChecks.Run();ActorStepChecks.Run();MovementChecks.Run();SlopedSupportChecks.Run();LadderHoldChecks.Run();
                Debug.Log("CombatObstacleChecks: PASS — поднятие, быстрые ящики, настенные тени и каталог миров.");
                if(Environment.GetCommandLineArgs().Contains("-door-fast"))DoorLightLatencyChecks.Run();
                if(Environment.GetCommandLineArgs().Contains("-door-interleaving"))DoorLightInterleavingChecks.Run();
                }
                if(Environment.GetCommandLineArgs().Contains("-combat-obstacles-build"))
                {
                    var scenes=EditorBuildSettings.scenes.Where(scene=>scene.enabled).Select(scene=>scene.path).ToArray();
                    if(scenes.Length==0) throw new InvalidOperationException("Нет сохранённой игровой сцены для проверки.");
                    var report=BuildPipeline.BuildPlayer(scenes,Path.GetFullPath("Builds/TodoCombat/Remains.exe"),BuildTarget.StandaloneWindows64,BuildOptions.Development);
                    if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Не собрана проверочная игра: "+report.summary.result);
                }
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
    }
}
