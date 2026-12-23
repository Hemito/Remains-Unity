using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace Remains.Editor
{
    public static class LocalizationGlyphChecks
    {
        [MenuItem("Remains/Локализация/Проверить символы шрифтов")]
        public static void Run()
        {
            var tables=new[]{GameLocalization.UiTable,GameLocalization.ItemsTable,GameLocalization.OriginalTable}
                .SelectMany(name=>LocalizationEditorSettings.GetStringTableCollection(name).StringTables)
                .GroupBy(t=>t.LocaleIdentifier.Code).OrderBy(g=>g.Key,StringComparer.Ordinal);
            var lines=new List<string>();
            int count=0;
            foreach(var group in tables)
            {
                string code=group.Key;
                var font=LocalizationFonts.ForLanguage(code);
                if(!font)throw new InvalidDataException("Нет шрифта для "+code);
                var glyphs=new SortedSet<char>();
                foreach(var table in group)glyphs.UnionWith(table.GenerateCharacterSet());
                // Line breaks, zero-width separators and layout spaces need no ink.
                glyphs.RemoveWhere(c=>char.IsWhiteSpace(c) || char.IsControl(c) ||
                    char.GetUnicodeCategory(c)==UnicodeCategory.Format);
                count+=glyphs.Count;
                var missing=Missing(glyphs,font.HasCharacter);
                if(missing.Count==0)continue;
                foreach(var table in group)
                    foreach(var entry in table.Values)
                    {
                        if(string.IsNullOrEmpty(entry.LocalizedValue))continue;
                        foreach(char c in entry.LocalizedValue.Where(missing.ContainsKey).Distinct())
                            missing[c].Add(table.SharedData.TableCollectionName+"/"+entry.Key);
                    }
                foreach(var pair in missing)
                    lines.Add($"{code}\t{font.name}\tU+{(int)pair.Key:X4}\t{pair.Key}\t{string.Join(", ",pair.Value)}");
            }
            Directory.CreateDirectory(LocalizationContext.Output);
            const string path=LocalizationContext.Output+"/missing-glyphs.tsv";
            File.WriteAllLines(path,lines);
            if(lines.Count!=0)
            {
                var first=lines[0].Split('\t');
                Debug.LogWarning($"Шрифты на этом компьютере не покрывают {lines.Count} знаков по языкам. Первый случай {first[0]} {first[1]} {first[2]}. Все ключи в {path}.");
            }
            else Debug.Log($"Шрифты на этом компьютере покрывают все проверенные знаки по языкам ({count}).");
        }

        static SortedDictionary<char,SortedSet<string>> Missing(IEnumerable<char> characters,Func<char,bool> hasCharacter)
        {
            var missing=new SortedDictionary<char,SortedSet<string>>();
            foreach(char c in characters)
                if(char.IsSurrogate(c) || !hasCharacter(c))missing[c]=new SortedSet<string>(StringComparer.Ordinal);
            return missing;
        }

        public static void CheckDetection()
        {
            var missing=Missing("ЯзыкЁ",c=>"Язык".Contains(c));
            if(missing.Count!=1 || !missing.ContainsKey('Ё'))
                throw new InvalidDataException("Пропущен отсутствующий символ за пределами контрольного слова.");
        }
    }
}
