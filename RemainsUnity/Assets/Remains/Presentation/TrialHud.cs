using System;
using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    // Track values, not the replicated object reference. A host mutates in place and clients replace snapshots.
    public sealed class TrialHud
    {
        private string level,language,trialId;
        private bool completed;
        private int remaining,waves;
        public string Title {get;private set;}
        public string Counter {get;private set;}

        public bool Refresh(WorldState world,string current,out string notice)
        {
            notice=null;
            if(current==null || world?.trials==null || !world.trials.TryGetValue(current,out var state))
            {
                bool reset=level!=null;
                level=trialId=Title=Counter=null;
                return reset;
            }
            bool entering=level!=current || trialId!=state.id || language!=GameLocalization.CurrentLanguage;
            if(!entering && completed==state.completed && remaining==state.remaining.Count && waves==state.wavesRemaining)return false;
            var trial=RoomTrialCatalog.Load().Require(state.id);
            level=current;trialId=state.id;language=GameLocalization.CurrentLanguage;
            remaining=state.remaining.Count;waves=state.wavesRemaining;completed=state.completed;
            if(entering)Title=TrialInstructions.Title(trial.id);
            int total=trial.targets.Length;
            int left=remaining;
            for(int i=0;i<trial.waves.Length;i++)
            {
                int count=trial.waves[i].units.Length;
                total+=count;
                if(i>=trial.waves.Length-waves)left+=count;
            }
            Counter=$"{total-left}/{total}";
            if(completed)
                notice=TrialInstructions.Completed(Title);
            else if(entering)
            {
                notice=Title+"\n"+TrialInstructions.Goal(trial);
            }
            return true;
        }
    }
}
