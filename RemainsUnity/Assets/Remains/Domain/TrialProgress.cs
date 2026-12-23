using System;
using Remains.Content;
using System.Collections.Generic;
using Remains.Serialization;

namespace Remains.Domain
{
    // One shared record per visited room. Remaining IDs are consumed by accepted host events only.
    [Serializable]
    public sealed class TrialProgress : ExtensibleState
    {
        public string id;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public HiddenSafe cover;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public SpectreState spectre;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Reinforcement support;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public UltraOrdnance ultraOrdnance;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public DroneBattle droneBattle;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public EnclaveBattle enclaveBattle;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public MinistrySummons summons;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public MinistryGlyphs curses;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public AlicornGrip grip;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public AlicornBlades blades;
        [Serializable] public sealed class Reinforcement
        {
            public bool engaged;
            public double ready;
            public int emitted;
        }
        public Dictionary<string,string> remaining=new();
        public List<string> prizes=new();
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public List<string> occupiedSensors;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public Dictionary<string,TrialGunState> guns;
        public Dictionary<string,TrialNest> nests=new();
        public int wavesRemaining;
        public bool completed,wavesStarted;
        public double nextWaveAt;

        public static bool AwaitingDefeat(ActorState actor)=>ZombieRevival.Damageable(actor) || MachineDestruction.Pending(actor);

        public static bool IsDefeatedEnemy(ActorState actor)=>
            !actor.player && actor.down && actor.health==0 && !AwaitingDefeat(actor) && actor.turretControl!=TurretControl.Allied;

        public static bool RecordDefeat(WorldState world,ActorState actor,double now)
            =>RecordDefeat(world,actor,now,out _);

        internal static bool RecordDefeat(WorldState world,ActorState actor,double now,out bool huntChanged)
        {
            huntChanged=false;
            if(!IsDefeatedEnemy(actor))return false;
            bool primary=world.campaign!=null && actor.level!=null && world.trials!=null &&
                world.trials.TryGetValue(actor.level,out var trial) && trial.remaining.ContainsKey(actor.id);
            if(!Record(world,actor.level,actor.id,"unit",now))return false;
            if(primary)huntChanged=CampaignHunts.Defeated(world.campaign,world.trials[actor.level].id,actor.level,actor.id);
            return true;
        }

        public static bool Record(WorldState world,string level,string target,string kind,double now=0)
        {
            if(level==null || world.trials==null || !world.trials.TryGetValue(level,out var state))return false;
            if(kind=="unit")
                foreach(var nest in state.nests.Values)
                    if(nest.children.Remove(target))return true;
            if(state.completed || !state.remaining.TryGetValue(target,out var expected) || expected!=kind)return false;
            if(state.id=="bloatking" && kind=="unit" && !BloatOffspring.Record(world,state,level,target))return false;
            state.remaining.Remove(target);
            if(state.remaining.Count==0)
            {
                if(state.wavesRemaining==0)state.Complete(world,level);
                else if(state.wavesStarted)state.nextWaveAt=now+10;
            }
            return true;
        }

        public void Complete(WorldState world,string level)
        {
            if(completed || remaining.Count!=0 || wavesRemaining!=0)return;
            foreach(string prize in prizes)
            {
                var box=world.containers.Find(c=>c.id==prize && c.level==level);
                if(box!=null)
                {
                    box.trialSealed=false;
                    box.lockLevel=0;
                    WorldChanges.Mark(world,box);
                    continue;
                }
                var door=world.doors.Find(d=>d.id==prize && d.level==level);
                if(door==null)
                    throw new InvalidOperationException($"Испытание {level}/{id}: отсутствует награда {prize}.");
                door.trialSealed=false;
                if(door.skillLock!=null)door.skillLock.unlocked=true;
                door.revision++;
                WorldChanges.Mark(world,door);
            }
            completed=true;
        }
    }
}
