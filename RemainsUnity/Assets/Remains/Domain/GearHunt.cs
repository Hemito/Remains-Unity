using System;
using System.IO;
using Remains.Content;

namespace Remains.Domain
{
    internal static class GearHunt
    {
        public const string Id="collectHS",Item="item:col1",Level="begin";
        public const int Required=20;
        internal static void Validate(CampaignCatalog.Quest task)
        {
            if(!task.side || task.steps.Length!=1 || task.steps[0] is not {number:1,collect:"col1",count:Required,consume:true} ||
                task.xp!=1000 || task.bonusPoints!=1)
                throw new InvalidDataException("Проверьте этапы и награды "+Id);
        }

        public static void Validate(CampaignState state)
        {
            if(state.tutorialGears is <0 or >Required || state.tutorialGears.HasValue && !state.training ||
                (state.tutorialGears>0)!=state.objectives.ContainsKey(Id) ||
                state.Done(Id,1)!=(state.tutorialGears==Required) || state.completed.Contains(Id)!=state.Done(Id,1))
                throw new InvalidDataException("Повреждён прогресс сбора шестерёнок.");
        }

        // A confirmed tutorial pickup contributes to the shared collection even if the finder leaves.
        internal static bool Collect(CampaignState state,string source,ItemStack item)
        {
            if(item.definition!=Item || state?.tutorialGears is not int gears || gears>=Required ||
                !source.StartsWith(Level+":",StringComparison.Ordinal) || item.count!=1)return false;
            if(gears==0)state.objectives.Add(Id,new());
            state.tutorialGears=gears+1;
            if(state.tutorialGears==Required)
            {
                state.objectives[Id].Add(1);
                state.completed.Add(Id);
            }
            return true;
        }
    }
}