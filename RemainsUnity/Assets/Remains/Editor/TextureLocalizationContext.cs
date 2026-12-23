using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Tables;

namespace Remains.Editor
{
    // Painted words live in PNGs. Keep their review data out of player strings and translation counts.
    internal static class TextureLocalizationContext
    {
        internal const string Asset="Assets/Remains/Editor/Remains.Textures Shared Data.asset";
        const string Root="Assets/Remains/Resources/";

        internal static JArray Export(string[] codes,string output)
        {
            var shared=AssetDatabase.LoadAssetAtPath<SharedTableData>(Asset);
            if(!shared)throw new InvalidDataException("Нет комментариев к рисункам "+Asset);
            var frames=new Dictionary<string,EnvironmentArtwork>(StringComparer.Ordinal);
            EnvironmentArtwork.ReadApproved(frames,"approved-sprites",new Dictionary<string,string>());
            EnvironmentArtwork.ReadApproved(frames,"gates");
            string index=Root+EnvironmentTranslations.Index+".json";
            var files=JObject.Parse(File.ReadAllText(index))["files"]?.ToObject<string[]>()
                ??throw new InvalidDataException("Нет списка файлов в "+index);
            var localized=new HashSet<string>(files,StringComparer.Ordinal);
            var pending=new SortedSet<string>(frames.Keys,StringComparer.Ordinal);
            var rows=new JArray();
            var csv=new StringBuilder();
            void Write(params string[] values)
            {
                string Cell(string s)
                {
                    if(s.TrimStart().Length>0 && "=+-@".Contains(s.TrimStart()[0]))s="'"+s;
                    return "\""+s.Replace("\"","\"\"")+"\"";
                }
                csv.AppendLine(string.Join(";",values.Select(Cell)));
            }
            Write("Контекст","Ключ","Обновлённый рисунок","Режим","Подключённые языки");
            foreach(var entry in shared.Entries)
            {
                string key=entry.Key;
                if(!pending.Remove(key))throw new InvalidDataException("Повтор или неизвестный ключ рисунка "+key);
                string note=LocalizationContext.Note(entry,key)??throw new InvalidDataException("Нет контекста рисунка "+key);
                string file=frames[key].File;
                string path=Root+"Presentation/StoreKit/"+file+".png";
                if(!File.Exists(path))throw new InvalidDataException($"Нет рисунка {key} по пути {path}");
                bool neutral=entry.Metadata.HasMetadata<ExcludeEntryFromExport>();
                bool active=localized.Contains(file);
                var variants=new JObject();
                if(active)
                    foreach(string code in codes)
                    {
                        string translated=Root+EnvironmentTranslations.Folder+code+"/"+file+".png";
                        if(!File.Exists(translated))throw new InvalidDataException($"Нет перевода {key}, {code}, {translated}");
                        variants.Add(code,translated);
                    }
                rows.Add(new JObject {["context"]=note,["key"]=key,["image"]=path,["neutral"]=neutral,["variants"]=variants});
                Write(note,key,path,neutral?"Без текста":active?"Смена языка":"Только базовый PNG",
                    string.Join(", ",variants.Properties().Select(p=>p.Name)));
            }
            string missing=string.Join(", ",pending.Where(k=>k.StartsWith("decor:rgraff:",StringComparison.Ordinal)));
            if(missing.Length!=0)throw new InvalidDataException("Нет комментариев к граффити "+missing);
            File.WriteAllText(output+"/textures.csv",csv.ToString(),new UTF8Encoding(true));
            File.WriteAllLines(output+"/textures-unreviewed.txt",pending);
            Debug.Log($"Рисунки с контекстом {rows.Count}, на разборе {pending.Count}. Отчёт {output}/textures.csv");
            return rows;
        }
    }
}
