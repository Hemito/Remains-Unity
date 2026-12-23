using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class BloatTrialChecks
    {
        public static void Family(WorldState world,string level,string key)
        {
            void Check(bool ok,string context)
            {
                if(!ok)throw new InvalidOperationException($"Блотспрайты {level} — {context}");
            }
            var state=world.trials[level];
            Check(world.Find(key)?.actorType=="bloat10" && state.remaining.ContainsKey(key),"нет короля");
            int dead=0;
            foreach(int variant in new[]{10,9,8,7})
            {
                var ids=state.remaining.Keys.ToArray();
                Check(ids.Length==1<<(10-variant),"поколение "+variant+" целей "+ids.Length);
                foreach(var id in ids)
                {
                    var actor=world.Find(id);
                    float hp=variant switch {10=>500,9=>200,8=>75,_=>25};
                    Check(actor!=null && actor.actorType=="bloat"+variant && !actor.down &&
                        actor.factoryEnemy?.baseHealth==hp && !TrialProgress.Record(world,level,id,"unit"),
                        $"вариант {id}, тип {actor?.actorType}, здоровье {actor?.factoryEnemy?.baseHealth}");
                    if(id==ids[0])BloatAttackChecks.CheckShooter(actor);
                    actor.health=0;
                    actor.down=true;
                    Check(TrialProgress.RecordDefeat(world,actor,0) && !TrialProgress.RecordDefeat(world,actor,0),"повтор "+id);
                    dead++;
                    Check(state.completed==(dead==15) && TravelPoint.FinishOpen(world,level)==(dead==15),
                        "выход после "+dead);
                    if(variant>7)
                    {
                        var pair=world.actors.Where(a=>a.id.StartsWith(id+":child",StringComparison.Ordinal)).ToArray();
                        Check(pair.Length==2 && pair.All(a=>a.Position==actor.Position && state.remaining.ContainsKey(a.id)),
                            "дети "+id);
                    }
                }
                var restored=StateJson.Copy(world);
                Check(restored.trials[level].remaining.Keys.ToHashSet().SetEquals(state.remaining.Keys) &&
                    restored.trials[level].remaining.Keys.All(id=>restored.Find(id) is {down:false}) &&
                    !TrialProgress.RecordDefeat(restored,restored.Find(key),0),"загрузка "+variant);
            }
            Debug.Log("BloatTrialChecks PASS "+dead);
        }
    }
}
