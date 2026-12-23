using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Remains.Editor
{
    // Run before packing assets. No checker, translator or network access in Player.
    public sealed class LocalizationBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder=>-1000;
        public void OnPreprocessBuild(BuildReport report)=>Check();

        [MenuItem("Remains/Локализация/Проверить исходники и таблицы")]
        public static void Check()
        {
            LocalizationContext.Export();
            LocalizationGlyphChecks.Run();
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../.."));
            var start=new ProcessStartInfo
            {
                FileName="dotnet",WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardError=true,RedirectStandardOutput=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,
                Arguments="run --project Tools/LocalizationSourceScan -- --guard . RemainsUnity/"+LocalizationContext.Snapshot
            };
            start.EnvironmentVariables["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
            start.EnvironmentVariables["DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"]="1";
            start.EnvironmentVariables["DOTNET_NOLOGO"]="1";
            using var process=new Process {StartInfo=start};
            try{process.Start();}
            catch(Exception e){throw new BuildFailedException("Не удалось запустить проверку локализации. Требуется .NET SDK 8. "+e.Message);}
            var stdout=process.StandardOutput.ReadToEndAsync();
            var stderr=process.StandardError.ReadToEndAsync();
            if(!process.WaitForExit(180000))
            {
                process.Kill();
                throw new BuildFailedException("Проверка локализации не завершилась за 180 секунд.");
            }
            string report=stdout.Result+stderr.Result;
            if(process.ExitCode!=0)throw new BuildFailedException("Ошибка проверки локализации.\n"+report);
            Debug.Log(report);
        }
    }
}
