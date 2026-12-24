using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Serialization;

namespace Remains.Domain
{
    [Serializable]
    public sealed class Stimulants : ExtensibleState
    {
        [Serializable]
        public sealed class Active : ExtensibleState
        {
            public string id;
            public string foodItem;
            public int rank;
            public double seconds;
            public bool persistent;
            [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
            public CurseEffects.Anchor tether;
        }
        public List<Active> effects=new();
        public Dictionary<string,float> dependence=new();
        public static int Stage(float amount)=>amount>=500?3:amount>=250?2:amount>=100?1:0;
        public void Validate()
        {
            if(effects==null || dependence==null) throw new InvalidOperationException("В профиле отсутствует список эффектов или зависимостей.");
            foreach(var pair in dependence)
                if(!float.IsFinite(pair.Value) || pair.Value<0 || pair.Value>750 ||
                    StimulantCatalog.Original.Get(pair.Key).post!=null || StimulantCatalog.Original.Get(pair.Key).TimedOnly ||
                    StimulantCatalog.Original.Get(pair.Key).PermanentCurse)
                    throw new InvalidOperationException($"Некорректная зависимость {pair.Key}={pair.Value}.");
            var ids=new HashSet<string>();
            bool hasFood=false;
            foreach(var effect in effects)
            {
                if(effect==null || string.IsNullOrEmpty(effect.id)) throw new InvalidOperationException("Пустой эффект стимулятора.");
                var spec=StimulantCatalog.Original.Get(effect.id);
                if((effect.id=="fetter")!=(effect.tether!=null) || effect.tether is { } anchor && !anchor.Valid)
                    throw new InvalidOperationException($"Некорректная привязка оков для эффекта {effect.id}.");
                if(spec.PermanentCurse)
                {
                    if(!ids.Add(effect.id) || !effect.persistent || effect.seconds!=0 || effect.rank!=1)
                        throw new InvalidOperationException("Некорректное бессрочное проклятие "+effect.id);
                    continue;
                }
                if(spec.TimedOnly && (effect.rank!=spec.RankAt(effect.seconds) || effect.persistent || effect.seconds>PsychicEffects.MaximumDuration(spec)) ||
                   spec.food && (hasFood || string.IsNullOrEmpty(effect.foodItem) ||
                   !StimulantCatalog.Original.Find(effect.foodItem,out var meal) || meal!=spec))
                    throw new InvalidOperationException($"Некорректное состояние эффекта {effect.id}, предмет {effect.foodItem}.");
                hasFood|=spec.food;
                if(!ids.Add(effect.id) || !double.IsFinite(effect.seconds) || effect.rank<1 ||
                    effect.rank>(spec.Alcohol?4:spec.post==null?3:2) || (effect.persistent
                        ? spec.post!=null || effect.seconds!=0 || Stage(dependence.GetValueOrDefault(effect.id))!=effect.rank
                        : effect.seconds<=0 || effect.seconds>spec.seconds*2))
                    throw new InvalidOperationException($"Некорректный эффект {effect.id}, ранг {effect.rank}, остаток {effect.seconds}.");
            }
        }
        public static bool Supports(string item)=>item is "detoxin" or "item:detoxin" or "potion_purif" or "item:potion_purif" ||
            item!=null && StimulantCatalog.Canonical(item).StartsWith("item:",StringComparison.Ordinal) &&
            StimulantCatalog.Original.Find(item,out _);

        public static bool AttackBlocked(ActorState actor)=>actor is {player:true} && Scale(actor.progression,"atkPoss")==0;

        public static float Add(CharacterProgression p,string key)=>Value(p,key,false);
        public static float Scale(CharacterProgression p,string key)=>Value(p,key,true);
        private static float Value(CharacterProgression p,string key,bool multiply)
        {
            float value=multiply?1:0;
            if(p?.stimulants==null) return value;
            foreach(var active in p.stimulants.effects)
                if(StimulantCatalog.Original.Get(active.id).modifiers.TryGetValue(key,out var values))
                    value=multiply?value*values[active.rank-1]:value+values[active.rank-1];
            return value;
        }

        public static bool Use(CharacterProgression p,string item,Random random)
        {
            item=StimulantCatalog.Canonical(item);
            if(!Supports(item)) return false;
            if(item=="item:potion_purif")
            {
                p.stimulants?.effects.RemoveAll(active=>StimulantCatalog.Original.Get(active.id).Purifiable);
                return true;
            }
            if(item=="item:detoxin") return p.stimulants?.Detox(random)==true;
            var state=p.stimulants??=new Stimulants();
            StimulantCatalog.Original.Find(item,out var effect);
            if(effect.TimedOnly)
            {
                double duration=effect.seconds;
                if(effect.Alcohol)
                {
                    double previous=state.effects.Find(active=>active.id==effect.id)?.seconds??0;
                    duration=Math.Min(effect.seconds,previous+StimulantCatalog.Original.AlcoholSeconds(item));
                }
                state.effects.RemoveAll(active=>active.id==effect.id || Array.IndexOf(effect.cancels,active.id)>=0 || effect.food && StimulantCatalog.Original.Get(active.id).food);
                state.effects.Add(new Active {id=effect.id,foodItem=effect.food?item:null,rank=effect.RankAt(duration),seconds=duration});
                return true;
            }
            var modifiers=ProgressionCatalog.Original.StimulantModifiers(p);
            state.effects.RemoveAll(active=>active.id==effect.id || active.id==effect.post ||
                Array.IndexOf(effect.cancels,active.id)>=0);
            state.effects.Add(new Active {id=effect.id,rank=modifiers.level,seconds=effect.seconds*modifiers.duration});
            if(effect.group!=null)
            {
                int amount=(int)Math.Floor(effect.min+random.NextDouble()*(effect.max-effect.min)+.5);
                state.dependence[effect.group]=Math.Min(750,state.dependence.GetValueOrDefault(effect.group)+amount*1.3f*modifiers.dependence);
            }
            return true;
        }

        private bool Detox(Random random)
        {
            if(!effects.Exists(active=>StimulantCatalog.Original.Get(active.id).Detoxable) &&
                !System.Linq.Enumerable.Any(dependence.Values,x=>x>0)) return false;
            float budget=StimulantCatalog.Original.detox;
            var groups=new List<string>(dependence.Keys);
            groups.Sort(StringComparer.Ordinal);
            for(int i=0;i<5 && budget>0;i++)
                foreach(string group in groups)
                {
                    if(dependence[group]<=0) continue;
                    int amount=(int)Math.Floor(25.5+50*random.NextDouble());
                    // The original applies the last roll in full even when it exceeds the budget.
                    budget-=Math.Min(dependence[group],amount);
                    dependence[group]=Math.Max(0,dependence[group]-amount);
                    if(budget<=0) break;
                }
            effects.RemoveAll(active=>StimulantCatalog.Original.Get(active.id).Detoxable);
            foreach(string group in groups)
                if(Stage(dependence[group])>0) effects.Add(new Active {id=group,rank=Stage(dependence[group]),persistent=true});
            return true;
        }

        // One pulse on use, then at whole elapsed seconds strictly before expiration.
        public static void Pulse(ActorState actor,long count)
        {
            if(count<=0 || actor.down || actor.health<=0) return;
            actor.hydraPulses=checked(actor.hydraPulses+count);
            float amount=count*(float)StimulantCatalog.Original.hydraHealing;
            var body=actor.organs??=OrganHealth.FromRanks(actor.progression);
            body.Heal(0,amount,amount);
            body.Sync(actor.progression??=new CharacterProgression());
            actor.health=Math.Min(PlayerRadiation.HealthLimit(actor),actor.health+amount);
        }

        public bool Advance(double seconds,ActorState actor=null)=>Advance(seconds,actor,out _);

        internal bool Advance(double seconds,ActorState actor,out bool clockChanged)
        {
            clockChanged=false;
            if(seconds<=0) return false;
            bool changed=false;
            for(int i=effects.Count-1;i>=0;i--)
            {
                var active=effects[i];
                if(active.persistent) continue;
                double before=active.seconds;
                active.seconds-=seconds;
                clockChanged|=active.seconds!=before;
                changed|=Math.Ceiling(before)!=Math.Ceiling(active.seconds);
                if(active.id=="drunk")
                {
                    int next=StimulantCatalog.Original.Get(active.id).RankAt(active.seconds);
                    changed|=active.rank!=next;
                    active.rank=next;
                }
                if(actor!=null) changed|=CurseEffects.Advance(actor,active,before);
                if(active.id=="hydra" && actor!=null)
                    Pulse(actor,(long)Math.Ceiling(before)-Math.Max(1L,(long)Math.Ceiling(active.seconds)));
                if(active.seconds>0) continue;
                // The host checks standing room at expiration. A blocked transformation is retried
                // after 29 original ticks, including after loading a save in a narrow tunnel.
                if(active.id==RatForm.Effect && actor!=null)
                {
                    active.seconds=29d/30;
                    continue;
                }
                changed=true;
                string post=StimulantCatalog.Original.Get(active.id).post;
                if(post==null) {effects.RemoveAt(i);continue;}
                int stage=Stage(dependence.GetValueOrDefault(post));
                active.id=post;
                active.rank=Math.Max(1,stage);
                active.persistent=stage>0;
                active.seconds=active.persistent?0:active.seconds+StimulantCatalog.Original.Get(post).seconds;
                if(!active.persistent && active.seconds<=0) effects.RemoveAt(i);
            }
            return changed;
        }
    }
}
