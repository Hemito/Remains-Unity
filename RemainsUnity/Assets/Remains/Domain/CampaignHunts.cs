using System;
using System.IO;
using Remains.Content;
using CatalogQuest=Remains.Content.CampaignCatalog.Quest;

namespace Remains.Domain
{
    internal static class CampaignHunts
    {
        public const string Ants="killAnthills",Bloats="killBloats",AntOffer="vendor_expl_quest1";

        public static void Validate(CampaignCatalog catalog,string id,CampaignCatalog.Quest task)
        {
            if(!catalog.huntsByTrial.TryAdd(task.hunt,id) || task.collection || task.delivery || task.xp!=0 ||
                task.end!=null || task.deposits==null || task.rewards==null || task.rewards.Length==0 ||
                task.targetCount<=0 || task.steps.Length<2 || task.steps[^1].collect!=null ||
                (task.victim==null ? task.steps[^2].count!=task.targetCount : task.targetCount!=1) ||
                task.begin is not (null or AntOffer))
                throw new InvalidDataException("Проверьте поручение на уничтожение "+id);
        }

        public static void ValidateCounts(CampaignState state)
        {
            foreach(var (id,count) in state.huntTargets)
                if(string.IsNullOrEmpty(id) || !state.objectives.ContainsKey(id) || count<=0 || state.completed.Contains(id))
                    throw new InvalidDataException("Повреждён счётчик целей "+id);
        }

        public static int Count(CampaignState state,string id,CatalogQuest task)
        {
            if(state.completed.Contains(id))return task.targetCount;
            if(state.huntTargets==null || !state.huntTargets.TryGetValue(id,out int count))return 0;
            if(count<=0 || count>task.targetCount)throw new InvalidDataException("Недопустимое число целей "+id);
            return count;
        }

        public static HubTrade.Quote Quote(CampaignState state,string id,CatalogQuest task,bool active)
        {
            int done=Count(state,id,task);
            return new HubTrade.Quote{quest=id,id=task.rewards[^1].Definition,amount=active?1:0,
                required=task.targetCount,delivered=done,allowed=!active || Ready(state,id,task)};
        }

        static bool Ready(CampaignState state,string id,CatalogQuest task)=>
            state.objectives.TryGetValue(id,out var stages) && stages.Count==task.steps.Length-1 &&
            Count(state,id,task)==task.targetCount && !state.completed.Contains(id);

        public static bool Submit(CampaignState state,ActorState actor,string id,CatalogQuest task,string operation,bool accepting)
        {
            if(!accepting)
            {
                if(!Ready(state,id,task) || !CampaignOrders.Grant(actor,operation,task.rewards))return false;
                state.huntTargets.Remove(id);
                if(state.huntTargets.Count==0)state.huntTargets=null;
                CampaignOrders.Complete(state,id,task);
                return true;
            }
            if(!Accept(state,actor,id,task,operation))return false;
            if(task.begin!=null)state.pending.Add("hub",task.begin);
            return true;
        }

        static bool Accept(CampaignState state,ActorState actor,string id,CatalogQuest task,string operation)
        {
            if(!CampaignOrders.Accept(state,actor,id,task,operation))return false;
            ApplyStages(state,id,task);
            return true;
        }

        static void ApplyStages(CampaignState state,string id,CatalogQuest task)
        {
            if(!state.objectives.TryGetValue(id,out var stages))return;
            int number=task.steps[^2].number;
            if(Count(state,id,task)==task.targetCount && !stages.Contains(number))stages.Add(number);
        }

        // RoomsProb: the entrance script in BOTH nurseries grants the ant contract.
        public static bool Enter(CampaignState state,ActorState actor,bool bloat)
        {
            bool changed=false;
            if(!state.objectives.ContainsKey(Ants))
            {
                changed=Accept(state,actor,Ants,CampaignCatalog.Load().quests[Ants],"hunt-advance:"+Ants);
                if(!changed)UnityEngine.Debug.LogWarning($"Не удалось выдать аванс {Ants} участнику {actor.id} в {actor.level}. Поручение осталось у торговца.");
            }
            if(bloat && !state.Done(Bloats,1))
            {
                state.objectives.TryAdd(Bloats,new());
                state.objectives[Bloats].Add(1);
                changed=true;
            }
            return changed;
        }

        // Only a confirmed primary target removed from TrialProgress.remaining may reach here.
        public static bool Defeated(CampaignState state,string trial,string level,string target)
        {
            if(state==null)return false;
            var catalog=CampaignCatalog.Load();
            if(!catalog.huntsByTrial.TryGetValue(trial,out var id) || state.completed.Contains(id))return false;
            var task=catalog.quests[id];
            // Script.stage calls Game.closeQuest, creating an active quest (Quest.auto).
            // A plain counter increment only applies to an existing quest.
            if(task.victim!=null)
            {
                if(target!=level+":0,0:"+task.victim)return false;
                state.objectives.TryAdd(id,new());
            }
            else if(!state.objectives.ContainsKey(id))return false;
            int count=Count(state,id,task);
            if(count==task.targetCount)return false;
            state.huntTargets??=new();
            state.huntTargets[id]=count+1;
            ApplyStages(state,id,task);
            return true;
        }
    }
}
