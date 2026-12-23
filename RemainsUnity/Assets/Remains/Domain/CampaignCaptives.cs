using System;
using System.Collections.Generic;
using System.IO;
using Remains.Content;

namespace Remains.Domain
{
    internal static class CampaignCaptives
    {
        public const string Id="freeCaptive",Intro="surfDialCaptive",Level="raiders";
        public const string Overseer="raiders:6,0:MsO6qS0Pizu1m0Jl";
        public const int RescueXp=500,Required=12;

        internal static void Validate(CampaignCatalog.Quest task)
        {
            if(!task.side || task.steps.Length!=1 || task.steps[0] is not {number:1,collect:"capt_raiders",count:Required}
                || task.xp!=10000 || task.bonusPoints!=1 || task.reputation!=5)
                throw new InvalidDataException("Проверьте условия и награды "+Id);
        }

        internal static void Validate(CampaignState state)
        {
            var freed=state.freedCaptives;
            if(freed==null && !state.objectives.ContainsKey(Id))return;
            const int total=Required;
            bool complete=freed?.Count==total;
            if(!state.conversations.Contains(Intro) || !state.objectives.ContainsKey(Id) ||
                freed!=null && (freed.Count>total || new HashSet<string>(freed).Count!=freed.Count ||
                    freed.Exists(x=>string.IsNullOrEmpty(x) || !x.StartsWith(Level+":",StringComparison.Ordinal))) ||
                complete!=state.Done(Id,1) || complete!=state.completed.Contains(Id))
                throw new InvalidDataException("Неверные данные освобождения пленников Фолс Спрингс.");
        }
        internal static bool Available(CampaignState state,string id)=>state!=null && state.objectives.ContainsKey(Id) &&
            !state.completed.Contains(Id) && state.freedCaptives?.Contains(id)!=true;

        // UnitCaptive.free awards 500 immediately. Quest.finish awards the rest once for the group.
        internal static (int experience,int points) Rescue(CampaignState state,string id)
        {
            if(!Available(state,id))return default;
            var task=CampaignCatalog.Load().quests[Id];
            (state.freedCaptives??=new()).Add(id);
            if(state.freedCaptives.Count<task.steps[0].count)return (RescueXp,0);
            state.objectives[Id].Add(1);
            state.completed.Add(Id);
            state.reputation+=task.reputation;
            return (RescueXp+task.xp,task.bonusPoints);
        }
    }
}
