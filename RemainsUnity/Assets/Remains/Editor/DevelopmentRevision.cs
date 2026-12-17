using System;
using System.IO;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.Build;
using Debug = UnityEngine.Debug;

namespace Remains.Editor
{
    // Runs for both Build Settings and the project's individual BuildPipeline entry points.
    public sealed class DevelopmentRevision : BuildPlayerProcessor
    {
        public override int callbackOrder => -100;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            if ((context.BuildPlayerOptions.options & BuildOptions.Development) == 0) return;
            string revision;
            try
            {
                revision = ReadRevision();
            }
            catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Debug.LogWarning($"Не удалось определить ревизию Git для {Directory.GetCurrentDirectory()}. На плашке останется номер сборки Unity. {error.Message}");
                revision = "";
            }
            string path = Path.GetFullPath("Library/" + Diagnostics.DevelopmentBuildLabel.FileName);
            File.WriteAllText(path, revision);
            context.AddAdditionalPathToStreamingAssets(path, Diagnostics.DevelopmentBuildLabel.FileName);
            Debug.Log($"Ревизия тестовой сборки: Git {revision}, файл {path}");
        }

        internal static string ReadRevision()
        {
            string[] lines = Git("rev-parse --show-prefix HEAD").TrimEnd().Split('\n');
            if (lines.Length != 2 || !Diagnostics.DevelopmentBuildLabel.IsCommit(lines[1]))
                throw new InvalidOperationException("Git вернул некорректный HEAD.");
            // A staging project under .reference is ignored by Git. Never call it a clean checkout.
            bool copy = lines[0].TrimEnd().StartsWith(".reference/", StringComparison.OrdinalIgnoreCase);
            bool dirty = copy || Git("status --porcelain --untracked-files=normal -- Assets Packages ProjectSettings").Length != 0;
            return lines[1] + (dirty ? "*" : "");
        }

        private static string Git(string arguments)
        {
            var start = new ProcessStartInfo("git", "--no-optional-locks " + arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(UnityEngine.Application.dataPath),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using var process = Process.Start(start);
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(15000))
            {
                process.Kill();
                throw new InvalidOperationException($"Истекло время ожидания git {arguments}.");
            }
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"git {arguments}: {errors.GetAwaiter().GetResult().Trim()}");
            return output.GetAwaiter().GetResult();
        }
    }
}
