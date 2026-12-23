using System;
using System.IO;
using Remains.Content;
using Remains.Serialization;

namespace Remains.Domain
{
    // GameData.beginLevit и beginUp. Хост публикует только границы команд.
    // После подтверждения реплики новый интервал отсчитывается от нажатия.
    [Serializable]
    public sealed class TunnelLesson : ExtensibleState
    {
        internal const string Jump="begDialLevit",Exit="begDialExit",ConfirmExit="begDialExit:2";
        public string dialogue,visitor;
        public double started;
        public enum Phase { Starting,First,Second,Third,Granted,ExitPause,ExitTail,Walking }
        public Phase phase;

        internal bool Holds(string actor)=>dialogue==TunnelOpening.Dialogue?phase==Phase.Starting:
            actor==visitor && phase is Phase.Starting or Phase.Granted;
        internal int Page=>phase switch
        {
            Phase.Second=>1, Phase.Third or Phase.ExitPause=>2, Phase.ExitTail=>3, _=>0
        };
        internal bool CanClick=>phase is Phase.Third or Phase.ExitTail || dialogue==Exit && phase==Phase.First;

        static double Clock(double? now)=>now is double time && double.IsFinite(time) && time>=0?time:
            throw new InvalidOperationException("Для учебной сцены нужны часы тоннелей.");

        internal static bool Begin(CampaignState state,ActorState actor,string line,double? now)
        {
            if(!state.training || actor.level!="begin" || string.IsNullOrEmpty(actor.id) ||
                state.lesson!=null || CampaignProgress.DialogueBusy(state,"begin") ||
                state.conversations.Contains(line) || line is not (Jump or Exit or TunnelOpening.Dialogue) ||
                line==Exit && (!state.objectives.ContainsKey("toExit") || state.completed.Contains("toExit")))return false;
            state.lesson=new TunnelLesson {visitor=actor.id,dialogue=line,started=Clock(now)};
            return true;
        }

        internal bool Advance(CampaignState state,double? now)
        {
            if(phase is Phase.Third or Phase.ExitTail || dialogue==Exit && phase==Phase.First)return false;
            double time=Clock(now);
            if(dialogue==TunnelOpening.Dialogue)return TunnelOpening.Advance(state,time);
            var before=phase;
            if(phase==Phase.Starting && time>=started+1/30d)
            {
                state.pending.Add("begin",dialogue);
                phase=Phase.First;
            }
            if(dialogue==Jump)
            {
                if(phase==Phase.First && time>=started+61/30d)phase=Phase.Second;
                if(phase==Phase.Second && time>=started+91/30d)phase=Phase.Third;
                // perk, mess t=1, off(this), on(trLevit).
                if(phase==Phase.Granted && time>=started+32/30d)
                {
                    state.lesson=null;
                    return true;
                }
            }
            else if(phase==Phase.ExitPause && time>=started+2)phase=Phase.ExitTail;
            return phase!=before;
        }

        internal static bool Confirm(CampaignState state,ActorState actor,double now,CampaignCatalog catalog,out int xp)
        {
            xp=0;
            if(actor is not {level:"begin",player:true,connected:true,down:false,health:>0} ||
                state.lesson is not {dialogue:Exit,phase:Phase.First} scene ||
                CampaignProgress.Pending(state,"begin")!=Exit || !double.IsFinite(now) || now<scene.started+1/30d ||
                !CompleteStage(state,catalog,out xp))return false;
            scene.started=now;
            scene.phase=Phase.ExitPause;
            return true;
        }

        static bool CompleteStage(CampaignState state,CampaignCatalog catalog,out int xp)
        {
            xp=0;
            if(!state.objectives.TryGetValue("toExit",out var steps) || steps.Contains(1) ||
                state.completed.Contains("toExit"))return false;
            xp=catalog.quests["toExit"].xp;
            steps.Add(1);
            state.completed.Add("toExit");
            return true;
        }

        internal static bool Finish(CampaignState state,string line,CampaignCatalog catalog,double? now,out int xp)
        {
            xp=0;
            // У уже открытых диалогов из старого мира нет часов и промежуточного подтверждения.
            var scene=state.lesson;
            if(scene==null)return line==Jump || line==Exit && CompleteStage(state,catalog,out xp);
            if(scene.dialogue!=line)return false;
            if(line==Jump)
            {
                if(scene.phase!=Phase.Third || Clock(now)<scene.started+91/30d)return false;
                scene.phase=Phase.Granted;
                scene.started=now.Value;
                return true;
            }
            if(scene.phase!=Phase.ExitTail || !state.completed.Contains("toExit"))return false;
            state.lesson=null;
            return true;
        }

        internal void Validate(CampaignState state)
        {
            if(dialogue==TunnelOpening.Dialogue)
            {
                if(!state.training || string.IsNullOrWhiteSpace(visitor) || !double.IsFinite(started) || started<0 ||
                    phase is not (Phase.Starting or Phase.Walking) || CampaignMeeting.Find(state,"begin")!=null ||
                    state.pending.ContainsKey("begin") || state.conversations.Contains(dialogue))
                    throw new InvalidDataException($"Повреждена сцена пробуждения {visitor}, состояние {phase}.");
                return;
            }
            bool done=phase==Phase.Granted;
            bool stage=phase is Phase.ExitPause or Phase.ExitTail;
            bool pending=state.pending.TryGetValue("begin",out var id);
            if(!state.training || string.IsNullOrWhiteSpace(visitor) || !double.IsFinite(started) || started<0 ||
                CampaignMeeting.Find(state,"begin")!=null || state.conversations.Contains(dialogue)!=done ||
                pending!=(phase!=Phase.Starting && !done) || pending && id!=dialogue ||
                dialogue is not (Jump or Exit) ||
                dialogue==Jump && phase is not (Phase.Starting or Phase.First or Phase.Second or Phase.Third or Phase.Granted) ||
                dialogue==Exit && (phase is not (Phase.Starting or Phase.First or Phase.ExitPause or Phase.ExitTail) ||
                    !state.objectives.ContainsKey("toExit") || state.completed.Contains("toExit")!=stage || state.Done("toExit",1)!=stage))
                throw new InvalidDataException($"Повреждён учебный диалог {dialogue}, состояние {phase}.");
        }
    }
}
