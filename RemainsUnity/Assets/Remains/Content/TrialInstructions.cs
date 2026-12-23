using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public static class TrialInstructions
    {
        public static string Title(string trialId)=>
            GameLocalization.Text($"map:{trialId}[0]/n[0]",trialId,nameof(TrialInstructions));

        public static string Completed(string title)=>
            GameLocalization.Text("info:closeProb[0]/n[0]","Испытание \"@1\" пройдено",nameof(TrialInstructions)).Replace("@1",title);

        public static string GoalKey(RoomTrial trial)
        {
            if(trial.waves.Length>0)return "trial.goal.waves";
            switch(trial.id)
            {
                case "buttons1":case "buttons2":case "buttons4":case "ant_breeding":case "bloat_breeding":
                case "buttons5":case "buttons6":case "buttons7":case "speed":case "grav":case "sphera":
                case "zaput":case "electro":case "moln":
                    return $"map:{trial.id}[0]/info[0]";
                case "radioactive":return "trial.goal.radiation";
            }
            var first=trial.targets[0];
            if(first.kind=="unit")return trial.targets.Length==1?"trial.goal.boss":"trial.goal.unit";
            return first.type switch
            {
                "remains:obj:chest" or "remains:obj:enclchest"=>"trial.goal.chest",
                "remains:obj:term3"=>"trial.goal.terminal",
                "remains:obj:knop2"=>"trial.goal.buttons",
                "remains:obj:safe" or "remains:obj:wallsafe"=>trial.targets.Length==1?"trial.goal.safe":"trial.goal.pair",
                _=>throw new InvalidOperationException($"Нет подписи цели {trial.id}/{first.type}.")
            };
        }

        public static string Goal(RoomTrial trial)
        {
            string key=GoalKey(trial);
            return key.StartsWith("map:",StringComparison.Ordinal)
                ?GameLocalization.Text(key,key,nameof(TrialInstructions))
                :GameLocalization.UiText(key,key,nameof(TrialInstructions));
        }

        // Only include original advice that applies to the persistent cooperative rooms.
        public static string HintKey(string id)=>id switch
        {
            "buttons1" or "buttons2" or "buttons4" or "tower1" or "labirint" or "sliv" or "bloat_breeding"
                =>$"map:{id}[0]/help[0]",
            "tower2" or "doors" or "lift" or "platform" or "digger" or "tech" or "turrets" or "radioactive"
                =>$"map:{id}[0]/info[0]",
            _=>null
        };

        // Preserve the entry instructions when the terminal also carries a clue.
        public static string ClueKey(string id)=>id is "doors" or "lift"?$"map:{id}[0]/help[0]":null;

        public static string Read(TrialProgress progress,RoomLayout room,Vector2 position)
        {
            var trial=RoomTrialCatalog.Load().Require(progress.id);
            string title=Title(trial.id);
            if(progress.completed)return Completed(title);
            string text=title+"\n"+Goal(trial);
            if(HintKey(trial.id) is string hint)text+="\n"+GameLocalization.Text(hint,hint,nameof(TrialInstructions));
            if(ClueKey(trial.id) is string clue)text+="\n"+GameLocalization.Text(clue,clue,nameof(TrialInstructions));
            if(room.IsLevitationDisabledAt(position))
                text+="\n"+GameLocalization.Text("gui:restr_levit[0]/n[0]","Самолевитация и полёты отключены",nameof(TrialInstructions));
            if(room.IsSpatialMagicDisabledAt(position))
                text+="\n"+GameLocalization.Text("gui:restr_port[0]/n[0]","Возможность телепортации отключена",nameof(TrialInstructions));
            return text;
        }
    }
}
