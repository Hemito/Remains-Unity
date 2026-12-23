using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class StableResidentChecks
    {
        public static void CheckShelter(WorldState world)
        {
            var root=FactoryContentSources.Require(world,"pi_atk").GetComponent<FactoryLevelRoot>();
            var residents=StableResidents.Plan(root,null);
            if(!residents.Select(r=>r.frame).OrderBy(f=>f).SequenceEqual(new[]{1,4,6,16,22,25,29,32}) ||
                residents.Any(r=>!r.silent))throw new InvalidOperationException("Состав убежища при обороне Стойла Пи.");
            Debug.Log("StableResidentChecks PASS shelter=8");
        }

        internal static void CheckLines()
        {
            var collection=UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection("Remains.Original");
            if(StableResidentSpeech.Count(false,true,"ja")!=27)
                throw new InvalidOperationException("Стойло Пи. После восстановления японской реплики должны выбираться все 27 приветствий.");
            foreach(string code in new[]{"ru","en","uk","zh-Hans","zh-Hant","pl","de","es","ja"})
            {
                var table=(UnityEngine.Localization.Tables.StringTable)collection.GetTable(code);
                foreach(bool child in new[]{true,false})
                foreach(bool greeting in new[]{true,false})
                for(int i=0;i<StableResidentSpeech.Count(child,greeting,code);i++)
                {
                    string key=StableResidentSpeech.Key(child,greeting,i);
                    string text=table.GetEntry(key)?.LocalizedValue;
                    if(string.IsNullOrWhiteSpace(text))
                        throw new InvalidOperationException($"Стойло Пи: нет реплики {key}, язык {code}.");
                    bool named=greeting && (child ? i==4 : i is <=5 or 9 or 14 or 15 || code=="uk" && i is 27 or 30);
                    if(text.Split(new[]{"@lp"},StringSplitOptions.None).Length!=(named?2:1))
                        throw new InvalidOperationException($"Стойло Пи: подстановка имени {key}, язык {code}.");
                    bool marked=!child && !greeting && (i is 11 or 12 or 13 || code=="uk" && text.StartsWith("Лайно!",StringComparison.Ordinal));
                    if(StableResidentSpeech.Filtered(child,greeting,i,code)!=marked)
                        throw new InvalidOperationException($"Стойло Пи: неверный фильтр {key}, язык {code}.");
                }
            }
        }

        public static void Run(WorldState world)
        {
            var clock=new StableResidentSpeech.Clock(()=>.5);
            if(clock.TrySpeak(26,Vector2.zero,out _) || clock.TrySpeak(27,Vector2.right*4,out _) ||
                clock.TrySpeak(28,Vector2.zero,out _) || clock.TrySpeak(87,Vector2.up*1.2f,out _) ||
                !clock.TrySpeak(147,Vector2.zero,out bool hello) || !hello ||
                clock.TrySpeak(154,Vector2.zero,out _) || !clock.TrySpeak(1897,Vector2.zero,out hello) || hello)
                throw new InvalidOperationException("Стойло Пи: условия приветствия или пауза между репликами.");
            CheckLines();
            var root=FactoryContentSources.Require(world,"pi").GetComponent<FactoryLevelRoot>();
            var saved=WorldFactories.Find(world,"pi");
            var list=StableResidents.Plan(root,saved);
            var restored=StableResidents.Plan(root,StateJson.Copy(saved));
            var authored=root.Objects.Where(p=>p.Source.Type=="remains:obj:stabpon").ToList();
            if(list.Count<=authored.Count || list.Select(r=>r.marker.Id).Distinct().Count()!=list.Count ||
                !list.SequenceEqual(restored) || authored.Any(p=>!list.Any(r=>r.marker==p && r.silent &&
                    r.frame==int.Parse(p.Source.Params["tr"]))))
                throw new InvalidOperationException("Состав мирного Стойла Пи при загрузке");
            var prefab=GameAssets.Load<StableResidentView>(StableResidentView.Resource);
            prefab.Validate();
            var high=StateJson.Copy(saved);
            high.residentDifficulty=20;
            var crowded=StableResidents.Plan(root,high);
            if(crowded.GroupBy(r=>r.marker.Room).Any(g=>g.Count(r=>r.marker.Source.Type=="remains:obj:enl2")>6))
                throw new InvalidOperationException("Превышено число жителей комнаты");
            Debug.Log($"StableResidentChecks PASS authored={authored.Count} total={list.Count} high={crowded.Count}");
        }
    }
}
