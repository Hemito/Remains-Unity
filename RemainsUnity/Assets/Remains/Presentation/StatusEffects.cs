using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    // Both the HUD and PipBuck use the actor's clock. Never count down a second time in UI.
    internal sealed class StatusEffects
    {
        internal readonly struct Row
        {
            public readonly string Id,FoodItem;
            public readonly int Rank,Seconds;
            public readonly bool Addiction;

            public Row(string id,int rank,int seconds,bool addiction,string foodItem=null)
            {
                Id=id;Rank=rank;Seconds=seconds;Addiction=addiction;FoodItem=foodItem;
            }
            public bool Permanent=>Addiction || Id=="curse";
            public string Key=>Addiction?Id+"_ad":Id;
            public string Name=>FoodItem!=null?ItemTextCatalog.Load().Name(FoodItem,nameof(StatusEffects)):
                GameLocalization.Text($"eff:{Key}[0]/n[0]",Key,nameof(StatusEffects));
            public string Stage=>GameLocalization.Text($"pip:ad{Rank}[0]/n[0]",Rank.ToString(),nameof(StatusEffects));
            public string Description(Remains.Gameplay.KeyboardBindings keys)
            {
                var effect=StimulantCatalog.Original.Get(Id);
                string text=GameLocalization.Text(Addiction?$"eff:{Key}[0]/info[0]":effect.DescriptionKey(Rank),"",nameof(StatusEffects));
                return effect.FormatDescription(Rank,text,keys).Replace("[br]","\n");
            }
        }

        private readonly List<Row> rows=new();
        public int Count=>rows.Count;
        public Row this[int index]=>rows[index];
        private string language,summary;

        public bool Sync(Stimulants state)
        {
            int count=0;
            bool changed=language!=GameLocalization.CurrentLanguage;
            language=GameLocalization.CurrentLanguage;
            if(state!=null)
            {
                foreach(var active in state.effects)
                    if(!active.persistent || active.id=="curse")
                        changed|=Set(count++,new Row(active.id,active.rank,(int)Math.Ceiling(active.seconds),false,active.foodItem));
                // A dose suppresses withdrawal, but the actor still has the addiction.
                // Persistent withdrawal is the same dependency, not a second row.
                foreach(var pair in state.dependence)
                {
                    int stage=Stimulants.Stage(pair.Value);
                    if(stage>0)changed|=Set(count++,new Row(pair.Key,stage,0,true));
                }
            }
            if(count<rows.Count){rows.RemoveRange(count,rows.Count-count);changed=true;}
            if(changed)summary=null;
            return changed;
        }

        private bool Set(int index,Row row)
        {
            if(index==rows.Count){rows.Add(row);return true;}
            var old=rows[index];
            if(old.Id==row.Id && old.Rank==row.Rank && old.Seconds==row.Seconds && old.Addiction==row.Addiction && old.FoodItem==row.FoodItem)return false;
            rows[index]=row;
            return true;
        }

        public string Summary(Stimulants state)
        {
            Sync(state);
            if(summary!=null)return summary;
            summary="";
            foreach(var row in rows)
                summary+=$"\n{row.Name} · "+(row.Addiction?row.Stage:row.Permanent?"∞":$"{row.Seconds/60}:{row.Seconds%60:00}");
            return summary;
        }
    }
}
