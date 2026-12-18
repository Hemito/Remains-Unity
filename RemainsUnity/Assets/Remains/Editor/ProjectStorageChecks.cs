using System;
using System.IO;
using Remains.Runtime;
using Remains.Persistence;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class ProjectStorageChecks
    {
        public static void Run()
        {
            var company=Path.Combine(Path.GetFullPath("."),"StorageIdentity","Company");
            var legacy=Path.Combine(company,ProjectStorage.DataFolderName);
            foreach(string product in new[]{"Remains Unity","Remains Unity Renamed","Remains_ Unity"})
                if(ProjectStorage.FromEngineDirectory(Path.Combine(company,product))!=legacy)
                    throw new InvalidOperationException("Отображаемое имя изменило постоянный каталог профилей/настроек.");
            foreach(string invalid in new[]{null,"","relative","..",Path.GetPathRoot(company)})
            {
                bool rejected=false;
                try {ProjectStorage.FromEngineDirectory(invalid);} catch(InvalidOperationException) {rejected=true;}
                if(!rejected) throw new InvalidOperationException("Принят неявный/относительный каталог данных: "+invalid);
            }
            if(PlayerSettings.productName!=ProjectStorage.DisplayName)
                throw new InvalidOperationException($"Название приложения отличается от согласованного: actual={PlayerSettings.productName}, expected={ProjectStorage.DisplayName}.");
            if(PlayerSettings.companyName!=ProjectStorage.Company ||
                PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone)!="com.hemito.remainsunity")
                throw new InvalidOperationException("Проверьте компанию и идентификатор Windows в PlayerSettings.");
            CheckMigration();
#if UNITY_EDITOR_WIN
            CheckPreferences();
#endif
            Debug.Log("ProjectStorageChecks PASS: новое имя приложения сохраняет постоянный каталог данных; неявные пути отвергнуты.");
        }

        static void CheckMigration()
        {
            string root=Path.Combine(Path.GetTempPath(),"Remains-"+Guid.NewGuid().ToString("N"));
            string old=Path.Combine(root,"old"),current=Path.Combine(root,"new");
            static void Put(string directory,string key,string text)
            {
                string file=Path.Combine(directory,key);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file,text);
            }
            static void Expect(string directory,string key,string expected)
            {
                if(File.ReadAllText(Path.Combine(directory,key))!=expected)
                    throw new Exception($"Неверный результат переноса {directory}/{key}.");
            }
            try
            {
                const string profile="Profiles/pony-one/character.json",world="WorldLibrary/world.json";
                string[] files={profile,world,"Profiles/pony-one/Memory/level/-1_0.mem","Profiles/pony-one/Memory/level/0_1.map",
                    "WorldLibrary/Worlds/first/Snapshots/1.json","Settings/audio.json","DeletedCharacters/old/character.json"};
                foreach(string file in files)Put(old,file,file);
                Put(old,"Settings/last-character.txt","pony-one");
                Put(old,"Diagnostics/log","old");
                var original=new SaveLibraries(old,"pony-one");
                var snapshot=new RecoverySnapshot(Remains.Serialization.StateJson.ToJson(new Remains.Domain.WorldState {historyVersion=1,checkpointSequence=4,revision=8}));
                new SaveStore(original.Characters.ProfilePath("pony-one")).SaveRecovery(snapshot);
                original.Migration.Ensure();
                string removed=Path.Combine("WorldLibrary","Worlds",snapshot.WorldId,"Snapshots",snapshot.Id+".json");
                if(!File.Exists(Path.Combine(old,removed)))throw new Exception("Мир для проверки не импортирован.");
                File.Delete(Path.Combine(old,removed));
                Put(current,"Player.log","active");
                Put(current,".import-v1/"+world,"partial");
                CompanyStorageMigration.Run(old,current);
                foreach(string file in files){Expect(old,file,file);Expect(current,file,file);}
                Expect(current,"Player.log","active");
                if(Directory.Exists(Path.Combine(current,"Diagnostics")) ||
                   new SaveLibraries(current,"pony-one").RememberedCharacter()!="pony-one")
                    throw new Exception("Перенос затронул диагностику или потерял выбор персонажа.");
                new SaveLibraries(current,"pony-one").Migration.Ensure();
                if(File.Exists(Path.Combine(current,removed)))throw new Exception("Повторно импортирован удалённый мир.");
                Put(current,world,"new");
                File.Delete(Path.Combine(current,profile));
                CompanyStorageMigration.Run(old,current);
                Expect(current,world,"new");Expect(old,world,world);
                if(File.Exists(Path.Combine(current,profile)))throw new Exception("Восстановлен удалённый персонаж.");
                string interrupted=Path.Combine(root,"interrupted");
                Put(interrupted,world,"published");Put(interrupted,".import-v1/"+profile,"ready");
                Put(interrupted,".import-v1.pending","WorldLibrary\nProfiles\n");
                CompanyStorageMigration.Run(old,interrupted);
                Expect(interrupted,world,"published");Expect(interrupted,profile,"ready");
                string existing=Path.Combine(root,"existing");
                Put(existing,world,"пользователь");
                CompanyStorageMigration.Run(old,existing);
                Expect(existing,world,"пользователь");
                if(File.Exists(Path.Combine(existing,profile)))throw new Exception("Смешаны две библиотеки.");
                string fresh=Path.Combine(root,"fresh");
                CompanyStorageMigration.Run(Path.Combine(root,"missing"),fresh);
                if(Directory.Exists(Path.Combine(fresh,"Profiles")))throw new Exception("Лишний импорт без старой установки.");
                Debug.Log("Перенос Hemito: файлы, повторный запуск, возобновление и чистая установка PASS.");
            }
            finally{if(Directory.Exists(root))Directory.Delete(SavePath.Absolute(root),true);}
        }

#if UNITY_EDITOR_WIN
        static void CheckPreferences()
        {
            string key="MigrationCheck."+Guid.NewGuid().ToString("N");
            string path=WindowsPreferences.RegistryPrefix+Application.companyName+"\\"+Application.productName;
            try
            {
                PlayerPrefs.SetString(key,"проверка");PlayerPrefs.SetInt(key+"i",115);PlayerPrefs.Save();
                if(!Equals(WindowsPreferences.Read(path,key),"проверка") || !Equals(WindowsPreferences.Read(path,key+"i"),115))
                    throw new Exception("Не прочитаны тестовые PlayerPrefs из "+path);
                Debug.Log("Перенос Hemito: строка и число PlayerPrefs PASS.");
            }
            finally{PlayerPrefs.DeleteKey(key);PlayerPrefs.DeleteKey(key+"i");PlayerPrefs.Save();}
        }
#endif
    }
}
