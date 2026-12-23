using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace Remains.Editor
{
    public static class TrialHudChecks
    {
        public static void Install()
        {
            var trials=RoomTrialCatalog.Load().Trials.ToArray();
            WorldCatalogUiAuthoring.RegisterStrings();
            foreach(string key in trials.Select(TrialInstructions.GoalKey).Distinct())
                if(key.StartsWith("trial.goal.",StringComparison.Ordinal))LocalizationOwnAuthoring.Apply(key);
            var ui=LocalizationEditorSettings.GetStringTableCollection(GameLocalization.UiTable);
            var original=LocalizationEditorSettings.GetStringTableCollection(GameLocalization.OriginalTable);
            foreach(string code in new[]{"ru","en","uk","pl","de","es","ja","zh-Hans","zh-Hant"})
            {
                string Read(string key)
                {
                    var collection=key.StartsWith("trial.goal.",StringComparison.Ordinal)?ui:original;
                    var value=((StringTable)collection.GetTable(code)).GetEntry(key)?.LocalizedValue;
                    if(string.IsNullOrWhiteSpace(value))throw new InvalidOperationException($"Нет строки {code}/{key}.");
                    return value;
                }
                Read("gui:help[0]/n[0]");
                Read("gui:restr_levit[0]/n[0]");
                Read("gui:restr_port[0]/n[0]");
                if(!Read("info:closeProb[0]/n[0]").Contains("@1"))throw new InvalidOperationException("Нет аргумента завершения "+code);
                foreach(var trial in trials)
                {
                    Read($"map:{trial.id}[0]/n[0]");
                    Read(TrialInstructions.GoalKey(trial));
                    if(TrialInstructions.HintKey(trial.id) is string hint)Read(hint);
                    if(TrialInstructions.ClueKey(trial.id) is string clue)Read(clue);
                }
            }
            LocalizationOwnAuthoring.ValidateCoverage();
            AssetDatabase.SaveAssetIfDirty(ui.SharedData);
            foreach(var table in ui.StringTables)AssetDatabase.SaveAssetIfDirty(table);
            Debug.Log($"Trial localization PASS: {trials.Length} × 9");
            Check();
        }

        // Change the active locale without writing the player's language preference.
        public static void CheckLanguages()
        {
            GameLocalization.Initialize();
            string previous=GameLocalization.CurrentLanguage;
            var apply=typeof(GameLocalization).GetMethod("Apply",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)
                ??throw new MissingMethodException(nameof(GameLocalization),"Apply");
            int count=0;
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    Check();
                    foreach(var trial in RoomTrialCatalog.Load().Trials)
                    {
                        var entrance=new TravelPoint{trialId=trial.id,kind=TravelPointKind.Interior};
                        var state=new TrialProgress{id=trial.id};
                        var room=new RoomLayout{levitationDisabled=true,spatialMagicDisabled=true};
                        string title=InteractionHint.TravelTitle(entrance,false);
                        string text=TrialInstructions.Read(state,room,Vector2.zero);
                        string goal=TrialInstructions.Goal(trial);
                        string expected=title+"\n"+goal;
                        if(TrialInstructions.HintKey(trial.id) is string hint)expected+="\n"+GameLocalization.Original(hint);
                        if(TrialInstructions.ClueKey(trial.id) is string clue)expected+="\n"+GameLocalization.Original(clue);
                        expected+="\n"+GameLocalization.Original("gui:restr_levit[0]/n[0]")+
                            "\n"+GameLocalization.Original("gui:restr_port[0]/n[0]");
                        state.completed=true;
                        string done=InteractionHint.TravelTitle(entrance,true);
                        if(string.IsNullOrWhiteSpace(title) || title==trial.id || string.IsNullOrWhiteSpace(goal) ||
                            text!=expected || text.Contains("map:") || text.Contains("trial.goal.") ||
                            done!=TrialInstructions.Read(state,room,Vector2.zero) || done.Contains("@1") || !done.Contains(title))
                            throw new InvalidOperationException($"Подписи испытания {trial.id}/{language.code}");
                        count++;
                    }
                }
            }
            finally {apply.Invoke(null,new object[]{previous});}
            Debug.Log($"TRIAL_LANGUAGES_PASS {count}");
        }

        public static void Check()
        {
            var notices=new HudNotices();
            notices.ShowTrial("goal",1);
            notices.Show("arrival",2);
            if(notices.Text!="goal\narrival" || notices.Expire(8) || !notices.Expire(9) || notices.Text!="arrival")
                throw new InvalidOperationException("Подтверждение перехода скрыло цель или продлило её показ.");
            notices.ShowTrial("done",9);
            if(notices.Text!="done\narrival" || !notices.Expire(10) || notices.Text!="done")
                throw new InvalidOperationException("Завершение потерялось после ответа сервера.");
            notices.ShowTrial(null,11);
            if(!string.IsNullOrEmpty(notices.Text))throw new InvalidOperationException("После выхода осталась цель.");
            GameLocalization.Initialize();
            var hud=new TrialHud();
            var world=new WorldState {trials=new Dictionary<string,TrialProgress>()};
            foreach(var trial in RoomTrialCatalog.Load().Trials)
            {
                var state=new TrialProgress {id=trial.id,wavesRemaining=trial.waves.Length};
                foreach(var target in trial.targets)state.remaining.Add(target.id,target.kind);
                world.trials["test"]=state;
                int count=trial.targets.Length+trial.waves.Sum(w=>w.units.Length);
                if(!hud.Refresh(world,"test",out var intro) || !intro.Contains(hud.Title) || !intro.Contains("\n") ||
                    hud.Counter!="0/"+count || hud.Refresh(world,"test",out _))
                    throw new InvalidOperationException("Начало испытания "+trial.id);
                if(trial.waves.Length>0)
                {
                    state.wavesRemaining--;
                    int i=0;
                    foreach(var unit in trial.waves[0].units)state.remaining.Add((++i).ToString(),"unit");
                    hud.Refresh(world,"test",out var next);
                    if(next!=null || hud.Counter!="0/"+count)throw new InvalidOperationException("Зачтена живая волна "+trial.id);
                }
                state.remaining.Clear();state.wavesRemaining=0;state.completed=true;
                if(!hud.Refresh(world,"test",out var done) || !done.Contains(hud.Title) || done.Contains("@1") ||
                    hud.Counter!=$"{count}/{count}" || hud.Refresh(world,"test",out _) ||
                    !hud.Refresh(world,"hub",out _) || hud.Title!=null)
                    throw new InvalidOperationException("Завершение испытания "+trial.id);
            }
            Debug.Log("Trial HUD PASS");
        }
    }
}
