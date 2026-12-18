using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Remains.Persistence
{
    // Unity has already opened Player.log under the new company. Publish only the game directories.
    internal static class CompanyStorageMigration
    {
        static readonly string[] Folders={"Profiles","WorldLibrary","DeletedCharacters","Settings"};
        const string Stage=".import-v1",Pending=".import-v1.pending",Done=".import-v1.done";

        internal static void Run(string source,string target)
        {
            source=SavePath.Absolute(source);
            target=SavePath.Absolute(target);
            using var access=SaveAccess.Enter(target);
            Directory.CreateDirectory(target);
            CheckEntry(target);
            string done=Path.Combine(target,Done),pending=Path.Combine(target,Pending);
            if(File.Exists(done))return;
            string stage=Path.Combine(target,Stage);
            if(!File.Exists(pending))
            {
                string[] available=Exists(source)
                    ?Folders.Where(name=>Exists(Path.Combine(source,name))).ToArray()
                    :Array.Empty<string>();
                if(available.Length>0 && Folders.Any(name=>Exists(Path.Combine(target,name))))
                {
                    Debug.LogWarning($"В {target} уже есть игровые данные. Перенос из {source} пропущен во избежание смешивания библиотек.");
                    available=Array.Empty<string>();
                }
                if(available.Length>0)
                {
                    Debug.Log($"Перенос сохранений из {source} в {target}. Исходные файлы сохраняются.");
                    Directory.CreateDirectory(stage);
                    CheckEntry(stage);
                    using var worlds=SaveAccess.Enter(Path.Combine(source,"WorldLibrary"));
                    var copy=new VerifiedCopy();
                    foreach(string name in available)copy.Tree(Path.Combine(source,name),Path.Combine(stage,name));
                    Debug.Log($"Перенос: проверено файлов {copy.Count}, байт {copy.Bytes}.");
                }
                // A crash before publication leaves only staging data. Recheck it on the next launch.
                string temp=pending+".tmp";
                if(File.Exists(temp)){CheckEntry(temp);File.Delete(temp);}
                using(var writer=new StreamWriter(new FileStream(temp,FileMode.CreateNew,FileAccess.Write)))
                    foreach(string name in available)writer.WriteLine(name);
                File.Move(temp,pending);
            }

            // After publication starts the source can change independently. Finish the same snapshot.
            CheckEntry(pending);
            var published=File.ReadAllLines(pending);
            foreach(string name in published)
            {
                if(Array.IndexOf(Folders,name)<0)throw new InvalidDataException($"Неизвестный каталог в {pending}: {name}.");
                CheckEntry(stage);
                string from=Path.Combine(stage,name),to=Path.Combine(target,name);
                bool staged=Exists(from);
                if(staged==Exists(to))throw new IOException($"Невозможно завершить перенос: проверьте {from} и {to}.");
                if(staged)Directory.Move(from,to);
            }
            if(published.Contains("WorldLibrary"))WorldLibraryMigration.RebaseImportedSources(source,target);
            File.Move(pending,done);
            if(Directory.Exists(stage) && !Directory.EnumerateFileSystemEntries(stage).Any())Directory.Delete(stage);
        }

        static bool Exists(string path)
        {
            try
            {
                if((CheckEntry(path)&FileAttributes.Directory)==0)throw new IOException($"Ожидался каталог: {path}.");
                return true;
            }
            catch(DirectoryNotFoundException){return false;}
            catch(FileNotFoundException){return false;}
        }

        static FileAttributes CheckEntry(string path)
        {
            var flags=File.GetAttributes(path);
            if((flags&FileAttributes.ReparsePoint)!=0)throw new IOException($"Нельзя переносить через ссылку: {path}.");
            return flags;
        }

        sealed class VerifiedCopy
        {
            readonly byte[] left=new byte[131072],right=new byte[131072];
            public long Count,Bytes;

            public void Tree(string source,string target)
            {
                Directory.CreateDirectory(target);
                CheckEntry(target);
                foreach(string path in Directory.EnumerateFileSystemEntries(source))
                {
                    string dest=Path.Combine(target,Path.GetFileName(path));
                    if((CheckEntry(path)&FileAttributes.Directory)!=0)Tree(path,dest);
                    else Copy(path,dest);
                }
                foreach(string entry in Directory.EnumerateFileSystemEntries(target))
                    if(!File.Exists(Path.Combine(source,Path.GetFileName(entry))) &&
                       !Directory.Exists(Path.Combine(source,Path.GetFileName(entry))))
                        throw new IOException($"Изменился состав исходной библиотеки {source}. Лишний файл в промежуточной копии: {entry}.");
            }

            void Copy(string source,string dest)
            {
                using var input=File.OpenRead(source);
                if(File.Exists(dest))
                {
                    CheckEntry(dest);
                    if(!Matches(input,dest))File.Delete(dest);
                }
                if(!File.Exists(dest))
                {
                    File.Copy(source,dest);
                    if(!Matches(input,dest))throw new InvalidDataException($"Ошибка проверки копии {source} в {dest}.");
                }
                Count++;
                Bytes+=input.Length;
            }

            bool Matches(FileStream input,string dest)
            {
                using var output=File.OpenRead(dest);
                if(input.Length!=output.Length)return false;
                input.Position=0;
                int n;
                while((n=input.Read(left,0,left.Length))!=0)
                {
                    int offset=0;
                    while(offset<n)
                    {
                        int read=output.Read(right,offset,n-offset);
                        if(read==0)return false;
                        offset+=read;
                    }
                    if(!left.AsSpan(0,n).SequenceEqual(right.AsSpan(0,n)))return false;
                }
                return true;
            }
        }
    }
}
