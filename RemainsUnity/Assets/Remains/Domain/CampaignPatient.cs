using Remains.Content;

namespace Remains.Domain
{
    // GameData.coverPatient, NPC.patient and the doctor's single, fixed-price vaccine.
    internal static class CampaignPatient
    {
        public const string Id="patientHeal",Vaccine="item:vaccine",Contact="patient";
        public const string Intro="dialPatient1",Novice="dialPatient2",Diagnosis="dialPatient3",
            Doctor="dialPatient4",Injection="dialPatient5",Report="dialPatient6",
            Waiting="dialPatient7",Missing="dialPatient8",Awake="dialPatient9";

        public static bool Repeatable(string id)=>id is Novice or Missing or Waiting;
        public static bool ForSale(CampaignState state)=>state!=null && state.Done(Id,1) && !state.Done(Id,2);
        public static bool CanVisit(CampaignState state)=>state.objectives.ContainsKey(Id) && !state.conversations.Contains(Awake);

        public static bool Visit(WorldState world,ActorState actor)
        {
            var state=world.campaign;
            if(state==null || actor.level!="covert" || !CanVisit(state) || CampaignProgress.DialogueBusy(state,actor.level))return false;
            string dialogue;
            if(state.Done(Id,3))dialogue=state.patientRecovered?Awake:Waiting;
            else if(!state.Done(Id,1))
                dialogue=ProgressionCatalog.Original.SkillRank(actor.progression,"medic")<4?Novice:Diagnosis;
            else if(!InventoryJournal.Consume(actor,Vaccine,1,"vaccine"))dialogue=Missing;
            else
            {
                if(!state.Done(Id,2))state.objectives[Id].Add(2);
                state.objectives[Id].Add(3);
                actor.revision++;
                WorldChanges.Mark(world,actor);
                dialogue=Injection;
            }
            state.pending.Add(actor.level,dialogue);
            return true;
        }

        public static bool Finish(CampaignState state,string dialogue,CampaignCatalog catalog,out int xp)
        {
            xp=0;
            switch(dialogue)
            {
                case Intro:return state.objectives.TryAdd(Id,new());
                case Novice:return state.objectives.ContainsKey(Id) && !state.Done(Id,1);
                case Diagnosis:
                    if(!state.objectives.TryGetValue(Id,out var steps) || steps.Contains(1))return false;
                    steps.Add(1);
                    return true;
                case Doctor:return state.Done(Id,1);
                case Missing:return state.Done(Id,1) && !state.Done(Id,3);
                case Injection:case Waiting:return state.Done(Id,3);
                case Awake:return state.patientRecovered;
                case Report:
                    if(!state.patientRecovered || !state.Done(Id,3) || state.completed.Contains(Id))return false;
                    var task=catalog.quests[Id];
                    CampaignOrders.Complete(state,Id,task);
                    xp=task.xp;
                    return true;
                default:return false;
            }
        }

        public static void Grant(WorldState world,ActorState actor)
        {
            foreach(var reward in CampaignCatalog.Load().quests[Id].rewards)
                InventoryStacks.Add(actor,CampaignOrders.CreateReward(reward));
            actor.revision++;
            WorldChanges.Mark(world,actor);
        }
    }
}
