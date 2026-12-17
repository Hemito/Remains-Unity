using System;
using System.Collections.Generic;
using Remains.Domain;

namespace Remains.Networking
{
    // Server entries keep their level. Publication appends a tail, removals notify us explicitly.
    public sealed class ActiveLevelSchedule<T> where T:class
    {
        private readonly Func<T,string> levelOf;
        public ActiveLevelSchedule(Func<T,string> levelOf)
        {
            this.levelOf=levelOf??throw new ArgumentNullException(nameof(levelOf));
        }

        private readonly Dictionary<string,List<(int order,T item)>> buckets=new(StringComparer.Ordinal);
        private readonly HashSet<string> levels=new(StringComparer.Ordinal);
        private readonly List<(int order,T item)> merged=new();
        private readonly List<T> active=new();
        private List<T> source;
        private int indexed,ordinal;
        private bool dirty;
        public int IndexedEntries {get;private set;}
        public int SelectionChanges {get;private set;}

        public void Clear()
        {
            source=null;indexed=ordinal=0;
            buckets.Clear();levels.Clear();merged.Clear();active.Clear();dirty=true;
        }

        public void Removed(List<T> items,T item)
        {
            if(source!=items || !buckets.TryGetValue(levelOf(item),out var bucket))return;
            for(int i=0;i<bucket.Count;i++)
                if(bucket[i].item==item)
                {
                    bucket.RemoveAt(i);indexed--;dirty=true;
                    return;
                }
        }

        public IReadOnlyList<T> Select(List<T> items,ConnectedPlayers connected)
        {
            if(source!=items || indexed>items.Count)
            {
                Clear();
                source=items;
            }
            while(indexed<source.Count)
            {
                var item=source[indexed++];
                var level=levelOf(item);
                if(!buckets.TryGetValue(level,out var bucket))buckets.Add(level,bucket=new());
                bucket.Add((ordinal++,item));IndexedEntries++;dirty=true;
            }
            if(!dirty && levels.Count==connected.LevelCount)
            {
                bool same=true;
                foreach(var level in levels)if(!connected.OnLevel(level)){same=false;break;}
                if(same)return active;
            }
            levels.Clear();active.Clear();merged.Clear();
            var players=connected.Players;
            for(int i=0;i<players.Count;i++)
            {
                string level=players[i].level;
                if(levels.Add(level) && buckets.TryGetValue(level,out var bucket))merged.AddRange(bucket);
            }
            if(levels.Count>1)merged.Sort((a,b)=>a.order.CompareTo(b.order));
            foreach(var entry in merged)active.Add(entry.item);
            dirty=false;SelectionChanges++;
            return active;
        }
    }
}
