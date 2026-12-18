using System;
using System.IO;
using System.Threading.Tasks;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Runtime
{
    // Display naming and permanent storage identity are intentionally independent.
    public static class ProjectStorage
    {
        public const string Company="Hemito";
        internal const string LegacyCompany="DefaultCompany";
        public const string DisplayName="Remains: Unity";
        public const string DataFolderName="Remains Unity";
        private static string rootDirectory;
        public static string RootDirectory=>rootDirectory??=FromEngineDirectory(Application.persistentDataPath);

        public static async Task PrepareAsync(LaunchOptions options)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if(options.SaveDirectory!=null)return;
            string target=RootDirectory;
            var company=Directory.GetParent(target);
            if(company?.Parent==null || company.Name!=Company)
                throw new InvalidOperationException($"Неожиданный каталог данных {Company}: {target}.");
            string source=Path.Combine(company.Parent.FullName,LegacyCompany,DataFolderName);
            await Task.Run(()=>CompanyStorageMigration.Run(source,target));
            if(!Application.isBatchMode)WindowsPreferences.Import();
#else
            await Task.CompletedTask;
#endif
        }

        public static string FromEngineDirectory(string engineDirectory)
        {
            if(string.IsNullOrWhiteSpace(engineDirectory) || !Path.IsPathFullyQualified(engineDirectory))
                throw new InvalidOperationException($"Не задан абсолютный каталог данных Unity: path={engineDirectory}.");
            var parent=new DirectoryInfo(Path.GetFullPath(engineDirectory)).Parent;
            if(parent==null)
                throw new InvalidOperationException($"У каталога данных Unity нет родительского каталога компании: path={engineDirectory}.");
            return Path.Combine(parent.FullName,DataFolderName);
        }
    }
}
