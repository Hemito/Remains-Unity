using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Remains.Editor
{
    public static class DropDoorRepairChecks
    {
        public static void RunBatch()
        {
            try
            {
                WeaponCatalog.Load();ActorTypes.Load();Anatomy.Load();
                DepositChecks.Run();WorldVisualOrderChecks.Run();DoorDamageRequestChecks.Run();
                var catalog=GameAssets.Load<WeaponAssetCatalog>("Content/WeaponCatalog");
                var hoof=catalog.AllAssets().Single(asset=>asset.Id=="punch").CreateDefinition();
                var door=new DoorState {id="check-hoof-door"};
                float damage=new CatalogDoorImpactDamage().Damage(door,new AttackEvent {weapon=hoof.id},hoof);
                if(damage!=hoof.damage || damage<=0) throw new InvalidOperationException("Штатный каталог копыта не задаёт урон двери.");
                Debug.Log("DropDoorRepairChecks: PASS — резервы, слои, урон дверям и штатный каталог копыта.");
                if(Environment.GetCommandLineArgs().Contains("-drop-door-build"))
                {
                    var scenes=EditorBuildSettings.scenes.Where(scene=>scene.enabled).Select(scene=>scene.path).ToArray();
                    if(scenes.Length==0) throw new InvalidOperationException("Нет сохранённой игровой сцены для проверки.");
                    var report=BuildPipeline.BuildPlayer(scenes,Path.GetFullPath("Builds/DropDoor/Remains.exe"),
                        BuildTarget.StandaloneWindows64,BuildOptions.Development);
                    if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Не собрана проверочная игра: "+report.summary.result);
                }
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
    }
}
