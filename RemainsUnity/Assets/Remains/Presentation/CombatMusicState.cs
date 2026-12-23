using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;

namespace Remains.Presentation
{
    // Presentation state only. Ownership candidates are not combat notifications.
    public sealed class CombatMusicState
    {
        private readonly Dictionary<string,CombatMusicDefinition> bindings=new(StringComparer.Ordinal);
        private string worldId,level,bossId;
        private float remaining;
        public string Track {get;private set;}
        public CombatMusicState(IEnumerable<CombatMusicDefinition> definitions)
        {
            foreach(var definition in definitions)
            {
                bindings.Add(definition.actorType,definition);
                foreach(var type in definition.additionalActors)bindings.Add(type,definition);
            }
        }
        public void SetContext(string world,string area)
        {
            if(worldId==world && level==area) return;
            worldId=world;level=area;Track=bossId=null;remaining=0;
        }
        // Unit.die gives the boss theme another 90 ticks after the final phase.
        public void CheckBoss(WorldState world)
        {
            if(bossId==null)return;
            var boss=world?.Find(bossId);
            if(boss!=null && boss.level==level && TrialProgress.AwaitingDefeat(boss))return;
            bossId=null;
            remaining=Math.Min(remaining,3f);
        }
        public void ObservePreparation(WorldState world,ActorState actor)
        {
            if(!actor.attackBusy && !actor.perception.hasKnownPosition) return;
            var target=world.Find(actor.attackBusy?actor.attackTarget:actor.target);
            if(target==null || !target.player || !target.connected || target.down || target.level!=level) return;
            ObserveAttack(actor);
        }
        public void ObserveAttack(ActorState actor)
        {
            if(level==null || actor==null || actor.player || actor.down || actor.health<=0 || actor.level!=level) return;
            if(!bindings.TryGetValue(actor.actorType,out var binding)) return; // Optional content binding, not a fallback.
            if(bossId!=null && !binding.boss)return;
            if(binding.boss)bossId=actor.id;
            Track=binding.id;remaining=binding.holdSeconds;
        }
        public bool Step(float seconds,bool paused)
        {
            if(paused || Track==null) return false;
            remaining=Math.Max(0,remaining-seconds);
            if(remaining>0) return false;
            Track=bossId=null;return true;
        }
    }
}
